using System.Data;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Security;
using Crecisol.Infrastructure.Security;
using Crecisol.C07Recovery;
using MySqlConnector;
using static Crecisol.Domain.Security.C07IncidentTransitionPolicy;

var dsn=Environment.GetEnvironmentVariable("C07_INCIDENT_FIXTURE_DSN")
    ??throw new InvalidOperationException("Disposable drill DSN required.");
var cfg=new MySqlConnectionStringBuilder(dsn);
if(cfg.Server!="127.0.0.1"||cfg.Port is 0 or 3306||cfg.Pooling||
   cfg.Database!="crecisol_c07_fixture"||cfg.UserID!="c07_incident_writer_test")
    throw new InvalidOperationException("Only disposable drill allowed.");
byte[] key=RandomNumberGenerator.GetBytes(32);
Guid G(int n)=>new(n,0,0,new byte[8]);
byte[] B(Guid g)=>g.ToByteArray(bigEndian:true);
string H(string s)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
string Hex(byte[] b)=>Convert.ToHexStringLower(b);
var tenantA=G(1);var tenantB=G(2);var branch=G(2);
int checks=0;
void Need(bool ok,string label)
{
    if(!ok) throw new InvalidOperationException("C07 I09 drill failed: "+label);
    checks++;
}
async Task<MySqlConnection> Connect()
{
    var db=new MySqlConnection(dsn);await db.OpenAsync();return db;
}
MySqlCommand Cmd(MySqlConnection db,MySqlTransaction? tx,string sql,params (string,object)[] args)
{
    var cmd=new MySqlCommand(sql,db,tx);
    foreach(var (name,value) in args) cmd.Parameters.AddWithValue(name,value);
    return cmd;
}
async Task<object?> Scalar(MySqlConnection db,MySqlTransaction? tx,string sql,params (string,object)[] args)
{
    await using var cmd=Cmd(db,tx,sql,args);return await cmd.ExecuteScalarAsync();
}
async Task<int> Exec(MySqlConnection db,MySqlTransaction tx,string sql,params (string,object)[] args)
{
    await using var cmd=Cmd(db,tx,sql,args);return await cmd.ExecuteNonQueryAsync();
}
async Task<long> Count(MySqlConnection db,MySqlTransaction? tx,string sql,params (string,object)[] args)
    =>Convert.ToInt64(await Scalar(db,tx,sql,args));
async Task<DateTimeOffset> Clock(MySqlConnection db,MySqlTransaction tx)=>
    new(DateTime.SpecifyKind((DateTime)(await Scalar(db,tx,"SELECT UTC_TIMESTAMP(6)"))!,DateTimeKind.Utc));

async Task<bool> Session(MySqlConnection db,MySqlTransaction? tx,Guid tenant,long revision)
    =>await Count(db,tx,"SELECT COUNT(*) FROM c07_drill_session WHERE tenant_id=@t AND session_id=@s AND revision=@r AND active=1",
        ("@t",B(tenant)),("@s",B(G(100))),("@r",revision))==1;
async Task<byte[]?> Resource(MySqlConnection db,MySqlTransaction? tx,Guid trustedTenant,Guid requestedTenant,Guid resource)
{
    // Simulates a trusted already-resolved tenant, not an actual identity resolver.
    if(trustedTenant!=requestedTenant) return null;
    return await Scalar(db,tx,"SELECT digest FROM c07_drill_resource WHERE tenant_id=@t AND resource_id=@r AND available=1",
        ("@t",B(trustedTenant)),("@r",B(resource))) as byte[];
}
async Task Availability(MySqlConnection db,MySqlTransaction tx,Guid resource,int expected,int next)
{
    Need(await Exec(db,tx,"UPDATE c07_drill_resource SET available=@next WHERE tenant_id=@t AND resource_id=@r AND available=@old",
        ("@next",next),("@t",B(tenantA)),("@r",B(resource)),("@old",expected))==1,"exact resource availability CAS");
}
async Task<int?> Placement(MySqlConnection db,MySqlTransaction? tx,Guid tenant)
{
    var value=await Scalar(db,tx,"SELECT placement FROM c07_drill_service WHERE tenant_id=@t AND available=1",("@t",B(tenant)));
    return value is null?null:Convert.ToInt32(value);
}

async Task<string> Restore(MySqlConnection db,MySqlTransaction tx,Guid resource,DateTimeOffset now,bool fkTest)
{
    // Authenticated synthetic backup in memory. Real SQL destination is scoped
    // by composite FK, and never a production restore. No filesystem/network.
    var source=G(800);var target=G(801);
    var rows=Enumerable.Range(1,1000).Select(n=>new RecoveryEvent(n,now.AddSeconds(n-1000).UtcTicks,
        SHA256.HashData(Encoding.UTF8.GetBytes("synthetic row "+n)))).ToArray();
    var envelope=RecoveryCodec.Seal(source,target,tenantA,rows[^1].UtcTicks,rows,key);
    byte[] changed=envelope.Ciphertext.ToArray();changed[0]^=1;
    Need(RecoveryCodec.Open(envelope with {Ciphertext=changed},source,target,tenantA,key) is null,"altered ciphertext denied");
    Need(RecoveryCodec.Open(envelope,source,source,tenantA,key) is null,"source cannot be restore target");
    Need(RecoveryCodec.Open(envelope,source,target,tenantB,key) is null,"foreign tenant recovery denied");
    Need(await Count(db,tx,"SELECT COUNT(*) FROM c07_drill_restore WHERE tenant_id=@t AND resource_id=@r",
        ("@t",B(tenantA)),("@r",B(resource)))==0,"empty exact restore destination");
    if(fkTest)
    {
        try
        {
            await Exec(db,tx,"INSERT INTO c07_drill_restore VALUES(@t,@r,1,@utc,@d)",
                ("@t",B(tenantB)),("@r",B(G(201))),("@utc",now.UtcDateTime),("@d",rows[0].Digest));
            throw new InvalidOperationException("Cross-tenant FK accepted.");
        }
        catch(MySqlException ex) when(ex.Number==1452){Need(true,"real composite FK rejects foreign restore");}
    }
    var stopwatch=Stopwatch.StartNew();
    var recovered=RecoveryCodec.Open(envelope,source,target,tenantA,key)
        ??throw new InvalidOperationException("Recovery verification failed.");
    await using(var insert=Cmd(db,tx,"INSERT INTO c07_drill_restore VALUES(@t,@r,@seq,@utc,@digest)",
        ("@t",B(tenantA)),("@r",B(resource))))
    {
        insert.Parameters.Add("@seq",MySqlDbType.Int64);
        insert.Parameters.Add("@utc",MySqlDbType.DateTime);
        insert.Parameters.Add("@digest",MySqlDbType.Binary);
        foreach(var row in recovered)
        {
            insert.Parameters["@seq"].Value=row.Sequence;
            insert.Parameters["@utc"].Value=new DateTime(row.UtcTicks,DateTimeKind.Utc);
            insert.Parameters["@digest"].Value=row.Digest;
            if(await insert.ExecuteNonQueryAsync()!=1) throw new InvalidOperationException("Restore insert failed.");
        }
    }
    await using(var read=Cmd(db,tx,"SELECT sequence_no,occurred_utc,digest FROM c07_drill_restore WHERE tenant_id=@t AND resource_id=@r ORDER BY sequence_no",
        ("@t",B(tenantA)),("@r",B(resource))))
    await using(var reader=await read.ExecuteReaderAsync())
    {
        int n=0;
        while(await reader.ReadAsync())
        {
            if(n>=rows.Length||reader.GetInt64(0)!=rows[n].Sequence||
               reader.GetDateTime(1).Ticks!=rows[n].UtcTicks||
               !CryptographicOperations.FixedTimeEquals((byte[])reader.GetValue(2),rows[n].Digest))
                throw new InvalidOperationException("Restored row mismatch.");
            n++;
        }
        Need(n==1000,"all restored rows verified");
    }
    stopwatch.Stop();
    Need(stopwatch.Elapsed<=TimeSpan.FromSeconds(120),"local verified recovery within 120 seconds");
    // The later synthetic event is one second beyond the snapshot cutoff.
    var rpo=TimeSpan.FromTicks(rows[^1].UtcTicks+TimeSpan.TicksPerSecond-envelope.Manifest.CutoffTicks);
    Need(rpo==TimeSpan.FromSeconds(1),"synthetic RPO within 60 seconds");
    Console.WriteLine(FormattableString.Invariant($"C07 I09 synthetic restore: 1000 rows, RPO {rpo.TotalSeconds:F3}s, uncommitted local RTO {stopwatch.Elapsed.TotalSeconds:F3}s; NOT production SLA"));
    return Hex(envelope.Manifest.Hash);
}

async Task<string> Simulate(MySqlConnection db,MySqlTransaction tx,C07IncidentReason reason,C07IncidentState target,DateTimeOffset now)
{
    // These are synthetic fixture actions. The runner supplies simulated
    // authority; it is not a live workflow or authorization adapter.
    if(target==C07IncidentState.Triaged)
    {
        Need(await Session(db,tx,tenantB,1),"other tenant session intact at triage");
        return H("classified synthetic "+reason+"; exact tenant branch and owner");
    }
    if(target==C07IncidentState.Contained)
    {
        switch(reason)
        {
            case C07IncidentReason.Credential:
                Need(await Session(db,tx,tenantA,1),"affected session initially active");
                Need(await Exec(db,tx,"UPDATE c07_drill_session SET active=0,revision=revision+1 WHERE tenant_id=@t AND session_id=@s AND revision=1 AND active=1",
                    ("@t",B(tenantA)),("@s",B(G(100))))==1,"scoped revocation");
                Need(!await Session(db,tx,tenantA,1)&&await Session(db,tx,tenantB,1),"no other tenant revocation");
                break;
            case C07IncidentReason.TenantLeak:
            case C07IncidentReason.Ransomware:
            case C07IncidentReason.Database:
                await Availability(db,tx,reason==C07IncidentReason.Database?G(201):G(200),1,0);
                Need(await Resource(db,tx,tenantA,tenantA,reason==C07IncidentReason.Database?G(201):G(200)) is null,
                    "affected resource isolated");
                Need(await Resource(db,tx,tenantB,tenantB,G(200)) is not null,"other resource still available");
                break;
            case C07IncidentReason.Service:
                Need(await Placement(db,tx,tenantA)==2,"dedicated placement before simulated outage");
                Need(await Exec(db,tx,"UPDATE c07_drill_service SET available=0 WHERE tenant_id=@t AND placement=2 AND available=1",
                    ("@t",B(tenantA)))==1,"scoped simulated outage");
                Need(await Placement(db,tx,tenantA) is null&&await Placement(db,tx,tenantB)==1,"dedicated outage no shared fallback");
                break;
        }
        return H("synthetic containment "+reason);
    }
    if(target==C07IncidentState.Investigated)
    {
        Need(await Resource(db,tx,tenantA,tenantB,G(200)) is null,"foreign evidence read denied");
        Need(await Resource(db,tx,tenantB,tenantB,G(200)) is {Length:32},"independent tenant evidence retained");
        return H("synthetic investigation, cause unknown until verified, local notice "+reason);
    }
    if(target==C07IncidentState.Recovered)
    {
        switch(reason)
        {
            case C07IncidentReason.Credential:
                Need(await Exec(db,tx,"UPDATE c07_drill_session SET active=1,revision=revision+1 WHERE tenant_id=@t AND session_id=@s AND revision=2 AND active=0",
                    ("@t",B(tenantA)),("@s",B(G(100))))==1,"synthetic replacement session");
                Need(!await Session(db,tx,tenantA,1)&&await Session(db,tx,tenantA,3)&&await Session(db,tx,tenantB,1),
                    "old session never returns and B untouched");
                return H("replacement session revision 3");
            case C07IncidentReason.TenantLeak:
                await Availability(db,tx,G(200),0,1);
                var a=await Resource(db,tx,tenantA,tenantA,G(200));
                var b=await Resource(db,tx,tenantB,tenantB,G(200));
                Need(a is not null&&b is not null&&!a.SequenceEqual(b),"different exact tenant digests");
                Need(await Resource(db,tx,tenantA,tenantB,G(200)) is null&&
                    await Resource(db,tx,tenantB,tenantA,G(200)) is null,"cross-scope reads fail both ways");
                return Hex(a!);
            case C07IncidentReason.Ransomware:
            case C07IncidentReason.Database:
                var resource=reason==C07IncidentReason.Database?G(201):G(200);
                var hash=await Restore(db,tx,resource,now,reason==C07IncidentReason.Database);
                await Availability(db,tx,resource,0,1);
                return hash;
            case C07IncidentReason.Service:
                Need(await Exec(db,tx,"UPDATE c07_drill_service SET available=1 WHERE tenant_id=@t AND placement=2 AND available=0",
                    ("@t",B(tenantA)))==1,"restore exact dedicated service");
                Need(await Placement(db,tx,tenantA)==2&&await Placement(db,tx,tenantB)==1,"placement preserved");
                return H("dedicated service health restored, shared independent");
        }
    }
    if(target==C07IncidentState.Reviewed)
        return H("synthetic postmortem; owner G10; followup at 24h; residual lab-only risk "+reason);
    if(target==C07IncidentState.Closed)
        return H("synthetic independent review; no open fixture checks "+reason);
    throw new InvalidOperationException("Unsupported drill stage.");
}

C07IncidentLockedSnapshot Snapshot(C07IncidentScope scope,C07IncidentReason reason,
    C07IncidentState from,int seed,C07CustodyEntry entry,DateTimeOffset now)
{
    var to=(C07IncidentState)((int)from+1);
    C07IncidentPrincipal Principal(int n)=>new(scope.Realm,scope.TenantId,scope.BranchId,
        G(seed+n),G(seed+n+1),G(seed+n+2),G(seed+n+3),1,1,1);
    var author=Principal(1);var reviewer=Principal(5);
    var intent=new C07IncidentIntent(scope,author,from,to,(int)from,1,G(seed+9),1,G(seed+10),reason,entry.EntrySha256);
    C07IncidentAuthority Auth(C07IncidentPrincipal p,C07IncidentDuty duty,int n)=>
        new(scope,p,duty,to,G(seed+n),1,1,now.AddMinutes(-5),now.AddMinutes(5),true,null);
    var policy=new C07IncidentPolicyRevision(1,TimeSpan.FromMinutes(5),TimeSpan.FromMinutes(3),
        now.AddMinutes(-5),now.AddMinutes(5),true);
    var evidence=new C07IncidentEvidence(intent,entry.EvidenceId,RequiredFacts(to),now,true);
    var authority=Auth(author,C07IncidentDuty.Author,9);
    if(!RequiresIndependentApproval(to))
        return new(new(scope,from,(int)from),intent,policy,authority,evidence,now,null,null);
    var proof=new C07IncidentMfa(intent,author,G(seed+12),now);
    var reviewProof=new C07IncidentMfa(intent,reviewer,G(seed+13),now);
    var approval=new C07IncidentApproval(intent,G(seed+14),Auth(reviewer,C07IncidentDuty.IndependentReviewer,15),
        reviewProof,now,now.AddMinutes(2));
    return new(new(scope,from,(int)from),intent,policy,authority,evidence,now,proof,approval);
}
async Task<C07CustodyEntry> Advance(C07IncidentScope scope,C07IncidentReason reason,int step,string previous,bool commit)
{
    await using var db=await Connect();
    await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted);
    int seed=10000+(int)reason*1000+step*30;
    try
    {
        var target=(C07IncidentState)(step+1);
        var before=await Clock(db,tx);
        var artifact=await Simulate(db,tx,reason,target,before);
        var now=await Clock(db,tx);
        var entry=C07EvidenceCustodyPolicy.Seal(scope,reason,step,G(seed+11),G(seed+1),now,artifact,previous)
            ??throw new InvalidOperationException("Cannot seal custody.");
        var snap=Snapshot(scope,reason,(C07IncidentState)step,seed,entry,now);
        var ledger=new MySqlC07IncidentFixtureLedger(db,tx);
        async Task Deny(C07IncidentLockedSnapshot invalid,string label)
        {
            var result=await ledger.AppendAsync(invalid);
            Need(result.Status==C07FixtureWriteStatus.Denied,label);
        }
        await Deny(snap with {Evidence=snap.Evidence with {ManifestVerified=false}},"unverified manifest blocks transition");
        if(RequiresIndependentApproval(target))
        {
            await Deny(snap with {Approval=null},"missing independent approval");
            await Deny(snap with {AuthorProof=null},"missing MFA");
            await Deny(snap with {AuthorAuthority=snap.AuthorAuthority with {Active=false}},"revoked author");
        }
        if(target==C07IncidentState.Closed)
            await Deny(snap with {Evidence=snap.Evidence with {Facts=snap.Evidence.Facts&~C07IncidentFacts.NoOpenP0P1}},
                "open P0/P1 blocks closure");
        var result=await ledger.AppendAsync(snap);
        Need(result.Status==C07FixtureWriteStatus.Appended&&result.Version==step+1,"real ledger transition");
        if(commit) await tx.CommitAsync();else await tx.RollbackAsync();
        return entry;
    }
    catch{await tx.RollbackAsync();throw;}
}
async Task VerifyLedger(C07IncidentScope scope,C07IncidentReason reason,IReadOnlyList<C07CustodyEntry> chain)
{
    await using var db=await Connect();
    await using var cmd=Cmd(db,null,"""
        SELECT revision,manifest_sha256,evidence_id,actor_id,reason_code
        FROM c07_fixture_incident_event
        WHERE realm=1 AND tenant_id=@t AND branch_id=@b AND incident_id=@i ORDER BY revision
        """,("@t",B(scope.TenantId!.Value)),("@b",B(scope.BranchId!.Value)),("@i",B(scope.IncidentId)));
    string tail="";int n=0;
    await using(var reader=await cmd.ExecuteReaderAsync())
    {
        while(await reader.ReadAsync())
        {
            if(n>=chain.Count) throw new InvalidOperationException("Unexpected ledger event.");
            tail=Hex((byte[])reader.GetValue(1));
            Need(reader.GetInt64(0)==n+2&&tail==chain[n].EntrySha256&&
                ((byte[])reader.GetValue(2)).SequenceEqual(B(chain[n].EvidenceId))&&
                ((byte[])reader.GetValue(3)).SequenceEqual(B(chain[n].ActorId))&&reader.GetInt32(4)==(int)reason,
                "persisted event anchors exact custody entry");
            n++;
        }
    }
    Need(n==6&&C07EvidenceCustodyPolicy.Verify(chain,scope,reason,n,tail),"independently read committed anchor");
    Need(await Count(db,null,"SELECT COUNT(*) FROM c07_fixture_incident_head WHERE realm=1 AND tenant_id=@t AND branch_id=@b AND incident_id=@i AND state=7 AND revision=7",
        ("@t",B(scope.TenantId!.Value)),("@b",B(scope.BranchId!.Value)),("@i",B(scope.IncidentId)))==1,"terminal exact head");
    Need(!C07EvidenceCustodyPolicy.Verify(chain.Take(5).ToArray(),scope,reason,6,tail),"truncation denied");
    Need(!C07EvidenceCustodyPolicy.Verify(chain.Reverse().ToArray(),scope,reason,6,tail),"reordering denied");
    Need(!C07EvidenceCustodyPolicy.Verify(chain,scope with {TenantId=tenantB},reason,6,tail),"foreign custody denied");
    Need(!C07EvidenceCustodyPolicy.Verify(chain,scope,reason,6,H("false anchor")),"false independent anchor denied");
    var altered=chain.ToArray();altered[1]=altered[1] with {ArtifactSha256=H("altered artifact")};
    Need(!C07EvidenceCustodyPolicy.Verify(altered,scope,reason,6,tail),"tampered artifact denied");
    altered=chain.ToArray();altered[1]=altered[1] with {EvidenceId=altered[0].EvidenceId};
    Need(!C07EvidenceCustodyPolicy.Verify(altered,scope,reason,6,tail),"duplicated evidence denied");
    Need(!chain[0].ToString().Contains(chain[0].ArtifactSha256,StringComparison.Ordinal),"redacted custody");
}

try
{
    foreach(var reason in Enum.GetValues<C07IncidentReason>())
    {
        var scope=new C07IncidentScope(C07IncidentRealm.Tenant,tenantA,branch,G(100+(int)reason));
        var chain=new List<C07CustodyEntry>();
        for(int step=1;step<=6;step++)
        {
            var prior=chain.Count==0?C07EvidenceCustodyPolicy.Genesis:chain[^1].EntrySha256;
            // Real rollback of revocation or restore together with event/proofs.
            if((reason==C07IncidentReason.Credential&&step==2)||(reason==C07IncidentReason.Database&&step==4))
            {
                _=await Advance(scope,reason,step,prior,false);
                await using var verify=await Connect();
                Need(await Count(verify,null,"SELECT COUNT(*) FROM c07_fixture_incident_event WHERE realm=1 AND tenant_id=@t AND branch_id=@b AND incident_id=@i",
                    ("@t",B(tenantA)),("@b",B(branch)),("@i",B(scope.IncidentId)))==step-1,"rolled-back event absent");
                if(reason==C07IncidentReason.Credential)
                    Need(await Session(verify,null,tenantA,1),"rolled-back revocation unchanged");
                else Need(await Count(verify,null,"SELECT COUNT(*) FROM c07_drill_restore WHERE tenant_id=@t AND resource_id=@r",
                    ("@t",B(tenantA)),("@r",B(G(201))))==0,"rolled-back recovery rows absent");
            }
            chain.Add(await Advance(scope,reason,step,prior,true));
        }
        await VerifyLedger(scope,reason,chain);
        Console.WriteLine("PASS C07 I09 RB-0"+(int)reason+": six committed transitions, exact scoped action and authenticated custody anchors; synthetic only.");
    }
    await using var db=await Connect();
    Need(await Count(db,null,"SELECT COUNT(*) FROM c07_fixture_incident_event")==30,"30 committed events");
    Need(await Count(db,null,"SELECT COUNT(*) FROM c07_fixture_consumed_proof")==30,"30 unique consumed proofs");
    Need(await Count(db,null,"SELECT COUNT(*) FROM c07_drill_restore")==2000,"2000 exact restored rows");
    Need(await Count(db,null,"SELECT COUNT(*) FROM c07_drill_restore WHERE tenant_id=@t",("@t",B(tenantB)))==0,"B zero restored rows");
    Need(await Count(db,null,"SELECT COUNT(*) FROM c07_fixture_incident_head WHERE realm=1 AND tenant_id=@t AND branch_id=@b AND incident_id=@i AND state=1 AND revision=1",
        ("@t",B(tenantB)),("@b",B(branch)),("@i",B(G(101))))==1,"B untouched incident");
    Need(await Session(db,null,tenantB,1)&&await Placement(db,null,tenantB)==1,"B session and placement unchanged");
    Need(Hex((await Resource(db,null,tenantB,tenantB,G(200)))!)==H("B resource"),"B sentinel digest unchanged");
    foreach(var denied in new[]{"UPDATE c07_drill_resource SET digest=UNHEX(REPEAT('aa',32))",
        "UPDATE c07_drill_service SET placement=1","DELETE FROM c07_drill_restore",
        "UPDATE c07_fixture_incident_event SET reason_code=1"})
    {
        await using var command=Cmd(db,null,denied);
        try
        {
            await command.ExecuteNonQueryAsync();
            throw new InvalidOperationException("Restricted fixture principal unexpectedly allowed mutation.");
        }
        catch(MySqlException ex) when(ex.Number is 1142 or 1143){Need(true,"actual SQL privilege denial");}
    }
    Console.WriteLine($"PASS C07-03 I09: {checks} .NET/MySQL assertions, five synthetic runbooks, 30 committed events, 30 proofs, 2000 restored rows. No runtime authorization or production recovery claim.");
}
finally{CryptographicOperations.ZeroMemory(key);}
