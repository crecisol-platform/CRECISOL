using System.Security.Cryptography;
using System.Text;
using Crecisol.Application.Identity;
using Crecisol.Infrastructure.Identity;
using MySqlConnector;

var dsn=Environment.GetEnvironmentVariable("C07_I19_DSN")??throw new InvalidOperationException("Missing disposable DSN.");
var cfg=new MySqlConnectionStringBuilder(dsn);
if(cfg.Server!="127.0.0.1"||cfg.Port is 0 or 3306||cfg.Database!="crecisol_c05"||
   cfg.UserID!="c07_i19_runtime"||cfg.AllowLoadLocalInfile)
    throw new InvalidOperationException("Disposable product schema required.");
byte[] key=RandomNumberGenerator.GetBytes(32);
using var flow=new MySqlOperationalIdentityFlow(dsn,key,RandomNumberGenerator.GetBytes(32),
    RandomNumberGenerator.GetBytes(32),new NoAuthentication(),new NoPasskeys(),RandomNumberGenerator.GetBytes(32));
int checks=0;
void Need(bool ok,string label)
{
    if(!ok)throw new InvalidOperationException("I19 NO-GO: "+label);
    checks++;Console.WriteLine("PASS I19 "+label);
}
byte[] Hash(string prefix,string value)=>HMACSHA256.HashData(key,Encoding.UTF8.GetBytes(prefix+value));
byte[] Tenant(int n)=>Convert.FromHexString(n.ToString("x32"));
var fields=new Dictionary<string,string>();
using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(5));
var ct=timeout.Token;
async Task<long> Scalar(string sql,params (string,object)[] parameters)
{
    await using var db=new MySqlConnection(dsn);await db.OpenAsync(ct);
    await using var q=new MySqlCommand(sql,db);
    foreach(var (name,value) in parameters)q.Parameters.AddWithValue("@"+name,value);
    return Convert.ToInt64(await q.ExecuteScalarAsync(ct));
}
const string Seconds="TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',UTC_TIMESTAMP(6))";
async Task<long> FreshWindow(long after=-1)
{
    while(true)
    {
        long seconds=await Scalar("SELECT "+Seconds);
        if(seconds/60>after&&seconds%60<=8)return seconds/60;
        await Task.Delay(200,ct);
    }
}
long window=await FreshWindow();
Task<OperationalIdentityResult> Terms(string host,string peer)=>
    flow.ExecuteAsync(new(host,peer,"terms",fields,null),ct);
async Task<int> Cohort(string host,IEnumerable<string> peers)
{
    int admitted=0;
    foreach(var group in peers.Chunk(20))
    {
        var outcomes=await Task.WhenAll(group.Select(p=>Terms(host,p)));
        admitted+=outcomes.Count(x=>x.Allowed);
    }
    return admitted;
}
async Task<long> Count(int tenant,string table)=>
    await Scalar("SELECT COUNT(*) FROM "+table+" WHERE tenant_id=@t AND window_utc=@w",
        ("t",Tenant(tenant)),("w",window));
async Task<long> Counter(int tenant,string bucket)=>
    await Scalar("SELECT COALESCE(MAX(attempts),0) FROM c05_identity_attempt_quota WHERE tenant_id=@t AND bucket_hmac=@b AND window_utc=@w",
        ("t",Tenant(tenant)),("b",Hash("C05/quota:",bucket)),("w",window));
const string A="tenant-a.example.test",B="tenant-b.example.test",C="tenant-c.example.test";
const string peer="192.0.2.1";
Need(await Cohort(A,Enumerable.Repeat(peer,90))==40,"real terms route cap forty and peer cap eighty");
Need(await Counter(1,"tenant")==80&&await Counter(1,"peer:"+peer)==90&&await Counter(1,"route:terms:"+peer)==80,
    "blocked peer does not continue charging aggregate");
Need(await Count(1,"c05_identity_attempt_quota")==3&&await Count(1,"c05_identity_abuse_signal")==2,
    "fixed peer cohort exact counters and deduplicated signals");
string Distinct(int i)=>"2001:db8::"+(i+1).ToString("x");
Need(await Cohort(A,Enumerable.Range(0,340).Select(Distinct))==320,"distributed peers cannot exceed existing tenant maximum");
Need(await Counter(1,"tenant")==420,"aggregate charges admitted peer attempts and saturating denials");
long rows=await Count(1,"c05_identity_attempt_quota");
Need(rows==643,"aggregate plus exactly 321 peer and 321 route counters");
Need(await Cohort(A,Enumerable.Range(400,20).Select(Distinct))==0,"exhausted tenant denies new peers");
Need(await Count(1,"c05_identity_attempt_quota")==rows&&await Counter(1,"tenant")==440,
    "exhausted tenant creates no new peer or route rows");
Need(await Count(1,"c05_identity_abuse_signal")==3,"one signal per exact peer route and tenant bucket");
Need(await Cohort(B,Enumerable.Range(0,10).Select(Distinct))==10,"other tenant retains independent capacity");
Need(await Counter(2,"tenant")==10&&await Count(2,"c05_identity_attempt_quota")==21,
    "independent tenant ledger exact");
Need(!(await Terms("unverified.example.test",peer)).Allowed,"unverified host denied before quota");
Need(await Count(1,"c05_identity_attempt_quota")==rows,"unverified host cannot allocate tenant counters");
Need(await Cohort(C,Enumerable.Repeat(peer,40))==40,"fault scope valid admissions before threshold");
try
{
    await Terms(C,peer);
    throw new InvalidOperationException("Storage error did not fail closed.");
}
catch(MySqlException e) when(e.Number==1644&&e.Message.Contains("I19_SIGNAL_FAILURE",StringComparison.Ordinal))
{
    Need(true,"real signal failure denies product request");
}
Need(await Counter(3,"tenant")==40&&await Counter(3,"peer:"+peer)==40&&await Counter(3,"route:terms:"+peer)==40,
    "all three ingress counters rolled back on failed signal");
Need(await Count(3,"c05_identity_abuse_signal")==0,"failed transaction leaves no signal");
var denied=await flow.ExecuteAsync(new("platform-admin.example.test",peer,"platform/sessions",fields,null),ct);
Need(!denied.Allowed,"platform no session denied");
Need(await Scalar("SELECT COUNT(*) FROM c05_platform_attempt_quota WHERE bucket_hmac=@h AND window_utc=@w AND attempts=1",
    ("h",Hash("C05/platform-quota:","peer:"+peer)),("w",window))==1,"platform uses same trusted DB minute and separate ledger");
Need(await Scalar("SELECT "+Seconds+" DIV 60")==window,"tenant assertions within one real DB minute");
async Task<long> PlatformCounter(string bucket,long w)=>
    await Scalar("SELECT COALESCE(MAX(attempts),0) FROM c05_platform_attempt_quota WHERE bucket_hmac=@h AND window_utc=@w",
        ("h",Hash("C05/platform-quota:",bucket)),("w",w));
async Task<long> PlatformRows(long w)=>
    await Scalar("SELECT COUNT(*) FROM c05_platform_attempt_quota WHERE window_utc=@w",("w",w));
async Task PlatformCohort(IEnumerable<string> peers)
{
    foreach(var group in peers.Chunk(20))
    {
        var outcomes=await Task.WhenAll(group.Select(p=>flow.ExecuteAsync(new("platform-admin.example.test",p,"platform/sessions",fields,null),ct)));
        if(outcomes.Any(x=>x.Allowed))throw new InvalidOperationException("Anonymous platform request unexpectedly authorized.");
    }
}
Need(await PlatformCounter("ingress:platform",window)==1&&await PlatformRows(window)==2,
    "first platform ingress reserves peer and aggregate independently");
long platformWindow=await FreshWindow(window);
Need(await PlatformRows(platformWindow)==0,"fresh DB platform minute has no previous counters");
await PlatformCohort(Enumerable.Repeat(peer,41));
Need(await PlatformCounter("peer:"+peer,platformWindow)==41&&
     await PlatformCounter("ingress:platform",platformWindow)==40&&await PlatformRows(platformWindow)==2,
    "platform peer denial does not charge aggregate");
await PlatformCohort(Enumerable.Range(0,380).Select(Distinct));
Need(await PlatformCounter("ingress:platform",platformWindow)==420&&await PlatformRows(platformWindow)==362,
    "distributed platform peers cannot allocate beyond aggregate ingress budget");
await PlatformCohort(Enumerable.Range(400,20).Select(Distinct));
Need(await PlatformCounter("ingress:platform",platformWindow)==440&&await PlatformRows(platformWindow)==362,
    "exhausted platform creates no new peer rows");
Need(await PlatformCounter("peer:"+Distinct(400),platformWindow)==0,
    "post-exhaustion peer digest not inserted");
Need(await Count(1,"c05_identity_attempt_quota")==rows&&await Counter(1,"tenant")==440&&
     await Counter(2,"tenant")==10&&await Counter(3,"tenant")==40,
    "platform quota does not alter prior tenant ledgers");
Need(await Scalar("SELECT COUNT(*) FROM c05_platform_attempt_quota")==364,
    "exact aggregate and peer cardinality over two windows");
Need(await Scalar("SELECT "+Seconds+" DIV 60")==platformWindow,"platform assertions within its own real DB minute");
// The real product admission queues are tested with a DB lock, not a
// parallel limiter or a timing-only guess. Each held transaction blocks just
// one realm's aggregate before the other realm is exercised.
long bulkheadWindow=await FreshWindow(platformWindow);
Task<OperationalIdentityResult> TenantRequest(string p,CancellationToken token)=>
    flow.ExecuteAsync(new(B,p,"terms",fields,null),token);
Task<OperationalIdentityResult> PlatformRequest(string p,CancellationToken token)=>
    flow.ExecuteAsync(new("platform-admin.example.test",p,"platform/sessions",fields,null),token);
async Task HoldAggregate(MySqlConnection db,MySqlTransaction tx,bool platform)
{
    var sql=platform
        ? "INSERT INTO c05_platform_attempt_quota(bucket_hmac,window_utc,attempts) VALUES(@h,@w,0) ON DUPLICATE KEY UPDATE attempts=attempts"
        : "INSERT INTO c05_identity_attempt_quota(tenant_id,bucket_hmac,window_utc,attempts) VALUES(@t,@h,@w,0) ON DUPLICATE KEY UPDATE attempts=attempts";
    await using var command=new MySqlCommand(sql,db,tx);
    if(!platform)command.Parameters.AddWithValue("@t",Tenant(2));
    command.Parameters.AddWithValue("@h",platform?Hash("C05/platform-quota:","ingress:platform"):Hash("C05/quota:","tenant"));
    command.Parameters.AddWithValue("@w",bulkheadWindow);
    await command.ExecuteNonQueryAsync(ct);
}
var tenantHeld=new List<Task<OperationalIdentityResult>>();
await using(var holder=new MySqlConnection(dsn))
{
    await holder.OpenAsync(ct);
    await using var tx=await holder.BeginTransactionAsync(ct);
    await HoldAggregate(holder,tx,false);
    for(int j=0;j<39;j++)tenantHeld.Add(TenantRequest(peer,ct));
    using var cancellation=CancellationTokenSource.CreateLinkedTokenSource(ct);
    var cancelable=TenantRequest(peer,cancellation.Token);
    Need(tenantHeld.All(x=>!x.IsCompleted)&&!cancelable.IsCompleted,"tenant forty outstanding under real lock");
    var overflow=TenantRequest(peer,ct);
    Need(overflow.IsCompletedSuccessfully&&!(await overflow).Allowed,"tenant forty-first fails closed before DB");
    cancellation.Cancel();
    try
    {
        await cancelable.WaitAsync(TimeSpan.FromSeconds(3),ct);
        throw new InvalidOperationException("Queued tenant request ignored cancellation.");
    }
    catch(OperationCanceledException) when(cancellation.IsCancellationRequested&&!ct.IsCancellationRequested)
    {
        Need(true,"queued cancellation returned its outstanding reservation");
    }
    tenantHeld.Add(TenantRequest(peer,ct));
    Need(!tenantHeld[^1].IsCompleted,"replacement tenant request accepted into freed queue space");
    var overflowAgain=TenantRequest(peer,ct);
    Need(overflowAgain.IsCompletedSuccessfully&&!(await overflowAgain).Allowed,"tenant queue remains bounded after cancellation");
    var other=await PlatformRequest(peer,ct).WaitAsync(TimeSpan.FromSeconds(5),ct);
    Need(!other.Allowed&&await PlatformCounter("ingress:platform",bulkheadWindow)==1&&
         tenantHeld.All(x=>!x.IsCompleted),"platform completes quota reservation while all tenant requests are held");
    await tx.CommitAsync(ct);
}
Need((await Task.WhenAll(tenantHeld)).All(x=>x.Allowed),"all forty tenant requests drain after real lock release");
var platformHeld=new List<Task<OperationalIdentityResult>>();
await using(var holder=new MySqlConnection(dsn))
{
    await holder.OpenAsync(ct);
    await using var tx=await holder.BeginTransactionAsync(ct);
    await HoldAggregate(holder,tx,true);
    for(int j=0;j<24;j++)platformHeld.Add(PlatformRequest(peer,ct));
    Need(platformHeld.All(x=>!x.IsCompleted),"platform twenty-four outstanding under real lock");
    var overflow=PlatformRequest(peer,ct);
    Need(overflow.IsCompletedSuccessfully&&!(await overflow).Allowed,"platform twenty-fifth fails closed before DB");
    var wrongHost=flow.ExecuteAsync(new(B,peer,"platform/sessions",fields,null),ct);
    Need(wrongHost.IsCompletedSuccessfully&&!(await wrongHost).Allowed,"wrong platform host denied before queue");
    var other=await TenantRequest(Distinct(500),ct).WaitAsync(TimeSpan.FromSeconds(5),ct);
    Need(other.Allowed&&platformHeld.All(x=>!x.IsCompleted),"tenant completes real terms while platform requests are held");
    await tx.CommitAsync(ct);
}
Need((await Task.WhenAll(platformHeld)).All(x=>!x.Allowed),"drained platform requests cannot grant authentication");
Need(await PlatformCounter("ingress:platform",bulkheadWindow)==25&&
     await PlatformCounter("peer:"+peer,bulkheadWindow)==25,"platform only charges requests admitted to bounded queue");
Need(await Scalar("SELECT COALESCE(MAX(attempts),0) FROM c05_identity_attempt_quota WHERE tenant_id=@t AND bucket_hmac=@h AND window_utc=@w",
    ("t",Tenant(2)),("h",Hash("C05/quota:","tenant")),("w",bulkheadWindow))==41,"tenant only charges admitted, uncancelled requests");
Need(await Scalar("SELECT COUNT(*) FROM c05_identity_attempt_quota")==672&&
     await Scalar("SELECT COUNT(*) FROM c05_platform_attempt_quota")==366&&
     await Scalar("SELECT COUNT(*) FROM c05_identity_abuse_signal")==3,"bounded queues preserve exact prior and new ledger cardinalities");
Need(await Scalar("SELECT "+Seconds+" DIV 60")==bulkheadWindow,"bulkhead assertions within a fresh DB minute");
CryptographicOperations.ZeroMemory(key);
Console.WriteLine($"PASS C07 I19 runtime: {checks} assertions; real product terms/platform quotas, real C05 schema and role; no authentication grant.");

sealed class NoAuthentication : IOperationalIdentityCrypto
{
    // The constructor needs a dummy verifier. No credential operation is
    // permitted in this quota-specific test; original C05 suite tests crypto.
    public string HashPassword(string password)=>"quota-test-dummy-unused";
    public bool VerifyPassword(string password,string phc)=>throw new InvalidOperationException("Authentication outside test scope.");
    public bool VerifyTotp(byte[] seed,string code,DateTimeOffset now,long previous,out long step)=>throw new InvalidOperationException("MFA outside test scope.");
    public bool VerifyPairing(byte[] publicKey,string message,byte[] signature)=>throw new InvalidOperationException("Pairing outside test scope.");
}
sealed class NoPasskeys : IOperationalPasskeyCrypto
{
    private static InvalidOperationException Denied()=>new("Passkey outside test scope.");
    public string RegistrationOptions(byte[] account,IReadOnlyList<byte[]> excluded)=>throw Denied();
    public string AssertionOptions()=>throw Denied();
    public byte[] ReadCredentialId(string response)=>throw Denied();
    public Task<OperationalPasskey> RegisterAsync(string options,string response,Func<byte[],Task<bool>> unique,CancellationToken ct)=>throw Denied();
    public Task<uint> VerifyAsync(string options,string response,OperationalPasskey credential,byte[] account,CancellationToken ct)=>throw Denied();
}
