using System.Security.Cryptography;
using MySqlConnector;

const string Database="crecisol_c07_admission_fixture";
string Dsn(string role)
{
    string raw=Environment.GetEnvironmentVariable("C07_I17_"+role.ToUpperInvariant())
        ??throw new InvalidOperationException("Fixture DSN required");
    var b=new MySqlConnectionStringBuilder(raw);
    if(b.Server!="127.0.0.1"||b.Port is 0 or 3306||b.Database!=Database||
       b.UserID!="c07_i17_"+role||b.Pooling||b.AllowLoadLocalInfile)
        throw new InvalidOperationException("Isolated fixture role required");
    return b.ConnectionString;
}
var issuer=Dsn("issuer");var gate=Dsn("gate");var janitor=Dsn("janitor");var reader=Dsn("reader");
int checks=0;
void Need(bool ok,string label)
{
    if(!ok)throw new InvalidOperationException("I17 NO-GO: "+label);
    checks++;Console.WriteLine("PASS I17 "+label);
}
Guid G(int n)=>new(n,0,0,new byte[8]);
byte[] Tenant(int scope)=>(scope==3?Guid.Empty:G(scope)).ToByteArray(bigEndian:true);
int Realm(int scope)=>scope==3?2:1;
byte[] Ticket()=>SHA256.HashData(RandomNumberGenerator.GetBytes(32));
async Task<string> Call(string dsn,string procedure,int scope,long epoch,int slot,byte[] digest,int? realm=null)
{
    await using var db=new MySqlConnection(dsn);await db.OpenAsync();
    await using var q=new MySqlCommand("CALL "+procedure+"(@r,@t,@e,@s,@d)",db);
    q.Parameters.AddWithValue("@r",realm??Realm(scope));q.Parameters.AddWithValue("@t",Tenant(scope));
    q.Parameters.AddWithValue("@e",epoch);q.Parameters.AddWithValue("@s",slot);q.Parameters.AddWithValue("@d",digest);
    return (string)(await q.ExecuteScalarAsync()??throw new InvalidOperationException("Missing closed outcome"));
}
Task<string> Issue(int scope,long epoch,int slot,byte[] digest)=>Call(issuer,"i17_issue",scope,epoch,slot,digest);
Task<string> Admit(int scope,long epoch,int slot,byte[] digest,int? realm=null)=>Call(gate,"i17_admit",scope,epoch,slot,digest,realm);
async Task<string> Rotate(long epoch)
{
    await using var db=new MySqlConnection(janitor);await db.OpenAsync();
    await using var q=new MySqlCommand("CALL i17_rotate(@e)",db);q.Parameters.AddWithValue("@e",epoch);
    return (string)(await q.ExecuteScalarAsync()??throw new InvalidOperationException("Missing rotation outcome"));
}
async Task<(long Epoch,int Global,int Shared,int A,int B,int Platform,int Issued,int Consumed,int Admitted,int Rows)> Read()
{
    await using var db=new MySqlConnection(reader);await db.OpenAsync();
    await using var q=new MySqlCommand("""
        SELECT epoch,used,shared_used,
         (SELECT used FROM i17_scope WHERE scope_id=1),
         (SELECT used FROM i17_scope WHERE scope_id=2),
         (SELECT used FROM i17_scope WHERE scope_id=3),
         (SELECT COUNT(*) FROM i17_slot WHERE ticket_digest IS NOT NULL),
         (SELECT COUNT(*) FROM i17_slot WHERE outcome<>0),
         (SELECT COUNT(*) FROM i17_slot WHERE outcome=1),
         (SELECT COUNT(*) FROM i17_slot)
        FROM i17_window WHERE singleton=1
        """,db);
    await using var r=await q.ExecuteReaderAsync();
    if(!await r.ReadAsync())throw new InvalidOperationException("Missing fixture window");
    return (r.GetInt64(0),r.GetInt32(1),r.GetInt32(2),r.GetInt32(3),r.GetInt32(4),r.GetInt32(5),
        r.GetInt32(6),r.GetInt32(7),r.GetInt32(8),r.GetInt32(9));
}
async Task DenySql(string dsn,string statement,string label)
{
    await using var db=new MySqlConnection(dsn);await db.OpenAsync();
    await using var q=new MySqlCommand(statement,db);
    try {await q.ExecuteNonQueryAsync();}
    catch(MySqlException e) when(e.Number is 1142 or 1143 or 1370){Need(true,label);return;}
    throw new InvalidOperationException("Expected privilege denial: "+label);
}
Need(await Read()==(1L,0,0,0,0,0,0,0,0,48),"initial 48 fixed slots");
Need(await Rotate(1)=="DENIED","premature rotation rejected");
var fault=Ticket();
Need(await Issue(1,1,16,fault)=="ISSUED","fault slot prepared by independent issuer");
try
{
    await Admit(1,1,16,fault);
    throw new InvalidOperationException("Rollback probe did not execute");
}
catch(MySqlException e) when(e.Number==1644&&e.Message.Contains("I17_ROLLBACK_PROBE",StringComparison.Ordinal))
{
    Need(true,"real receipt failure raised after budget update");
}
Need(await Read()==(1L,0,0,0,0,0,1,0,0,48),"receipt failure rolls back both counters");
var tickets=new Dictionary<(int Scope,int Slot),byte[]>();
for(int scope=1;scope<=3;scope++)
    for(int slot=1;slot<=15;slot++)
        tickets[(scope,slot)]=Ticket();
// Independent preparation has a fixed 16-slot capacity; not attacker-supplied rows.
foreach(var x in tickets)
    if(await Issue(x.Key.Scope,1,x.Key.Slot,x.Value)!="ISSUED")
        throw new InvalidOperationException("Bounded preparation failed");
Need((await Read()).Issued==46,"46 prepared tickets including fault slot");
Need(await Issue(1,1,17,Ticket())=="DENIED","slot beyond bound denied");
Need(await Issue(1,1,1,Ticket())=="DENIED","issuer cannot replace existing ticket");
Need(await Issue(4,1,1,Ticket())=="DENIED","unregistered tenant cannot allocate");
Need(await Admit(1,1,1,tickets[(2,1)])=="DENIED","wrong tenant digest denied");
Need(await Admit(1,1,1,tickets[(1,1)],2)=="DENIED","platform realm cannot borrow tenant ticket");
Need(await Admit(3,1,1,tickets[(1,1)])=="DENIED","tenant token cannot be used by platform");
Need(await Admit(1,0,1,tickets[(1,1)])=="DENIED","stale generation denied");
Need(await Admit(1,1,0,tickets[(1,1)])=="DENIED","invalid slot denied");
Need(await Admit(1,1,1,Ticket())=="DENIED","unissued digest denied");
Need(await Read()==(1L,0,0,0,0,0,46,0,0,48),"invalid requests allocate no additional storage");
// 50 requests per scope, 15 distinct issued tickets and 35 concurrent
// replays. A goes first, deliberately exhausting the shared burst.
async Task Flood(int scope,int allowed)
{
    var outcomes=await Task.WhenAll(Enumerable.Range(0,50).Select(i=>
        Admit(scope,1,i%15+1,tickets[(scope,i%15+1)])));
    Need(outcomes.Count(x=>x=="ADMITTED")==allowed,"exact reserved capacity scope "+scope);
    Need(outcomes.Count(x=>x=="LIMITED")==15-allowed,"exact limited distinct tickets scope "+scope);
    Need(outcomes.Count(x=>x=="DUPLICATE")==35,"exact replay denials scope "+scope);
}
await Flood(1,8);
Need(await Read()==(1L,8,4,8,0,0,46,15,8,48),"tenant A consumed all shared burst but no other guarantee");
await Task.WhenAll(Flood(2,4),Flood(3,4));
Need(await Read()==(1L,16,4,8,4,4,46,45,16,48),"global 16 cap with all guarantees preserved");
Need(await Admit(1,1,16,fault)=="LIMITED","failed ticket cannot bypass exhausted capacity");
Need(await Read()==(1L,16,4,8,4,4,46,46,16,48),"all issued slots bounded");
Need(await Admit(1,1,1,tickets[(1,1)])=="DUPLICATE","replay never reserves second capacity");
await DenySql(gate,"UPDATE i17_window SET used=0","gate cannot reset global counter");
await DenySql(gate,"SELECT * FROM i17_slot","gate cannot enumerate ticket digests");
await DenySql(gate,"CALL i17_rotate(1)","gate cannot rotate");
await DenySql(gate,"CALL i17_issue(1,UNHEX(REPEAT('11',16)),1,1,UNHEX(REPEAT('ab',32)))","gate cannot issue");
await DenySql(issuer,"UPDATE i17_slot SET outcome=1","issuer cannot manufacture receipt");
await DenySql(issuer,"CALL i17_admit(1,UNHEX(REPEAT('11',16)),1,1,UNHEX(REPEAT('ab',32)))","issuer cannot admit");
await DenySql(janitor,"DELETE FROM i17_slot","janitor cannot delete records directly");
await DenySql(reader,"UPDATE i17_scope SET used=0","audit reader cannot alter capacity");
// Wait only within the CI execution; no wall-clock input to the procedures.
await using(var db=new MySqlConnection(reader))
{
    await db.OpenAsync();
    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(70));
    while(true)
    {
        await using var q=new MySqlCommand("SELECT UTC_TIMESTAMP(6)>=deadline_utc FROM i17_window WHERE singleton=1",db);
        if(Convert.ToBoolean(await q.ExecuteScalarAsync(timeout.Token)))break;
        await Task.Delay(200,timeout.Token);
    }
}
Need(await Admit(2,1,1,tickets[(2,1)])=="DENIED","expired epoch rejected before recycling");
Need(await Issue(2,1,16,Ticket())=="DENIED","expired issuer denied");
var rotations=await Task.WhenAll(Rotate(1),Rotate(1));
Need(rotations.Count(x=>x=="ROTATED")==1&&rotations.Count(x=>x=="DENIED")==1,"concurrent expiry recycling exactly once");
Need(await Read()==(2L,0,0,0,0,0,0,0,0,48),"expired ticket metadata cleared without new rows");
Need(await Admit(1,1,1,tickets[(1,1)])=="DENIED","old ticket denied after recycle");
var next=Ticket();
Need(await Issue(1,2,1,next)=="ISSUED","new generation issuance");
Need(await Admit(1,2,1,tickets[(1,1)])=="DENIED","old digest with new epoch denied");
Need(await Admit(1,2,1,next)=="ADMITTED","new generation guarantee recovered");
Need(await Read()==(2L,1,0,1,0,0,1,1,1,48),"final independent count constant");
Console.WriteLine($"PASS C07 I17: {checks} real MySQL assertions; 150 concurrent attempts; 48 fixed slots; 16 global cap; guarantees 4+4+4; shared burst 4; synthetic only.");
