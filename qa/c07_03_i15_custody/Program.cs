using System.Security.Cryptography;
using System.Text;
using Crecisol.C07CustodyFixture;
using Crecisol.Domain.Security;
using MySqlConnector;

string Env(string name)=>Environment.GetEnvironmentVariable(name)??throw new InvalidOperationException("Fixture configuration missing");
var writer=Env("C07_I15_WRITER");var reader=Env("C07_I15_READER");var policy=Env("C07_I15_POLICY");
var disposer=Env("C07_I15_DISPOSER");var mutator=Env("C07_I15_MUTATOR");
foreach(var (dsn,user) in new[]{(policy,"c07_i15_policy"),(disposer,"c07_i15_disposer"),(mutator,"c07_i15_mutator")})
    DurableCustody.Require(dsn,user);
byte[] key=RandomNumberGenerator.GetBytes(32),wrongKey=RandomNumberGenerator.GetBytes(32);
byte[] payload=Encoding.UTF8.GetBytes("C07-I15-SYNTHETIC-CANARY-"+Guid.NewGuid().ToString("N"));
var w=new DurableCustody(writer,key,"c07_i15_writer");
var v=new DurableCustody(reader,key,"c07_i15_reader");
int checks=0;
void Need(bool value,string label)
{
    if(!value)throw new InvalidOperationException("I15 NO-GO: "+label);
    checks++;Console.WriteLine("PASS I15 "+label);
}
Guid G(int n)=>new(n,0,0,new byte[8]);
var a=new C07IncidentScope(C07IncidentRealm.Tenant,G(1),G(2),G(3));
var b=a with{TenantId=G(4)};
var branch=a with{BranchId=G(5)};
var platform=new C07IncidentScope(C07IncidentRealm.Platform,null,null,G(3));
async Task Expect(C07IncidentScope s,Verification status,int present,int disposed,string label)=>
    Need(await v.VerifyAsync(s)==new Verified(status,present,disposed),label);
async Task<int> Sql(string dsn,string sql,C07IncidentScope s,int ordinal=1)
{
    await using var db=new MySqlConnection(dsn);await db.OpenAsync();
    await using var q=DurableCustody.Scoped(db,null,sql,s);
    q.Parameters.AddWithValue("@n",ordinal);
    return await q.ExecuteNonQueryAsync();
}
async Task Deny(string dsn,string sql,C07IncidentScope s,string label,params int[] errors)
{
    try{await Sql(dsn,sql,s);}
    catch(MySqlException e) when(errors.Contains(e.Number)){Need(true,label);return;}
    throw new InvalidOperationException("Expected SQL denial: "+label);
}
const string Where=" WHERE realm=@r AND tenant_id=@t AND branch_id=@b AND incident_id=@i";
const string Dispose="CALL i15_dispose(@r,@t,@b,@i,@n)";
async Task SetPolicy(C07IncidentScope s,string setting)=>
    Need(await Sql(policy,"UPDATE i15_policy SET "+setting+Where,s)==1,"independent policy change");
try
{
    await Expect(a,Verification.Empty,0,0,"initial empty tenant A");
    await Expect(b,Verification.Empty,0,0,"initial empty tenant B");
    await Expect(a with{BranchId=null},Verification.Invalid,0,0,"missing branch denies");
    await Expect(a with{IncidentId=G(999)},Verification.Invalid,0,0,"unknown object denies");
    Need(!await w.AppendAsync(a,G(10),G(90),new byte[4097]),"oversize denied before write");
    Need(!await w.AppendAsync(a,G(10),G(90),[]),"empty payload denied");
    Need(!await w.AppendAsync(a,G(10),G(90),payload,true),"rollback before commit");
    await Expect(a,Verification.Empty,0,0,"rollback restores anchor and entries");
    var race=await Task.WhenAll(w.AppendAsync(a,G(10),G(90),payload),w.AppendAsync(a,G(10),G(90),payload));
    Need(race.Count(x=>x)==1,"concurrent duplicate exactly one commit");
    await Expect(a,Verification.Complete,1,0,"independent connection authenticates committed payload");
    for(int i=11;i<=15;i++)Need(await w.AppendAsync(a,G(i),G(90),payload),"bounded chain append");
    Need(!await w.AppendAsync(a,G(16),G(90),payload),"seventh entry denied");
    await Expect(a,Verification.Complete,6,0,"six entries verified against durable anchor");
    Need(await w.AppendAsync(b,G(10),G(91),payload),"same evidence ID separate tenant");
    Need(await w.AppendAsync(branch,G(10),G(92),payload),"separate branch");
    Need(await w.AppendAsync(platform,G(10),G(93),payload),"separate platform");
    foreach(var s in new[]{b,branch,platform})await Expect(s,Verification.Complete,1,0,"independent scoped verification");
    Need((await new DurableCustody(reader,wrongKey,"c07_i15_reader").VerifyAsync(a)).Status==Verification.Invalid,"wrong key denied");
    // A fixture-only fault principal can flip binary fields, never modify the
    // chain anchor, metadata or receipts. Flip the same bit back after each test.
    foreach(var field in new[]{"ciphertext","tag","nonce"})
    {
        string flip=$"UPDATE i15_payload SET {field}=CONCAT(CHAR(ASCII(LEFT({field},1)) ^ 1 USING binary),SUBSTRING({field},2))"+Where+" AND ordinal=@n";
        Need(await Sql(mutator,flip,a)==1,"controlled binary fault "+field);
        await Expect(a,Verification.Invalid,0,0,"tampered "+field+" denied");
        Need(await Sql(mutator,flip,a)==1,"restore controlled fault");
        await Expect(a,Verification.Complete,6,0,"restored chain verifies");
    }
    await using(var db=new MySqlConnection(reader))
    {
        await db.OpenAsync();
        await using var q=DurableCustody.Scoped(db,null,"SELECT ciphertext FROM i15_payload"+Where+" AND ordinal=@n",a);
        q.Parameters.AddWithValue("@n",1);
        var stored=(byte[])(await q.ExecuteScalarAsync()??throw new InvalidOperationException("payload missing"));
        Need(!stored.AsSpan().SequenceEqual(payload),"database stores ciphertext, not plaintext");
    }
    var e1=Crecisol.Infrastructure.Security.C07EvidenceCustodyPolicy.Seal(a,C07IncidentReason.Credential,1,G(10),G(90),
        DateTimeOffset.UtcNow,Convert.ToHexStringLower(SHA256.HashData(payload)),new string('0',64))!;
    var e2=Crecisol.Infrastructure.Security.C07EvidenceCustodyPolicy.Seal(b,C07IncidentReason.Credential,1,G(10),G(90),
        e1.RecordedUtc,e1.ArtifactSha256,new string('0',64))!;
    var encrypted=w.Encrypt(e1,payload);
    Need(w.Authenticate(e1,encrypted),"positive envelope oracle");
    Need(!w.Authenticate(e2,encrypted),"cross-tenant ciphertext transfer denied");
    Need(!w.Authenticate(e1 with{Ordinal=2},encrypted),"ordinal substitution denied");
    Need(!w.Authenticate(e1 with{ArtifactSha256=new string('b',64)},encrypted),"wrong artifact digest denied");
    await Deny(disposer,Dispose,b,"unsealed case denies disposition",1644);
    foreach(var s in new[]{a,b,branch,platform})await SetPolicy(s,"sealed=1");
    Need(!await w.AppendAsync(b,G(20),G(90),payload),"sealed chain cannot append");
    await Deny(disposer,Dispose,a,"retention not expired",1644);
    await Deny(disposer,Dispose,branch,"active hold prevents disposition",1644);
    await Deny(disposer,Dispose,a with{IncidentId=G(999)},"unregistered scope denies",1644);
    await Expect(a,Verification.Complete,6,0,"retention denial leaves A unchanged");
    await Expect(branch,Verification.Complete,1,0,"hold denial preserves payload");
    await Sql(disposer,Dispose,b);
    await Expect(b,Verification.Disposed,0,1,"authorized synthetic disposal preserves chain and receipt");
    await Deny(disposer,Dispose,b,"disposal replay denied",1644);
    await Expect(b,Verification.Disposed,0,1,"replay leaves one receipt");
    // Hold changes serialize against disposal. The uncommitted hold update
    // is observed after its commit; no delete based on stale policy.
    await using(var db=new MySqlConnection(policy))
    {
        await db.OpenAsync();await using var tx=await db.BeginTransactionAsync();
        await using var q=DurableCustody.Scoped(db,tx,"UPDATE i15_policy SET held=1"+Where,platform);
        Need(await q.ExecuteNonQueryAsync()==1,"hold transaction acquired");
        var pending=Deny(disposer,Dispose,platform,"committed concurrent hold prevents disposal",1644);
        await Task.Delay(200);
        Need(!pending.IsCompleted,"disposition waits for policy lock");
        await tx.CommitAsync();await pending;
    }
    await Expect(platform,Verification.Complete,1,0,"concurrent hold leaves platform evidence intact");
    await SetPolicy(branch,"held=0");
    await Sql(disposer,Dispose,branch);
    await Expect(branch,Verification.Disposed,0,1,"separately authorized hold release then disposition");
    await Expect(a,Verification.Complete,6,0,"other scopes unaffected by disposition");
    await Deny(writer,"UPDATE i15_policy SET held=0"+Where,a,"writer cannot change hold",1142,1143);
    await Deny(writer,"DELETE FROM i15_payload"+Where,a,"writer cannot delete ciphertext",1142,1143);
    await Deny(writer,"UPDATE i15_entry SET artifact_hash=UNHEX(REPEAT('bb',32))"+Where,a,"writer cannot alter chain",1142,1143);
    await Deny(reader,"UPDATE i15_anchor SET entries=0"+Where,a,"reader cannot change anchor",1142,1143);
    await Deny(policy,"DELETE FROM i15_payload"+Where,a,"policy officer cannot delete content",1142,1143);
    await Deny(disposer,"DELETE FROM i15_payload"+Where,a,"disposer has no raw DELETE",1142,1143);
    await Deny(disposer,"SELECT * FROM i15_payload"+Where,a,"disposer cannot read ciphertext",1142,1143);
    await Deny(mutator,"UPDATE i15_anchor SET entries=0"+Where,a,"fault principal cannot change anchor",1142,1143);
    await Deny(policy,"UPDATE i15_policy SET sealed=0"+Where,b,"sealed policy cannot reopen",1644);

    // An actual cross-scope transplant in the database, not only an in-memory
    // oracle. The test-only mutator is allowed to copy encrypted fields.
    await using(var db=new MySqlConnection(mutator))
    {
        await db.OpenAsync();
        await using var q=DurableCustody.Scoped(db,null,
            "SELECT nonce,tag,ciphertext FROM i15_payload"+Where+" AND ordinal=@n",a);
        q.Parameters.AddWithValue("@n",1);
        Envelope borrowed;
        await using(var r=await q.ExecuteReaderAsync())
        {
            if(!await r.ReadAsync())throw new InvalidOperationException("Source payload missing");
            borrowed=new((byte[])r.GetValue(0),(byte[])r.GetValue(1),(byte[])r.GetValue(2));
        }
        await using var original=DurableCustody.Scoped(db,null,
            "SELECT nonce,tag,ciphertext FROM i15_payload"+Where+" AND ordinal=@n",platform);
        original.Parameters.AddWithValue("@n",1);
        Envelope saved;
        await using(var r=await original.ExecuteReaderAsync())
        {
            if(!await r.ReadAsync())throw new InvalidOperationException("Target payload missing");
            saved=new((byte[])r.GetValue(0),(byte[])r.GetValue(1),(byte[])r.GetValue(2));
        }
        async Task Replace(Envelope e)
        {
            await using var replace=DurableCustody.Scoped(db,null,
                "UPDATE i15_payload SET nonce=@nonce,tag=@tag,ciphertext=@cipher"+Where+" AND ordinal=@n",platform);
            replace.Parameters.AddWithValue("@n",1);
            replace.Parameters.AddWithValue("@nonce",e.Nonce);replace.Parameters.AddWithValue("@tag",e.Tag);
            replace.Parameters.AddWithValue("@cipher",e.Ciphertext);
            Need(await replace.ExecuteNonQueryAsync()==1,"controlled cross-scope envelope replacement");
        }
        await Replace(borrowed);
        await Expect(platform,Verification.Invalid,0,0,"persisted tenant envelope transplanted to platform denied");
        await Replace(saved);
        await Expect(platform,Verification.Complete,1,0,"platform restored after mutation");
        await Expect(a,Verification.Complete,6,0,"source tenant unaffected");
    }

    Console.WriteLine($"PASS C07 I15: {checks} real MySQL and cryptographic assertions; synthetic custody and retention only.");
}
finally{CryptographicOperations.ZeroMemory(key);CryptographicOperations.ZeroMemory(wrongKey);CryptographicOperations.ZeroMemory(payload);}
