using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Application.Identity;
using Crecisol.CredentialSecurity;
using Crecisol.Domain.Authorization;
using Crecisol.Infrastructure.Identity;
using MySqlConnector;

namespace Crecisol.C06Delegation.FlowTests;

internal static class PrivacyReviewMfaFixture
{
    internal static async Task Run()
    {
        static MySqlConnectionStringBuilder Isolated(string variable,string user)
        {
            var ds=new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable(variable)
                ??throw new InvalidOperationException("Disposable review MFA DSN required."));
            if(ds.Server!="127.0.0.1"||ds.Database!="crecisol_c05"||ds.UserID!=user||ds.Port is 0 or 3306)
                throw new InvalidOperationException("Only isolated random-port review MFA fixture allowed.");
            return ds;
        }
        var fixture=Isolated("C06_DELEGATION_FIXTURE_DSN","c06_delegation_fixture_test");
        var runtime=Isolated("C06_PRIVACY_REVIEW_MFA_DSN","c06_privacy_mfa_test");
        var rollback=Isolated("C06_PRIVACY_REVIEW_MFA_ROLLBACK_DSN","c06_privacy_mfa_rollback_test");
        if(fixture.Port!=runtime.Port||fixture.Port!=rollback.Port)throw new InvalidOperationException("Fixture port mismatch.");
        await using var db=new MySqlConnection(fixture.ConnectionString);
        await db.OpenAsync();
        static Guid Id(string s)=>new(Convert.FromHexString(string.Concat(Enumerable.Repeat(s,16))),true);
        static byte[] Key(Guid id)=>id.ToByteArray(true);
        static string Hex(byte[] value)=>Convert.ToHexString(value);
        var t=Key(Id("11"));var a=Key(Id("35"));var b=Key(Id("36"));var ma=Key(Id("45"));var mb=Key(Id("46"));
        var tokenKey=RandomNumberGenerator.GetBytes(32);var enc=RandomNumberGenerator.GetBytes(32);
        var login=RandomNumberGenerator.GetBytes(32);var mailbox=RandomNumberGenerator.GetBytes(32);
        var seeds=new[]{TotpSha1Verifier.GenerateSeed(),TotpSha1Verifier.GenerateSeed()};
        var factors=new[]{Key(Guid.NewGuid()),Key(Guid.NewGuid())};
        var tokens=new[]{Hex(RandomNumberGenerator.GetBytes(32)),Hex(RandomNumberGenerator.GetBytes(32)),
            Hex(RandomNumberGenerator.GetBytes(32))};
        var ct=CancellationToken.None;
        int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 REVIEW MFA FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 REVIEW MFA "+label);
        }
        async Task<int> Exec(string sql,params (string,object)[] args)
        {
            await using var cmd=new MySqlCommand(sql,db);
            foreach(var (name,value) in args)cmd.Parameters.AddWithValue("@"+name,value);
            return await cmd.ExecuteNonQueryAsync(ct);
        }
        async Task<object?> Scalar(string sql,params (string,object)[] args)
        {
            await using var cmd=new MySqlCommand(sql,db);
            foreach(var (name,value) in args)cmd.Parameters.AddWithValue("@"+name,value);
            return await cmd.ExecuteScalarAsync(ct);
        }
        try
        {
            for(int i=0;i<2;i++)
            {
                var account=i==0?a:b;var member=i==0?ma:mb;var factor=factors[i];var seed=seeds[i];
                var nonce=RandomNumberGenerator.GetBytes(12);var cipher=new byte[seed.Length];var tag=new byte[16];
                try
                {
                    using(var aes=new AesGcm(enc,16))
                        aes.Encrypt(nonce,seed,cipher,tag,Encoding.UTF8.GetBytes("C05/operational/v1/factor:"+Hex(account)+Hex(factor)));
                    await Exec("""
                        INSERT INTO c05_identity_mfa_factor
                        (account_id,factor_id,factor_kind,protected_secret,secret_nonce,secret_tag,key_version,factor_state,enrolled_at_utc)
                        VALUES(@a,@f,1,@cipher,@nonce,@tag,1,1,UTC_TIMESTAMP(6)-INTERVAL 2 MINUTE)
                        """,("a",account),("f",factor),("cipher",cipher),("nonce",nonce),("tag",tag));
                }
                finally{CryptographicOperations.ZeroMemory(cipher);}
                foreach(var token in i==0?new[]{tokens[0],tokens[2]}:new[]{tokens[1]})
                {
                    var sid=Key(Guid.NewGuid());
                    var digest=HMACSHA256.HashData(tokenKey,Encoding.UTF8.GetBytes("C05/session:"+token));
                    try
                    {
                        await Exec("""
                            INSERT INTO c05_identity_session
                            (tenant_id,session_id,account_id,membership_id,token_hmac,session_family,mfa_factor_id,
                             mfa_verified_at_utc,issued_at_utc,expires_at_utc,last_seen_at_utc,auth_method)
                            VALUES(@t,@s,@a,@m,@h,@s,@f,UTC_TIMESTAMP(6)-INTERVAL 2 MINUTE,
                                   UTC_TIMESTAMP(6)-INTERVAL 2 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 25 MINUTE,
                                   UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,'TOTP')
                            """,("t",t),("s",sid),("a",account),("m",member),("h",digest),("f",factor));
                    }
                    finally{CryptographicOperations.ZeroMemory(digest);}
                }
            }
            var q=(byte[])(await Scalar("""
                SELECT request_id FROM c06_privacy_request WHERE tenant_id=@t AND account_id=@a
                    AND right_code='rectify' AND category_code='profile'
                """,("t",t),("a",Key(Id("31"))))??throw new InvalidOperationException("Missing confirmed synthetic receipt."));
            var requestId=new Guid(q,true);
            var crypto=new OperationalIdentityCrypto(new Argon2idPasswordHasher(PasswordHashingPolicy.Default,
                new KnownCompromisedPasswordScreen()));
            using var flow=new MySqlOperationalIdentityFlow(runtime.ConnectionString,tokenKey,enc,login,crypto,new OperationalPasskeyCrypto(),mailbox);
            using var rollbackFlow=new MySqlOperationalIdentityFlow(rollback.ConnectionString,tokenKey,enc,login,crypto,new OperationalPasskeyCrypto(),mailbox);
            Dictionary<string,string> Change(Dictionary<string,string> source,string name,string value)=>new(source,StringComparer.Ordinal){[name]=value};
            var fields=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["requestId"]=requestId.ToString("D"),["command"]="assess",["expectedRevision"]="0",
                ["policyRevision"]="1",["basisRevision"]="1",["authorityRevision"]="1",["outcome"]="further-review"
            };
            Task<OperationalIdentityResult> Call(string op,Dictionary<string,string> f,int who=0,string host="delegation-a.example.test")=>
                flow.ExecuteAsync(new(host,"::ffff:127.0.0.2",op,f,tokens[who]),ct);
            int wireChecks=0;
            void WireCheck(bool ok,string label)
            {
                if(!ok)throw new InvalidOperationException("C06-11 REVIEW HTTP FAIL "+label);
                wireChecks++;Console.WriteLine("PASS C06-11 REVIEW HTTP "+label);
            }
            static bool Shape(JsonElement element,params string[] fields)=>
                element.ValueKind==JsonValueKind.Object&&element.EnumerateObject().Select(p=>p.Name)
                    .Order(StringComparer.Ordinal).SequenceEqual(fields.Order(StringComparer.Ordinal));
            async Task<JsonElement> Json(DelegationWireFixture w,string op,Dictionary<string,string> f,int who=0,bool browser=false)
            {
                using var response=await w.Send(op,f,tokens[who],browser:browser);
                WireCheck(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl?.NoStore==true&&
                    response.Headers.CacheControl?.Private==true,op+" successful private no-store response");
                using var document=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                return document.RootElement.Clone();
            }
            async Task Denied(DelegationWireFixture w,string op,Dictionary<string,string> f,HttpStatusCode status,
                string label,int who=0,string host="delegation-a.example.test",string? raw=null,
                string? header=null,bool browser=false,bool csrf=true,bool anonymous=false)
            {
                using var response=await w.Send(op,f,anonymous?null:tokens[who],host,raw,header,browser:browser,csrf:csrf);
                WireCheck(response.StatusCode==status&&string.IsNullOrWhiteSpace(await response.Content.ReadAsStringAsync(ct))&&
                    (status==HttpStatusCode.NotFound||response.Headers.CacheControl?.NoStore==true),label);
            }
            async Task<C06PrivacyPreparation> Prepare(DelegationWireFixture w,Dictionary<string,string> f,int who=0)
            {
                var result=await Json(w,"privacy/review/prepare",f,who);
                Check(Shape(result,"challenge","expiresAtUtc")&&result.GetProperty("challenge").GetString() is {Length:64},
                    "actual review preparation");
                return new(result.GetProperty("challenge").GetString()!,result.GetProperty("expiresAtUtc").GetDateTimeOffset());
            }
            static Dictionary<string,string> Cursor(string value)=>new(StringComparer.Ordinal){["cursor"]=value};
            static Dictionary<string,string> Selector(Guid id)=>new(StringComparer.Ordinal){["requestId"]=id.ToString("D")};
            static bool CandidateShape(JsonElement row)=>Shape(row,"requestId","right","category","submittedAtUtc",
                "command","expectedRevision","policyRevision","basisRevision","authorityRevision","outcome");
            static bool ReviewReceipt(JsonElement row,Guid id,string revision)=>Shape(row,"requestId","eventId","revision",
                "outcome","status","disposition")&&row.GetProperty("requestId").GetGuid()==id&&
                row.GetProperty("eventId").GetGuid()!=Guid.Empty&&row.GetProperty("revision").GetString()==revision&&
                row.GetProperty("outcome").GetString()=="further-review"&&row.GetProperty("status").GetString()=="evaluation-recorded"&&
                row.GetProperty("disposition").GetString()=="pending";
            Dictionary<string,string> Confirm(Dictionary<string,string> f,C06PrivacyPreparation p,string code)=>
                new(f,StringComparer.Ordinal){["challenge"]=p.Challenge,["code"]=code};
            string Code(int who)=>TotpSha1Verifier.ComputeCode(seeds[who],TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow));
            async Task<long> Events()=>Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_review_event WHERE tenant_id=@t AND request_id=@q",("t",t),("q",q)));
            async Task<long> Provenance()=>Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_review_provenance WHERE tenant_id=@t AND request_id=@q",("t",t),("q",q)));
            async Task<long> Consumed()=>Convert.ToInt64(await Scalar("""
                SELECT COUNT(*) FROM c06_privacy_review_confirmation WHERE tenant_id=@t AND request_id=@q AND consumed_at_utc IS NOT NULL
                """,("t",t),("q",q)));
            async Task<object?> Counter(int who)=>await Scalar("""
                SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f
                """,("a",who==0?a:b),("f",factors[who]));
            async Task<long> SuccessAudit()=>Convert.ToInt64(await Scalar("""
                SELECT COUNT(*) FROM c05_identity_audit WHERE tenant_id=@t AND action_code='privacy/review/confirm'
                  AND outcome_code=1 AND actor_account_id IN(@a,@b)
                """,("t",t),("a",a),("b",b)));
            Check(!(await Call("privacy/review/prepare",fields)).Allowed,"feature disabled by default");
            await using(var disabled=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,enc,login,mailbox))
            {
                await Denied(disabled,"privacy/review/catalog",Cursor("start"),HttpStatusCode.NotFound,"disabled catalog is not registered");
                await Denied(disabled,"privacy/review/inspect",Selector(requestId),HttpStatusCode.NotFound,"disabled inspection is not registered");
                await Denied(disabled,"privacy/review/prepare",fields,HttpStatusCode.NotFound,"disabled preparation is not registered");
            }
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED","true");
            await using var wire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,enc,login,mailbox);
            var start=Cursor("start");
            await Denied(wire,"privacy/review/catalog",start,HttpStatusCode.Unauthorized,"catalog requires authentication",anonymous:true);
            await Denied(wire,"privacy/review/catalog",start,HttpStatusCode.Unauthorized,"catalog denies cross-tenant host",host:"delegation-b.example.test");
            await Denied(wire,"privacy/review/catalog",Change(start,"reviewerId",Id("35").ToString("D")),HttpStatusCode.BadRequest,"catalog rejects reviewer selector");
            await Denied(wire,"privacy/review/catalog",start,HttpStatusCode.BadRequest,"catalog rejects authority header",header:"X-Tenant-ID");
            await Denied(wire,"privacy/review/catalog",start,HttpStatusCode.BadRequest,"browser catalog requires CSRF",browser:true,csrf:false);
            var page=await Json(wire,"privacy/review/catalog",start,browser:true);
            WireCheck(Shape(page,"items","nextCursor")&&page.GetProperty("items").GetArrayLength() is >=2 and <=3,
                "first bounded page contains only eligible assigned metadata");
            var next=page.GetProperty("nextCursor").GetString();
            WireCheck(next is {Length:72},"encrypted continuation for fourth scanned assignment");
            var changed=Convert.FromBase64String(next!);changed[20]^=1;
            await Denied(wire,"privacy/review/catalog",Cursor(Convert.ToBase64String(changed)),HttpStatusCode.Unauthorized,"modified cursor rejected");
            await Denied(wire,"privacy/review/catalog",Cursor(next!),HttpStatusCode.Unauthorized,"cursor cannot move to another session of same actor",who:2);
            await Denied(wire,"privacy/review/catalog",Cursor(next!),HttpStatusCode.Unauthorized,"cursor cannot move to another reviewer",who:1);
            var lastPage=await Json(wire,"privacy/review/catalog",Cursor(next!));
            WireCheck(Shape(lastPage,"items","nextCursor")&&lastPage.GetProperty("items").GetArrayLength()<=1&&
                lastPage.GetProperty("nextCursor").ValueKind==JsonValueKind.Null,"second page finishes without fabricating eligible candidates");
            var all=page.GetProperty("items").EnumerateArray().Concat(lastPage.GetProperty("items").EnumerateArray()).ToArray();
            WireCheck(all.Length==3&&all.All(CandidateShape)&&all.Select(x=>x.GetProperty("requestId").GetGuid()).Distinct().Count()==3&&
                all.All(x=>x.GetProperty("right").GetString()!="erase"),"two pages return three distinct eligible assignments, omit withdrawn policy");
            var own=all.Single(x=>x.GetProperty("requestId").GetGuid()==requestId);
            WireCheck(own.GetProperty("command").GetString()=="assess"&&own.GetProperty("expectedRevision").GetString()=="0"&&
                own.GetProperty("outcome").GetString()=="further-review","server derives exact initial review command and decimal revision");
            var objectRow=all.Single(x=>x.GetProperty("right").GetString()=="object");
            WireCheck(objectRow.GetProperty("outcome").GetString()=="needs-evidence","missing legal evidence produces only pending assessment");
            var accessId=all.Single(x=>x.GetProperty("right").GetString()=="access").GetProperty("requestId").GetGuid();
            await Denied(wire,"privacy/review/inspect",Selector(accessId),HttpStatusCode.Unauthorized,"same-tenant unassigned reviewer denied",who:1);
            await Denied(wire,"privacy/review/inspect",Selector(Guid.NewGuid()),HttpStatusCode.Unauthorized,"unknown exact request denied");
            await Denied(wire,"privacy/review/inspect",Selector(requestId),HttpStatusCode.Unauthorized,"cross-tenant request inspection denied",host:"delegation-b.example.test");
            await Denied(wire,"privacy/review/inspect",Selector(requestId),HttpStatusCode.BadRequest,"duplicate selector denied",
                raw:"{\"requestId\":\""+requestId.ToString("D")+"\",\"requestId\":\""+requestId.ToString("D")+"\"}");
            var inspection=await Json(wire,"privacy/review/inspect",Selector(requestId));
            WireCheck(CandidateShape(inspection)&&inspection.GetProperty("requestId").GetGuid()==requestId&&
                inspection.GetProperty("outcome").GetString()=="further-review","exact inspection only exposes approved metadata");
            var otherPage=await Json(wire,"privacy/review/catalog",start,who:1);
            WireCheck(Shape(otherPage,"items","nextCursor")&&otherPage.GetProperty("items").GetArrayLength()==1&&
                otherPage.GetProperty("items")[0].GetProperty("requestId").GetGuid()==requestId&&
                otherPage.GetProperty("nextCursor").ValueKind==JsonValueKind.Null,"other reviewer sees only their assigned case");
            WireCheck(await Events()==0&&await Provenance()==0&&await Consumed()==0&&
                Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_review_confirmation WHERE tenant_id=@t AND request_id=@q",("t",t),("q",q)))==0,
                "catalog and inspection never create confirmation or evaluate");
            await Denied(wire,"privacy/review/prepare",Change(fields,"outcome","deferred"),HttpStatusCode.Unauthorized,"HTTP prepare rejects invented finding");
            Check(!(await Call("privacy/review/prepare",fields,0,"delegation-b.example.test")).Allowed,"foreign host tenant denied");
            Check(!(await Call("privacy/review/prepare",Change(fields,"tenantId",Id("22").ToString("D")))).Allowed,"untrusted tenant selector denied");
            Check(!(await Call("privacy/review/prepare",Change(fields,"command","attest"),1)).Allowed,"attest cannot create initial event");
            Check(!(await Call("privacy/review/prepare",Change(fields,"policyRevision","2"))).Allowed,"stale or invented policy revision denied");
            Check(!(await Call("privacy/review/prepare",Change(fields,"outcome","deferred"))).Allowed,"hold cannot silently refuse rectification");
            Check(!(await Call("privacy/review/prepare",Change(fields,"expectedRevision","00"))).Allowed,"noncanonical revision denied");
            var proof=await Prepare(wire,fields);
            Check(await Events()==0&&await Provenance()==0&&await Consumed()==0,"prepare does not evaluate or consume MFA");
            var code=Code(0);var before=await Counter(0);
            Check(!(await Call("privacy/review/confirm",Confirm(fields,proof,code),2)).Allowed,"other session of same actor cannot consume proof");
            Check(!(await Call("privacy/review/confirm",Confirm(fields,proof,code),1)).Allowed,"other reviewer cannot consume proof");
            var wrong=Enumerable.Range(0,1000000).Select(x=>x.ToString("D6",CultureInfo.InvariantCulture))
                .First(x=>Enumerable.Range(-2,5).All(delta=>x!=TotpSha1Verifier.ComputeCode(seeds[0],TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow)+delta)));
            Check(!(await Call("privacy/review/confirm",Confirm(fields,proof,wrong))).Allowed,"incorrect real TOTP denied");
            Check(Equals(await Counter(0),before)&&await Consumed()==0,"denials do not consume factor or confirmation");
            try
            {
                var failed=await rollbackFlow.ExecuteAsync(new("delegation-a.example.test","::ffff:127.0.0.2",
                    "privacy/review/confirm",Confirm(fields,proof,Code(0)),tokens[0]),ct);
                Check(!failed.Allowed,"restricted late provenance write denied");
            }
            catch(MySqlException ex) when(ex.Number==1142){Check(true,"restricted late provenance write denied");}
            Check(await Events()==0&&await Provenance()==0&&await Consumed()==0&&Equals(await Counter(0),before)&&await SuccessAudit()==0,
                "late review provenance failure rolls back MFA, confirmation, event and audit");
            await Denied(wire,"privacy/review/confirm",Confirm(fields,proof,Code(0)),HttpStatusCode.Unauthorized,
                "HTTP confirmation cannot use another session",who:2);
            var success=await Json(wire,"privacy/review/confirm",Confirm(fields,proof,Code(0)));
            Check(ReviewReceipt(success,requestId,"1"),"actual fresh MFA commits first review");
            WireCheck(ReviewReceipt(success,requestId,"1"),"first exact HTTP receipt is not disposition");
            Check(await Events()==1&&await Provenance()==1&&await Consumed()==1&&await SuccessAudit()==1&&
                !Equals(await Counter(0),before),"first transition commits exact proof and audit");
            Check(!(await Call("privacy/review/confirm",Confirm(fields,proof,Code(0)))).Allowed,"consumed confirmation cannot replay");
            var attest=Change(Change(fields,"command","attest"),"expectedRevision","1");
            Check(!(await Call("privacy/review/prepare",attest)).Allowed,"first reviewer cannot attest own assessment");
            await Denied(wire,"privacy/review/inspect",Selector(requestId),HttpStatusCode.Unauthorized,"first reviewer no longer has eligible action");
            var attestation=await Json(wire,"privacy/review/inspect",Selector(requestId),1);
            WireCheck(CandidateShape(attestation)&&attestation.GetProperty("command").GetString()=="attest"&&
                attestation.GetProperty("expectedRevision").GetString()=="1","independent reviewer sees exact attestation");
            var secondProof=await Prepare(wire,attest,1);
            Check(!(await Call("privacy/review/confirm",Confirm(Change(attest,"basisRevision","2"),secondProof,Code(1)),1)).Allowed,
                "attestation cannot substitute evidence revision");
            var second=await Json(wire,"privacy/review/confirm",Confirm(attest,secondProof,Code(1)),1,browser:true);
            Check(ReviewReceipt(second,requestId,"2"),"independent second reviewer commits with actual MFA");
            WireCheck(ReviewReceipt(second,requestId,"2"),"second exact browser receipt is not disposition");
            await Denied(wire,"privacy/review/inspect",Selector(requestId),HttpStatusCode.Unauthorized,"attested unchanged request has no eligible action");
            await Denied(wire,"privacy/review/inspect",Selector(requestId),HttpStatusCode.Unauthorized,"attesting reviewer cannot reopen unchanged request",who:1);
            Check(await Events()==2&&await Provenance()==2&&await Consumed()==2&&await SuccessAudit()==2,
                "exactly two proven review events and successful audits");
            Check(Convert.ToInt64(await Scalar("""
                SELECT COUNT(*) FROM c06_privacy_review_event e
                JOIN c06_privacy_review_provenance p ON p.tenant_id=e.tenant_id AND p.request_id=e.request_id
                    AND p.event_revision=e.revision AND p.event_id=e.event_id
                JOIN c06_privacy_review_confirmation c ON c.tenant_id=p.tenant_id AND c.challenge_hmac=p.challenge_hmac
                WHERE e.tenant_id=@t AND e.request_id=@q AND c.intent_hmac=e.intent_hmac
                    AND c.consumed_at_utc=e.recorded_at_utc AND c.accepted_step IS NOT NULL
                """,("t",t),("q",q)))==2,"provenance binds the two exact consumed confirmations");
            Check(!(await Call("privacy/review/prepare",Change(fields,"expectedRevision","2"))).Allowed,"same basis cannot reopen attested event");
            Check(Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_request WHERE tenant_id=@t AND request_id=@q AND disposition_state='pending'",("t",t),("q",q)))==1,
                "review never fulfils or mutates original request");
            Console.WriteLine($"PASS C06-11 PRIVACY REVIEW MFA MYSQL checks={checks}; real C05 TOTP and audit, not fulfilment");
            Console.WriteLine($"PASS C06-11 PRIVACY REVIEW HTTP MYSQL checks={wireChecks}; actual Kestrel metadata and MFA receipts, no fulfilment");
        }
        finally
        {
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED",null);
            foreach(var bytes in seeds.Concat(new[]{tokenKey,enc,login,mailbox}))CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
