using System.Security.Cryptography;
using System.Text;
using Crecisol.C07DependentSecurity;
using MySqlConnector;

string Env(string name)=>Environment.GetEnvironmentVariable(name)
    ??throw new InvalidOperationException("Missing disposable fixture configuration.");
string dsn=Env("C07_DEPENDENT_FIXTURE_DSN");
var cfg=new MySqlConnectionStringBuilder(dsn);
if(cfg.Server!="127.0.0.1"||cfg.Port is 0 or 3306||cfg.Pooling||
   cfg.Database!="crecisol_c07_dependent_fixture"||cfg.UserID!="c07_dependent_writer_test")
    throw new InvalidOperationException("Disposable fixture only.");
byte[] key=Convert.FromHexString(Env("C07_DEPENDENT_FIXTURE_KEY"));
var ledger=new Ledger(dsn,key);
Guid G(int n)=>new(n,0,0,new byte[8]);
string Hash(string s)=>Common.Hash(Encoding.UTF8.GetBytes(s));
var a=new Scope(G(1),G(100),G(101),1);
var b=a with {Tenant=G(2)};
var reviewer=a with {Actor=G(102),Account=G(103)};
var now=DateTimeOffset.UtcNow;
var issued=now.AddMinutes(-1);var expires=now.AddMinutes(2);
string tokenA=Hash(Env("C07_DEPENDENT_TOKEN_A")),tokenB=Hash(Env("C07_DEPENDENT_TOKEN_B")),
       tokenAlt=Hash(Env("C07_DEPENDENT_TOKEN_ALT"));
int checks=0;
void Need(bool ok,string name)
{
    if(!ok) throw new InvalidOperationException("C07 I07 failed: "+name);
    checks++;
}
byte[] Sign(PaymentIntent i)=>HMACSHA256.HashData(key,Commerce.Canonical(i));
byte[] Flip(byte[] data){var copy=data.ToArray();copy[0]^=1;return copy;}
long Int(object? value)=>Convert.ToInt64(value);
async Task<long> Scalar(string sql)
{
    await using var db=new MySqlConnection(dsn);await db.OpenAsync();
    await using var cmd=new MySqlCommand(sql,db);return Int(await cmd.ExecuteScalarAsync());
}
async Task DenySql(string sql,string name)
{
    try{await Scalar(sql);}
    catch(MySqlException e) when(e.Number is 1142 or 1143){Need(true,name);return;}
    throw new InvalidOperationException("Expected privilege rejection: "+name);
}
try
{
    var offer=new Offer(a.Tenant,G(10),1,1000,1,1500,"HNL",tokenA,issued,expires,false);
    var i=new PaymentIntent(a,G(10),1,G(200),G(201),1150,"HNL",tokenA);
    var sig=Sign(i);
    Need(Commerce.Evaluate(offer,i,sig,key,now)==new Receipt(1150,"HNL"),"canonical amount");
    Need(Commerce.Amount(offer with {UnitPrice=1,TaxBasisPoints=5000})==2,"half-up rounding fixture");
    Need(Commerce.Amount(offer with {UnitPrice=long.MaxValue}) is null,"overflow");
    Need(Commerce.Amount(offer with {Quantity=1001}) is null,"quantity bound");
    Need(Commerce.Amount(offer with {TaxBasisPoints=-1}) is null,"tax bound");
    Need(Commerce.Amount(offer with {Currency="XXX"}) is null,"currency");
    Need(Commerce.Evaluate(offer,i with {ClaimedAmount=1149},Sign(i with {ClaimedAmount=1149}),key,now) is null,"price manipulation even signed");
    Need(Commerce.Evaluate(offer,i with {Currency="USD"},Sign(i with {Currency="USD"}),key,now) is null,"currency mutation");
    Need(Commerce.Evaluate(offer,i with {OfferRevision=2},Sign(i with {OfferRevision=2}),key,now) is null,"stale revision");
    Need(Commerce.Evaluate(offer,i with {Scope=b},Sign(i with {Scope=b}),key,now) is null,"cross tenant");
    Need(Commerce.Evaluate(offer with {Revoked=true},i,sig,key,now) is null,"revocation");
    Need(Commerce.Evaluate(offer,i,sig,key,expires) is null,"expiry exact");
    Need(Commerce.Evaluate(offer,i,Flip(sig),key,now) is null,"bad webhook MAC");
    Need(Commerce.Evaluate(offer,i,sig,Flip(key),now) is null,"wrong webhook key");
    Need(Commerce.Evaluate(offer,i with {RequestId=G(300)},sig,key,now) is null,"signature binds request");
    Need(await ledger.Redeem(i,Flip(sig))==WriteResult.Denied,"DB rejects invalid signature");
    var cheaper=i with {ClaimedAmount=1};
    Need(await ledger.Redeem(cheaper,Sign(cheaper))==WriteResult.Denied,"DB price not browser price");
    var cross=i with {Scope=b};
    Need(await ledger.Redeem(cross,Sign(cross))==WriteResult.Denied,"DB cross tenant QR");
    Need(await ledger.Redeem(i,sig,abort:true)==WriteResult.Denied,"abort after update and append");
    Need(await Scalar("SELECT COUNT(*) FROM c07_effect")==0&&await Scalar("SELECT SUM(used) FROM c07_offer")==0,"rollback both");
    var results=await Task.WhenAll(Enumerable.Range(0,50).Select(_=>ledger.Redeem(i,sig)));
    Need(results.Count(x=>x==WriteResult.Applied)==1&&results.Count(x=>x==WriteResult.Duplicate)==49,"50 concurrent requests exactly one effect");
    Need(await Scalar("SELECT COUNT(*) FROM c07_effect")==1&&await Scalar("SELECT SUM(amount) FROM c07_effect")==1150,"one exact amount");
    var different=i with {RequestId=G(202),WebhookId=G(203)};
    Need(await ledger.Redeem(different,Sign(different))==WriteResult.Denied,"consumed QR never repeated");
    var alt=i with {OfferId=G(11),TokenHash=tokenAlt,RequestId=G(204)};
    Need(await ledger.Redeem(alt,Sign(alt))==WriteResult.Denied,"webhook unique across offers");
    Need(await Scalar("SELECT used FROM c07_offer WHERE tenant_id=UNHEX('00000001000000000000000000000000') AND offer_id=UNHEX('0000000B000000000000000000000000')")==0,"webhook conflict rolled back");
    alt=alt with {WebhookId=G(205),RequestId=i.RequestId};
    Need(await ledger.Redeem(alt,Sign(alt))==WriteResult.Denied,"idempotency key unique across offers");
    alt=alt with {RequestId=G(206)};
    Need(await ledger.Redeem(alt,Sign(alt))==WriteResult.Applied,"new valid intent");
    var independent=i with {Scope=b,TokenHash=tokenB};
    Need(await ledger.Redeem(independent,Sign(independent))==WriteResult.Applied,"other tenant independent key namespace");
    Need(await Scalar("SELECT COUNT(*) FROM c07_effect")==3&&await Scalar("SELECT SUM(amount) FROM c07_effect")==3450,"three independent exact effects");

    var refund=new RefundState(a,G(400),2,1150,200,"HNL");
    var ri=new RefundIntent(a,refund.PaymentId,2,950,"HNL",G(401));
    var review=new RefundReview(ri,reviewer,issued,expires,true,true);
    Need(Commerce.Refund(refund,ri,review,now),"bounded refund");
    foreach(long amount in new[]{-1L,0L,951L,long.MaxValue})
    {
        var change=ri with {Amount=amount};
        Need(!Commerce.Refund(refund,change,review with {Intent=change},now),"refund amount rejected");
    }
    Need(!Commerce.Refund(refund,ri,review with {Reviewer=a},now),"self approval");
    Need(!Commerce.Refund(refund,ri,review with {Reviewer=reviewer with {Account=a.Account}},now),"aliased account");
    Need(!Commerce.Refund(refund,ri,review with {Reviewer=reviewer with {Tenant=b.Tenant}},now),"cross tenant review");
    Need(!Commerce.Refund(refund,ri,review with {MfaVerified=false},now),"missing MFA");
    Need(!Commerce.Refund(refund,ri,review with {Authorized=false},now),"missing authority");
    Need(!Commerce.Refund(refund,ri,review,expires),"expired approval");
    Need(!Commerce.Refund(refund with {Version=3},ri,review,now),"stale refund version");
    Need(!Commerce.Refund(refund,ri with {Currency="USD"},review,now),"refund currency");

    var bytes=Encoding.UTF8.GetBytes("<script>synthetic</script> & plain text");
    var media=new Media(a.Tenant,G(500),2,bytes.Length,Common.Hash(bytes),"text/plain",Scan.Clean,true);
    var acl=new MediaAcl(a,media.Id,media.Revision,3,true);
    var grant=new MediaGrant(a,media.Id,media.Revision,3,Hash("synthetic-fixture-link"),issued,expires,true);
    string? Read(Media m,MediaAcl x,MediaGrant g,Scope s,byte[] content,string? token=null,DateTimeOffset? time=null)
        =>PrivateContent.Read(m,x,g,s,token??grant.TokenHash,content,time??now);
    var rendered=Read(media,acl,grant,a,bytes);
    Need(rendered is not null&&!rendered.Contains("<script>",StringComparison.Ordinal)&&
         rendered.Contains("&lt;script&gt;",StringComparison.Ordinal),"encoded text no executable markup");
    foreach(var scan in new[]{Scan.Quarantine,Scan.Rejected,Scan.Unavailable,(Scan)99})
        Need(Read(media with {Scan=scan},acl,grant,a,bytes) is null,"scan gate");
    Need(Read(media,acl,grant,b,bytes) is null,"copied link other tenant");
    Need(Read(media,acl,grant,a with {Actor=G(501)},bytes) is null,"copied link other actor");
    Need(Read(media,acl,grant,a with {Revision=2},bytes) is null,"revoked session revision");
    Need(Read(media,acl with {CanRead=false},grant,a,bytes) is null,"revoked ACL");
    Need(Read(media,acl with {Revision=4},grant,a,bytes) is null,"ACL revision mismatch");
    Need(Read(media,acl,grant with {Active=false},a,bytes) is null,"revoked link");
    Need(Read(media,acl,grant,a,bytes,time:expires) is null,"expired link");
    Need(Read(media,acl,grant,a,bytes,token:Hash("other")) is null,"wrong token");
    Need(Read(media with {Id=G(502)},acl,grant,a,bytes) is null,"other object");
    Need(Read(media with {Private=false},acl,grant,a,bytes) is null,"not private");
    Need(Read(media with {Type="image/svg+xml"},acl,grant,a,bytes) is null,"unsupported format");
    Need(Read(media,acl,grant,a,Flip(bytes)) is null,"content digest tampered");
    Need(PrivateContent.EncodeText([0xff,0xff]) is null,"invalid UTF8");
    Need(PrivateContent.EncodeText([0]) is null,"NUL");
    Need(PrivateContent.EncodeText(new byte[4097]) is null,"size bound");
    Need(PrivateContent.EncodeText(Encoding.UTF8.GetBytes("safe text"))=="safe text","valid text");

    var head=new CaseHead(a.Tenant,G(20),3,Stage.Approved,Hash("case-a"));
    var ci=new CaseIntent(a,head.Id,3,Stage.Approved,Stage.Closed,G(600),head.ContentHash,Hash("synthetic-attachment"));
    var ca=new CaseAcl(a,head.Id,3,true,true);
    var approval=new CaseApproval(ci,reviewer,G(601),issued,expires,true,true);
    var attachment=new CaseAttachment(a.Tenant,head.Id,3,Scan.Clean,Hash("synthetic-attachment"));
    Need(Cases.CanRead(head,ca,a),"exact timeline scope");
    Need(!Cases.CanRead(head,ca,b),"timeline cross tenant denied");
    Need(!Cases.CanRead(head,ca with {Id=G(700)},a),"timeline IDOR denied");
    Need(!Cases.CanRead(head,ca with {MayRead=false},a),"timeline ACL denied");
    Need(Cases.Transition(head,ci,ca,approval,attachment,now),"valid closure");
    Need(!Cases.Transition(head,ci,ca,approval,null,now),"missing closure evidence");
    Need(!Cases.Transition(head,ci,ca,approval,attachment with {Scan=Scan.Unavailable},now),"scanner unavailable");
    Need(!Cases.Transition(head,ci,ca,approval,attachment with {Tenant=b.Tenant},now),"foreign attachment");
    Need(!Cases.Transition(head,ci,ca,approval,attachment with {Version=2},now),"stale attachment");
    Need(!Cases.Transition(head,ci,ca,approval,attachment with {Digest=Hash("other-clean-attachment")},now),"clean attachment substitution denied");
    Need(!Cases.Transition(head,ci with {AttachmentHash=Hash("other-clean-attachment")},ca,approval,attachment with {Digest=Hash("other-clean-attachment")},now),"approval binds attachment hash");
    Need(!Cases.Transition(head,ci,ca with {MayTransition=false},approval,attachment,now),"transition denied");
    Need(!Cases.Transition(head,ci,ca,approval with {Reviewer=a},attachment,now),"independent reviewer");
    Need(!Cases.Transition(head,ci,ca,approval with {MfaVerified=false},attachment,now),"reviewer MFA");
    Need(!Cases.Transition(head,ci,ca,approval with {Active=false},attachment,now),"revoked approval");
    Need(!Cases.Transition(head,ci,ca,approval,attachment,expires),"expired approval");
    Need(!Cases.Transition(head with {ContentHash=Hash("changed")},ci,ca,approval,attachment,now),"modified content");
    Need(!Cases.Transition(head with {Version=4},ci,ca,approval,attachment,now),"stale version");
    Need(!Cases.Transition(head,ci with {RequestId=G(602)},ca,approval,attachment,now),"approval binds request");
    Need(!Cases.Transition(head with {Stage=Stage.Open},ci,ca,approval,attachment,now),"no skipped phase");
    Need(!Cases.Transition(head with {Stage=Stage.Closed},ci,ca,approval,attachment,now),"terminal");
    Need(await ledger.Close(ci,ca,approval,attachment,abort:true)==WriteResult.Denied,"case rollback");
    Need(await Scalar("SELECT COUNT(*) FROM c07_case_event")==0&&await Scalar("SELECT SUM(revision) FROM c07_case")==6,"case rollback exact");
    var closes=await Task.WhenAll(Enumerable.Range(0,20).Select(_=>ledger.Close(ci,ca,approval,attachment)));
    Need(closes.Count(x=>x==WriteResult.Applied)==1&&closes.Count(x=>x==WriteResult.Denied)==19,"20 concurrent closures one event");
    Need(await Scalar("SELECT COUNT(*) FROM c07_case_event")==1,"one immutable event");
    Need(await Scalar("SELECT revision FROM c07_case WHERE tenant_id=UNHEX('00000002000000000000000000000000')")==3,"other case tenant untouched");
    await DenySql("UPDATE c07_effect SET amount=1","immutable effect");
    await DenySql("DELETE FROM c07_case_event","immutable case event");
    await DenySql("UPDATE c07_offer SET unit_price=1","server price protected");
    await DenySql("UPDATE c07_case SET content_hash=UNHEX(REPEAT('aa',32))","case content protected");
    await DenySql("SELECT User FROM mysql.user","system schema denied");
    Console.WriteLine($"PASS C07-03 I07: {checks} real .NET/MySQL checks; 50 concurrent commercial intents and 20 concurrent case closes; isolated fixtures only.");
}
finally{CryptographicOperations.ZeroMemory(key);}
