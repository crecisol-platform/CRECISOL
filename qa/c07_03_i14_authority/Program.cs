using Crecisol.C07LockedAuthority;
using Crecisol.Domain.Security;
using Crecisol.Infrastructure.Security;
using MySqlConnector;

var dsn=Environment.GetEnvironmentVariable("C07_I14_WRITER_DSN")??throw new InvalidOperationException("fixture writer required");
var issuer=Environment.GetEnvironmentVariable("C07_I14_ISSUER_DSN")??throw new InvalidOperationException("fixture issuer required");
var reader=new MySqlConnectionStringBuilder(issuer);
if(reader.Server!="127.0.0.1"||reader.Port is 0 or 3306||reader.Database!="crecisol_c07_fixture"||reader.UserID!="c07_i14_issuer_test")
    throw new InvalidOperationException("isolated issuer only");
int checks=0;
void Need(bool ok,string label)
{
    if(!ok) throw new InvalidOperationException("I14 NO-GO: "+label);
    checks++;Console.WriteLine("PASS I14 "+label);
}
Guid G(int n)=>new(n,0,0,new byte[8]);
var a=new C07IncidentScope(C07IncidentRealm.Tenant,G(1),G(2),G(3));
var b=a with{TenantId=G(4)};
var branch=a with{BranchId=G(5)};
var platform=new C07IncidentScope(C07IncidentRealm.Platform,null,null,G(3));
var service=new LockedFixtureAuthority(dsn);
FixtureCommand Command(C07IncidentScope scope,int seed,int step=1)=>new(scope,G(seed+40+step),G(seed+1));
async Task Expect(FixtureCommand command,C07FixtureWriteStatus status,long? version,string label)
{
    var r=await service.ExecuteAsync(command);
    Need(r.Status==status&&r.Version==version,label);
}
async Task State(C07IncidentScope scope,int state,long version,long events,long proofs,string label)
{
    await using var db=new MySqlConnection(dsn);await db.OpenAsync();
    await using var q=new MySqlCommand("""
        SELECT h.state,h.revision,
          (SELECT COUNT(*) FROM c07_fixture_incident_event e WHERE e.realm=h.realm AND e.tenant_id=h.tenant_id
           AND e.branch_id=h.branch_id AND e.incident_id=h.incident_id),
          (SELECT COUNT(*) FROM c07_fixture_consumed_proof p WHERE p.realm=h.realm AND p.tenant_id=h.tenant_id
           AND p.branch_id=h.branch_id AND p.incident_id=h.incident_id)
        FROM c07_fixture_incident_head h
        WHERE h.realm=@realm AND h.tenant_id=@tenant AND h.branch_id=@branch AND h.incident_id=@incident
        """,db);
    q.Parameters.AddWithValue("@realm",(int)scope.Realm);
    q.Parameters.AddWithValue("@tenant",(scope.TenantId??Guid.Empty).ToByteArray(bigEndian:true));
    q.Parameters.AddWithValue("@branch",(scope.BranchId??Guid.Empty).ToByteArray(bigEndian:true));
    q.Parameters.AddWithValue("@incident",scope.IncidentId.ToByteArray(bigEndian:true));
    await using var r=await q.ExecuteReaderAsync();
    Need(await r.ReadAsync()&&r.GetInt32(0)==state&&r.GetInt64(1)==version&&r.GetInt64(2)==events&&r.GetInt64(3)==proofs,label);
}
async Task Change(string sql,int id)
{
    await using var db=new MySqlConnection(issuer);await db.OpenAsync();
    await using var q=new MySqlCommand(sql,db);
    q.Parameters.AddWithValue("@id",G(id).ToByteArray(bigEndian:true));
    Need(await q.ExecuteNonQueryAsync()==1,"independent issuer changed one row");
}
async Task DeniedSql(string connection,string sql,string label)
{
    await using var db=new MySqlConnection(connection);await db.OpenAsync();
    await using var q=new MySqlCommand(sql,db);
    try {await q.ExecuteNonQueryAsync();}
    catch(MySqlException e) when(e.Number is 1142 or 1143){Need(true,label);return;}
    throw new InvalidOperationException("Expected privilege denial: "+label);
}
var first=Command(a,100);
await State(a,1,1,0,0,"initial tenant A");
await Expect(first with{SessionId=G(201)},C07FixtureWriteStatus.Denied,null,"foreign session cannot select prepared intent");
await Expect(first with{Scope=b},C07FixtureWriteStatus.Denied,null,"foreign tenant cannot select prepared intent");
await Expect(first with{Scope=branch},C07FixtureWriteStatus.Denied,null,"foreign branch cannot select prepared intent");
await Expect(first with{Scope=platform},C07FixtureWriteStatus.Denied,null,"platform cannot select tenant intent");
await Expect(first with{RequestId=G(9999)},C07FixtureWriteStatus.Denied,null,"unprepared request denied");
await Expect(first with{Scope=a with{BranchId=null}},C07FixtureWriteStatus.Denied,null,"missing branch cannot widen scope");
var race=await Task.WhenAll(service.ExecuteAsync(first),service.ExecuteAsync(first));
Need(race.Count(r=>r.Status==C07FixtureWriteStatus.Appended&&r.Version==2)==1&&
     race.Count(r=>r.Status==C07FixtureWriteStatus.ExactReplay&&r.Version==2)==1,"concurrent prepared request commits once");
await State(a,2,2,1,0,"triage event atomic");
await Expect(first,C07FixtureWriteStatus.ExactReplay,2,"current authority permits replay");
await Expect(Command(a,100,2),C07FixtureWriteStatus.Appended,3,"persisted distinct reviewer and two proofs");
await State(a,3,3,2,2,"containment event and proofs committed");
await Expect(Command(a,100,2),C07FixtureWriteStatus.ExactReplay,3,"privileged replay does not consume more proofs");
await Change("UPDATE c07_i14_authority SET active=0,revoked_at=UTC_TIMESTAMP(6) WHERE authority_id=@id",133);
await Expect(Command(a,100,2),C07FixtureWriteStatus.Denied,null,"revoked reviewer denies replay");
await State(a,3,3,2,2,"revocation preserves committed history");

await Expect(Command(b,200),C07FixtureWriteStatus.Appended,2,"tenant B independent triage");
await Change("UPDATE c07_i14_session SET session_revision=session_revision+1 WHERE session_id=@id",202);
await Expect(Command(b,200,2),C07FixtureWriteStatus.Denied,null,"stale reviewer revision denies containment");
await State(b,2,2,1,0,"stale reviewer cannot mutate head or proofs");
await Change("UPDATE c07_i14_session SET active=0,revoked_at=UTC_TIMESTAMP(6) WHERE session_id=@id",201);
await Expect(Command(b,200),C07FixtureWriteStatus.Denied,null,"revoked author session denies old receipt");

await Expect(Command(branch,300),C07FixtureWriteStatus.Appended,2,"other branch independent triage");
// Simulate authority revocation already holding the authority row lock. The
// command must wait for the independent transaction; after commit it must deny.
await using(var db=new MySqlConnection(issuer))
{
    await db.OpenAsync();
    await using var tx=await db.BeginTransactionAsync();
    await using var update=new MySqlCommand("UPDATE c07_i14_authority SET active=0,revoked_at=UTC_TIMESTAMP(6) WHERE authority_id=@id",db,tx);
    update.Parameters.AddWithValue("@id",G(332).ToByteArray(bigEndian:true));
    Need(await update.ExecuteNonQueryAsync()==1,"revocation lock acquired");
    var pending=service.ExecuteAsync(Command(branch,300,2));
    await Task.Delay(250);
    Need(!pending.IsCompleted,"transition waits while authority revocation is uncommitted");
    await tx.CommitAsync();
    var result=await pending;
    Need(result.Status==C07FixtureWriteStatus.Denied&&result.Version is null,"committed revocation observed before mutation");
}
await State(branch,2,2,1,0,"revocation race leaves ledger untouched");
await Expect(Command(platform,400),C07FixtureWriteStatus.Appended,2,"platform authority is separate");
await Change("UPDATE c07_i14_session SET valid_until=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE session_id=@id",402);
await Expect(Command(platform,400,2),C07FixtureWriteStatus.Denied,null,"expired reviewer session denies containment");
await State(platform,2,2,1,0,"platform no privilege escalation");
await DeniedSql(dsn,"UPDATE c07_i14_authority SET active=1","writer cannot manufacture authority");
await DeniedSql(dsn,"UPDATE c07_i14_session SET session_revision=1","writer cannot refresh session revision");
await DeniedSql(dsn,"UPDATE c07_i14_prepared SET manifest_verified=1","writer cannot alter prepared evidence");
await DeniedSql(dsn,"UPDATE c07_i14_policy SET active=1","writer cannot activate policy");
await DeniedSql(issuer,"UPDATE c07_fixture_incident_head SET state=2,revision=2","issuer cannot write incident head");
await DeniedSql(issuer,"DELETE FROM c07_fixture_incident_event","issuer cannot delete ledger event");
await State(a,3,3,2,2,"tenant A final independent read");
await State(b,2,2,1,0,"tenant B final independent read");
await State(branch,2,2,1,0,"branch final independent read");
await State(platform,2,2,1,0,"platform final independent read");
Console.WriteLine($"PASS C07 I14: {checks} real MySQL locked-source, revocation, isolation and privilege assertions; synthetic authority only.");
