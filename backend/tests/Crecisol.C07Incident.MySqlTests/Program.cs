using System.Data;
using Crecisol.Domain.Security;
using Crecisol.Infrastructure.Security;
using MySqlConnector;
using static Crecisol.Domain.Security.C07IncidentTransitionPolicy;

var dsn=Environment.GetEnvironmentVariable("C07_INCIDENT_FIXTURE_DSN")
    ??throw new InvalidOperationException("Disposable incident fixture DSN required.");
var config=new MySqlConnectionStringBuilder(dsn);
if(config.Server!="127.0.0.1"||config.Database!="crecisol_c07_fixture"||
   config.UserID!="c07_incident_writer_test"||config.Port is 0 or 3306)
    throw new InvalidOperationException("Only isolated random-port incident fixture permitted.");
int checks=0;
void Need(bool value,string name)
{
    if(!value) throw new InvalidOperationException("C07 I02 fixture failed: "+name);
    checks++; Console.WriteLine("PASS C07 I02 "+name);
}
Guid G(int id)=>new(id,0,0,new byte[8]);
var a=new C07IncidentScope(C07IncidentRealm.Tenant,G(1),G(2),G(3));
var b=a with {TenantId=G(4)};
var otherBranch=a with {BranchId=G(5)};
var platform=new C07IncidentScope(C07IncidentRealm.Platform,null,null,G(3));

async Task<DateTimeOffset> Clock()
{
    await using var db=new MySqlConnection(dsn);
    await db.OpenAsync();
    await using var command=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db);
    return new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await command.ExecuteScalarAsync())!,DateTimeKind.Utc));
}
var now=await Clock();

C07IncidentLockedSnapshot Build(C07IncidentScope scope,C07IncidentState from,long version,int seed,string? manifest=null)
{
    var to=(C07IncidentState)((int)from+1);
    C07IncidentPrincipal Principal(int i)=>new(scope.Realm,scope.TenantId,scope.BranchId,
        G(seed+i),G(seed+i+1),G(seed+i+2),G(seed+i+3),1,1,1);
    var author=Principal(1); var reviewer=Principal(5);
    var intent=new C07IncidentIntent(scope,author,from,to,version,1,G(seed+9),1,G(seed+10),
        C07IncidentReason.Credential,manifest??new string('a',64));
    C07IncidentAuthority Authority(C07IncidentPrincipal principal,C07IncidentDuty duty,int id)=>
        new(scope,principal,duty,to,G(seed+id),1,1,now.AddMinutes(-10),now.AddMinutes(10),true,null);
    var policy=new C07IncidentPolicyRevision(1,TimeSpan.FromMinutes(5),TimeSpan.FromMinutes(5),
        now.AddMinutes(-10),now.AddMinutes(10),true);
    var evidence=new C07IncidentEvidence(intent,G(seed+11),RequiredFacts(to),now.AddSeconds(-30),true);
    var auth=Authority(author,C07IncidentDuty.Author,9);
    if(!RequiresIndependentApproval(to))
        return new(new(scope,from,version),intent,policy,auth,evidence,now,null,null);
    var proof=new C07IncidentMfa(intent,author,G(seed+12),now.AddSeconds(-20));
    var reviewerProof=new C07IncidentMfa(intent,reviewer,G(seed+13),now.AddSeconds(-20));
    var approval=new C07IncidentApproval(intent,G(seed+14),
        Authority(reviewer,C07IncidentDuty.IndependentReviewer,15),reviewerProof,
        now.AddSeconds(-10),now.AddMinutes(3));
    return new(new(scope,from,version),intent,policy,auth,evidence,now,proof,approval);
}
async Task<C07FixtureWriteResult> Run(C07IncidentLockedSnapshot? snapshot,bool commit=true)
{
    await using var db=new MySqlConnection(dsn);
    await db.OpenAsync();
    await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted);
    try
    {
        var result=await new MySqlC07IncidentFixtureLedger(db,tx).AppendAsync(snapshot);
        if(commit) await tx.CommitAsync(); else await tx.RollbackAsync();
        return result;
    }
    catch
    {
        await tx.RollbackAsync();
        throw;
    }
}
void Status(C07FixtureWriteResult result,C07FixtureWriteStatus expected,long? revision,string name)=>
    Need(result.Status==expected&&result.Version==revision,name);

async Task<(int State,long Revision,long Events,long Proofs)> Read(C07IncidentScope scope)
{
    await using var db=new MySqlConnection(dsn);
    await db.OpenAsync();
    await using var cmd=new MySqlCommand("""
        SELECT h.state,h.revision,
          (SELECT COUNT(*) FROM c07_fixture_incident_event e WHERE e.realm=h.realm
             AND e.tenant_id=h.tenant_id AND e.branch_id=h.branch_id AND e.incident_id=h.incident_id),
          (SELECT COUNT(*) FROM c07_fixture_consumed_proof p WHERE p.realm=h.realm
             AND p.tenant_id=h.tenant_id AND p.branch_id=h.branch_id AND p.incident_id=h.incident_id)
        FROM c07_fixture_incident_head h
        WHERE h.realm=@realm AND h.tenant_id=@tenant AND h.branch_id=@branch AND h.incident_id=@incident
        """,db);
    cmd.Parameters.AddWithValue("@realm",(int)scope.Realm);
    cmd.Parameters.AddWithValue("@tenant",(scope.TenantId??Guid.Empty).ToByteArray(bigEndian:true));
    cmd.Parameters.AddWithValue("@branch",(scope.BranchId??Guid.Empty).ToByteArray(bigEndian:true));
    cmd.Parameters.AddWithValue("@incident",scope.IncidentId.ToByteArray(bigEndian:true));
    await using var reader=await cmd.ExecuteReaderAsync();
    if(!await reader.ReadAsync()) throw new InvalidOperationException("Missing exact fixture head.");
    return (reader.GetInt32(0),reader.GetInt64(1),reader.GetInt64(2),reader.GetInt64(3));
}
async Task AssertState(C07IncidentScope scope,int state,long rev,long events,long proofs,string name)=>
    Need(await Read(scope)==(state,rev,events,proofs),name);

async Task RejectDuplicate(C07IncidentLockedSnapshot snapshot,string name)
{
    try { await Run(snapshot); }
    catch(MySqlException ex) when(ex.Number==1062) { Need(true,name); return; }
    throw new InvalidOperationException("Expected exact MySQL duplicate-key denial: "+name);
}
async Task RejectPermission(string sql,string name)
{
    await using var db=new MySqlConnection(dsn);
    await db.OpenAsync();
    await using var cmd=new MySqlCommand(sql,db);
    try { await cmd.ExecuteNonQueryAsync(); }
    catch(MySqlException ex) when(ex.Number is 1142 or 1143) { Need(true,name); return; }
    throw new InvalidOperationException("Expected SQL privilege denial: "+name);
}

await AssertState(a,1,1,0,0,"initial A");
await AssertState(b,1,1,0,0,"initial B");
await AssertState(otherBranch,1,1,0,0,"initial other branch");
await AssertState(platform,1,1,0,0,"initial platform");
Status(await Run(null),C07FixtureWriteStatus.Denied,null,"missing snapshot");
var first=Build(a,C07IncidentState.Received,1,100);
var competitor=Build(a,C07IncidentState.Received,1,200);
Status(await Run(first with {Head=first.Head with {Scope=b}}),C07FixtureWriteStatus.Denied,null,"wrong locked scope");
Status(await Run(first with {AuthorAuthority=first.AuthorAuthority with {Active=false}}),
    C07FixtureWriteStatus.Denied,null,"inactive authority");
var results=await Task.WhenAll(Run(first),Run(competitor));
Need(results.Count(x=>x.Status==C07FixtureWriteStatus.Appended)==1&&
     results.Count(x=>x.Status==C07FixtureWriteStatus.Denied)==1,"two competing transactions exactly one commit");
var winner=results[0].Status==C07FixtureWriteStatus.Appended?first:competitor;
var winnerSeed=ReferenceEquals(winner,first)?100:200;
await AssertState(a,2,2,1,0,"CAS and event atomic");
await AssertState(b,1,1,0,0,"tenant B unchanged");
await AssertState(otherBranch,1,1,0,0,"other branch unchanged");
await AssertState(platform,1,1,0,0,"platform unchanged");
Status(await Run(winner),C07FixtureWriteStatus.ExactReplay,2,"exact replay stable receipt");
Status(await Run(Build(a,C07IncidentState.Received,1,winnerSeed,new string('b',64))),
    C07FixtureWriteStatus.Denied,null,"same key different intent denied");
Status(await Run(winner with {AuthorAuthority=winner.AuthorAuthority with {RevokedAtUtc=now}}),
    C07FixtureWriteStatus.Denied,null,"replay requires still-valid authority");
await AssertState(a,2,2,1,0,"replay no duplicate effect");

var contain=Build(a,C07IncidentState.Triaged,2,300);
Status(await Run(contain with {Approval=null}),C07FixtureWriteStatus.Denied,null,"no approval");
Status(await Run(contain with {AuthorProof=null}),C07FixtureWriteStatus.Denied,null,"no MFA");
Status(await Run(contain,false),C07FixtureWriteStatus.Appended,3,"uncommitted result then caller rollback");
await AssertState(a,2,2,1,0,"rollback preserves head event proofs");
Status(await Run(contain),C07FixtureWriteStatus.Appended,3,"committed containment");
await AssertState(a,3,3,2,2,"two distinct proofs consumed atomically");
Status(await Run(contain),C07FixtureWriteStatus.ExactReplay,3,"privileged exact replay");
await AssertState(a,3,3,2,2,"privileged replay no extra proof");

Status(await Run(Build(b,C07IncidentState.Received,1,400)),C07FixtureWriteStatus.Appended,2,"B independent transition");
var bc=Build(b,C07IncidentState.Triaged,2,500);
var bp=bc.AuthorProof!;
var ba=bc.Approval!;
await RejectDuplicate(bc with {AuthorProof=bp with {ProofId=contain.AuthorProof!.ProofId}},
    "cross-tenant reused author proof rejected");
await AssertState(b,2,2,1,0,"duplicate author proof rolls back CAS and event");
await RejectDuplicate(bc with {Approval=ba with {ReviewerProof=ba.ReviewerProof with
    {ProofId=contain.AuthorProof!.ProofId}}},"cross-duty reused reviewer proof rejected");
await AssertState(b,2,2,1,0,"second proof failure rolls back first proof and event");
await RejectDuplicate(bc with {Approval=ba with {ApprovalId=contain.Approval!.ApprovalId}},
    "reused independent approval rejected");
await AssertState(b,2,2,1,0,"approval uniqueness rollback");
Status(await Run(bc),C07FixtureWriteStatus.Appended,3,"B valid proof after rollback");
await AssertState(b,3,3,2,2,"B independently committed");

Status(await Run(Build(platform,C07IncidentState.Received,1,600)),
    C07FixtureWriteStatus.Appended,2,"platform separate exact realm");
await AssertState(platform,2,2,1,0,"platform independent ledger");
await AssertState(a,3,3,2,2,"platform operation cannot mutate A");
await AssertState(otherBranch,1,1,0,0,"other branch still untouched");

for(int state=3;state<7;state++)
{
    var s=Build(a,(C07IncidentState)state,state,700+state*100);
    if(state==6)
        Status(await Run(s with {Evidence=s.Evidence with
            {Facts=s.Evidence.Facts&~C07IncidentFacts.NoOpenP0P1}}),
            C07FixtureWriteStatus.Denied,null,"open P0/P1 blocks closure");
    Status(await Run(s),C07FixtureWriteStatus.Appended,state+1,"lifecycle transition "+state);
}
await AssertState(a,7,7,6,6,"terminal head six immutable events six consumed proofs");
Status(await Run(Build(a,C07IncidentState.Closed,7,1500)),
    C07FixtureWriteStatus.Denied,null,"terminal cannot reopen");
await AssertState(a,7,7,6,6,"terminal remains intact");

await RejectPermission("UPDATE c07_fixture_incident_event SET reason_code=2","event UPDATE denied");
await RejectPermission("DELETE FROM c07_fixture_incident_event","event DELETE denied");
await RejectPermission("UPDATE c07_fixture_consumed_proof SET duty=1","proof UPDATE denied");
await RejectPermission("DELETE FROM c07_fixture_consumed_proof","proof DELETE denied");
await RejectPermission("DELETE FROM c07_fixture_incident_head","head DELETE denied");
await RejectPermission("UPDATE c07_fixture_incident_head SET incident_id=UNHEX(REPEAT('11',16))","scope UPDATE denied");
await RejectPermission("SELECT User FROM mysql.user","system table SELECT denied");
await AssertState(a,7,7,6,6,"privilege attacks did not alter terminal ledger");
Console.WriteLine($"PASS C07-03 I02: {checks} real .NET/MySQL fixture checks; synthetic authority only, no production schema or access.");
