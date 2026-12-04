using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Crecisol.Api.Contracts;
using Crecisol.Application.Identity;
using Crecisol.CredentialSecurity;
using Crecisol.Domain.Authorization;
using Crecisol.Infrastructure.Identity;
using MySqlConnector;

namespace Crecisol.C06Delegation.FlowTests;

internal static class PrivacyNoticeFixture
{
    internal static async Task Run()
    {
        static MySqlConnectionStringBuilder Isolated(string variable,string principal)
        {
            var cfg=new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable(variable)
                ??throw new InvalidOperationException("Disposable notice fixture DSN required."));
            if(cfg.Server!="127.0.0.1"||cfg.Database!="crecisol_c05"||cfg.UserID!=principal||cfg.Port is 0 or 3306)
                throw new InvalidOperationException("Only isolated notice fixture allowed.");
            return cfg;
        }
        var fixture=Isolated("C06_DELEGATION_FIXTURE_DSN","c06_delegation_fixture_test");
        var runtime=Isolated("C06_PRIVACY_NOTICE_DSN","c06_privacy_notice_test");
        var rollback=Isolated("C06_PRIVACY_NOTICE_ROLLBACK_DSN","c06_privacy_notice_rollback_test");
        var intake=Isolated("C06_PRIVACY_NOTICE_INTAKE_DSN","c06_delegation_flow_test");
        if(fixture.Port!=runtime.Port||fixture.Port!=rollback.Port||fixture.Port!=intake.Port)
            throw new InvalidOperationException("Notice fixture port mismatch.");
        await using var db=new MySqlConnection(fixture.ConnectionString);await db.OpenAsync();
        static Guid Id(string hex)=>new(Convert.FromHexString(string.Concat(Enumerable.Repeat(hex,16))),true);
        static byte[] Key(Guid id)=>id.ToByteArray(true);
        static string Hex(byte[] bytes)=>Convert.ToHexString(bytes);
        var t=Key(Id("11"));var subject=Key(Id("31"));var qPolicy=Key(Id("94"));var qBasis=Key(Id("b7"));
        static byte[] FixtureId(string variable)
        {
            var value=Environment.GetEnvironmentVariable(variable);
            if(value is not {Length:32}||!value.All(Uri.IsHexDigit))throw new InvalidOperationException("Synthetic catalog identity required.");
            var bytes=Convert.FromHexString(value);
            if(new Guid(bytes,true)==Guid.Empty)throw new InvalidOperationException("Empty synthetic catalog identity.");
            return bytes;
        }
        var catalogSubject=FixtureId("C06_NOTICE_CATALOG_SUBJECT");
        var catalogMember=FixtureId("C06_NOTICE_CATALOG_MEMBER");
        var accounts=new[]{Key(Id("38")),Key(Id("39")),Key(Id("37")),subject,catalogSubject};
        var members=new[]{Key(Id("48")),Key(Id("49")),Key(Id("47")),Key(Id("41")),catalogMember};
        var factorIds=Enumerable.Range(0,4).Select(_=>Key(Guid.NewGuid())).ToArray();
        var seeds=Enumerable.Range(0,4).Select(_=>TotpSha1Verifier.GenerateSeed()).ToArray();
        var tokens=Enumerable.Range(0,6).Select(_=>Hex(RandomNumberGenerator.GetBytes(32))).ToArray();
        var tokenKey=RandomNumberGenerator.GetBytes(32);var encryption=RandomNumberGenerator.GetBytes(32);
        var login=RandomNumberGenerator.GetBytes(32);var mailbox=RandomNumberGenerator.GetBytes(32);
        var ct=CancellationToken.None;int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 NOTICE FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 NOTICE "+label);
        }
        async Task<int> Exec(string sql,params (string,object)[] ps)
        {
            await using var cmd=new MySqlCommand(sql,db);
            foreach(var (name,value) in ps)cmd.Parameters.AddWithValue("@"+name,value);
            return await cmd.ExecuteNonQueryAsync(ct);
        }
        async Task<object?> Scalar(string sql,params (string,object)[] ps)
        {
            await using var cmd=new MySqlCommand(sql,db);
            foreach(var (name,value) in ps)cmd.Parameters.AddWithValue("@"+name,value);
            return await cmd.ExecuteScalarAsync(ct);
        }
        async Task Session(int who,byte[] factor,string token)
        {
            var session=Key(Guid.NewGuid());var hash=HMACSHA256.HashData(tokenKey,Encoding.UTF8.GetBytes("C05/session:"+token));
            try
            {
                Check(await Exec("""
                    INSERT INTO c05_identity_session
                    (tenant_id,session_id,account_id,membership_id,token_hmac,session_family,mfa_factor_id,
                     account_revision,membership_revision,mfa_verified_at_utc,issued_at_utc,expires_at_utc,last_seen_at_utc,auth_method)
                    SELECT @t,@s,a.account_id,m.membership_id,@h,@s,@f,a.security_revision,m.approval_revision,
                      UTC_TIMESTAMP(6)-INTERVAL 2 MINUTE,UTC_TIMESTAMP(6)-INTERVAL 2 MINUTE,
                      UTC_TIMESTAMP(6)+INTERVAL 25 MINUTE,UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,'TOTP'
                    FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id
                    WHERE a.account_id=@a AND m.tenant_id=@t AND m.membership_id=@m
                    """,("t",t),("s",session),("a",accounts[who]),("m",members[who]),("h",hash),("f",factor))==1,
                    "isolated current session "+who);
            }
            finally{CryptographicOperations.ZeroMemory(hash);}
        }
        try
        {
            for(int i=0;i<3;i++)
            {
                var nonce=RandomNumberGenerator.GetBytes(12);var cipher=new byte[seeds[i].Length];var tag=new byte[16];
                try
                {
                    using(var aes=new AesGcm(encryption,16))
                        aes.Encrypt(nonce,seeds[i],cipher,tag,Encoding.UTF8.GetBytes(
                            "C05/operational/v1/factor:"+Hex(accounts[i])+Hex(factorIds[i])));
                    Check(await Exec("""
                        INSERT INTO c05_identity_mfa_factor
                        (account_id,factor_id,factor_kind,protected_secret,secret_nonce,secret_tag,key_version,factor_state,enrolled_at_utc)
                        VALUES(@a,@f,1,@cipher,@nonce,@tag,1,1,UTC_TIMESTAMP(6)-INTERVAL 2 MINUTE)
                        """,("a",accounts[i]),("f",factorIds[i]),("cipher",cipher),("nonce",nonce),("tag",tag))==1,
                        "independent encrypted factor "+i);
                }
                finally{CryptographicOperations.ZeroMemory(cipher);}
                await Session(i,factorIds[i],tokens[i]);
            }
            await Session(2,factorIds[2],tokens[4]);
            // Earlier real intake has already enrolled the synthetic subject.
            // This read-only session needs no seed decryption or new factor.
            var ownFactor=(byte[])(await Scalar("""
                SELECT factor_id FROM c05_identity_mfa_factor WHERE account_id=@a
                AND factor_kind=1 AND factor_state=1 AND revoked_at_utc IS NULL
                """,("a",subject))??throw new InvalidOperationException("Existing subject factor required."));
            await Session(3,ownFactor,tokens[3]);

            var q=(byte[])(await Scalar("""
                SELECT request_id FROM c06_privacy_request WHERE tenant_id=@t AND account_id=@a
                    AND right_code='access' AND category_code='identity'
                """,("t",t),("a",subject))??throw new InvalidOperationException("Actual prior intake required."));
            var requestId=new Guid(q,true);
            var crypto=new OperationalIdentityCrypto(new Argon2idPasswordHasher(PasswordHashingPolicy.Default,
                new KnownCompromisedPasswordScreen()));
            using var flow=new MySqlOperationalIdentityFlow(runtime.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox);
            using var rollbackFlow=new MySqlOperationalIdentityFlow(rollback.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox);
            Task<OperationalIdentityResult> Call(string op,Dictionary<string,string> f,int who=2,string host="delegation-a.example.test",
                MySqlOperationalIdentityFlow? target=null)=>
                (target??flow).ExecuteAsync(new(host,"::ffff:127.0.0.5",op,f,tokens[who]),ct);
            static Dictionary<string,string> Change(Dictionary<string,string> f,string key,string value)=>
                new(f,StringComparer.Ordinal){[key]=value};
            static Dictionary<string,string> Confirm(Dictionary<string,string> f,C06PrivacyPreparation proof,string code)=>
                new(f,StringComparer.Ordinal){["challenge"]=proof.Challenge,["code"]=code};
            string Code(int who)=>TotpSha1Verifier.ComputeCode(seeds[who],TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow));
            async Task<C06PrivacyPreparation> Prepare(string op,Dictionary<string,string> f,int who)
            {
                var result=await Call(op,f,who);
                Check(result.Allowed&&result.Value is C06PrivacyPreparation,"actual preparation "+op);
                return (C06PrivacyPreparation)result.Value!;
            }
            async Task Deny(string op,Dictionary<string,string> f,string label,int who=2,string host="delegation-a.example.test")
            {
                var result=await Call(op,f,who,host);
                Check(!result.Allowed&&result.Value is null,label);
            }
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED","true");
            var assessment=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["requestId"]=requestId.ToString("D"),["command"]="assess",["expectedRevision"]="0",
                ["policyRevision"]="1",["basisRevision"]="2",["authorityRevision"]="1",["outcome"]="needs-evidence"
            };
            var first=await Prepare("privacy/review/prepare",assessment,0);
            var result1=await Call("privacy/review/confirm",Confirm(assessment,first,Code(0)),0);
            Check(result1.Allowed&&result1.Value is C06PrivacyReviewReceipt {Revision:1,Outcome:C06PrivacyReviewOutcome.NeedsEvidence},
                "actual first review MFA on missing-evidence request");
            var attest=Change(Change(assessment,"command","attest"),"expectedRevision","1");
            var second=await Prepare("privacy/review/prepare",attest,1);
            var result2=await Call("privacy/review/confirm",Confirm(attest,second,Code(1)),1);
            Check(result2.Allowed&&result2.Value is C06PrivacyReviewReceipt {Revision:2,Outcome:C06PrivacyReviewOutcome.NeedsEvidence},
                "actual independent attestation MFA");
            var attestation=(C06PrivacyReviewReceipt)result2.Value!;
            Check(Convert.ToInt64(await Scalar("""
                SELECT COUNT(*) FROM c06_privacy_review_provenance WHERE tenant_id=@t AND request_id=@q
                """,("t",t),("q",q)))==2,"two independently consumed review proofs for notice");
            // Only the separately privileged fixture may provision synthetic
            // sources; it has no privilege to manufacture proof/publication.
            var recipient=Key(Guid.NewGuid());var plan=Key(Guid.NewGuid());var authority=Key(Guid.NewGuid());
            Check(await Exec("""
                INSERT INTO c06_privacy_resolution_recipient
                (tenant_id,request_id,recipient_id,revision,subject_account_id,verification_ref,valid_from_utc,valid_until_utc)
                VALUES(@t,@q,@id,1,@subject,@ref,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 20 MINUTE)
                """,("t",t),("q",q),("id",recipient),("subject",subject),("ref",Key(Guid.NewGuid())))==1,
                "synthetic recipient reference provisioned");
            Check(await Exec("""
                INSERT INTO c06_privacy_resolution_plan
                (tenant_id,request_id,plan_id,revision,attestation_id,attestation_revision,policy_id,policy_revision,
                 basis_id,basis_revision,response_template_id,response_template_revision,effect_code,approval_ref,
                 protected_records_excluded,valid_from_utc,valid_until_utc)
                VALUES(@t,@q,@id,1,@att,2,@policy,1,@basis,2,@template,1,1,@ref,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE)
                """,("t",t),("q",q),("id",plan),("att",Key(attestation.EventId)),("policy",qPolicy),("basis",qBasis),
                ("template",Key(Guid.NewGuid())),("ref",Key(Guid.NewGuid())))==1,"notice-only plan provisioned after actual review");
            Check(await Exec("""
                INSERT INTO c06_privacy_resolution_authority
                (tenant_id,request_id,authority_id,revision,resolver_account_id,resolver_membership_id,account_revision,
                 membership_revision,approval_ref,effect_code,valid_from_utc,valid_until_utc)
                SELECT @t,@q,@id,1,a.account_id,m.membership_id,a.security_revision,m.approval_revision,
                    @ref,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 5 MINUTE
                FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id
                WHERE a.account_id=@a AND m.tenant_id=@t AND m.membership_id=@m
                """,("t",t),("q",q),("id",authority),("ref",Key(Guid.NewGuid())),("a",accounts[2]),("m",members[2]))==1,
                "independent notice authority provisioned");
            const string prepare="privacy/notice/prepare",confirm="privacy/notice/confirm",read="privacy/notice/read",inspect="privacy/notice/inspect",catalog="privacy/notice/catalog";
            var fields=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["requestId"]=requestId.ToString("D"),["expectedRevision"]="0",["planRevision"]="1",
                ["recipientRevision"]="1",["authorityRevision"]="1",["attestationRevision"]="2"
            };
            async Task<long> Notices()=>Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_event"));
            async Task<long> Consumed()=>Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE consumed_at_utc IS NOT NULL"));
            async Task<object?> Counter()=>await Scalar("SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f",
                ("a",accounts[2]),("f",factorIds[2]));
            async Task<long> SuccessAudit()=>Convert.ToInt64(await Scalar("""
                SELECT COUNT(*) FROM c05_identity_audit WHERE tenant_id=@t AND actor_account_id=@a
                    AND action_code='privacy/notice/confirm' AND outcome_code=1
                """,("t",t),("a",accounts[2])));
            var discovery=new Dictionary<string,string>(StringComparer.Ordinal){["requestId"]=requestId.ToString("D")};
            var firstPage=new Dictionary<string,string>(StringComparer.Ordinal){["cursor"]="start"};
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED",null);
            await Deny(prepare,fields,"notice disabled by default");
            await Deny(read,discovery,"notice discovery disabled by default",3);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED","true");
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED","true");
            await using(var internalDisabled=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
            {
                using var response=await internalDisabled.Send(read,discovery,tokens[3]);
                Check(response.StatusCode==HttpStatusCode.NotFound,"HTTP notice flag alone cannot register discovery");
                using var write=await internalDisabled.Send(prepare,fields,tokens[2]);
                Check(write.StatusCode==HttpStatusCode.NotFound,"HTTP publication flag alone cannot register writer");
                using var hiddenInspect=await internalDisabled.Send(inspect,discovery,tokens[2]);
                Check(hiddenInspect.StatusCode==HttpStatusCode.NotFound,"notice inspection needs both flags");
                using var hiddenCatalog=await internalDisabled.Send(catalog,firstPage,tokens[2]);
                Check(hiddenCatalog.StatusCode==HttpStatusCode.NotFound,"notice catalog needs both flags");
            }
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED","true");
            await using(var wire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
            {
                foreach(var op in new[]{prepare,confirm,read})
                {
                    using var response=await wire.Send(op,fields,tokens[2]);
                    Check(response.StatusCode==HttpStatusCode.NotFound,"no notice HTTP mapping even with internal flag "+op);
                }
            }
            await Deny(prepare,fields,"foreign host denied",2,"delegation-b.example.test");
            await Deny(prepare,fields,"assessor cannot resolve",0);
            await Deny(prepare,fields,"attester cannot resolve",1);
            await Deny(prepare,fields,"subject cannot self-resolve",3);
            await Deny(prepare,Change(fields,"effect","erase"),"browser cannot select category effect");
            await Deny(prepare,Change(fields,"planRevision","2"),"stale or invented plan revision denied");
            await Deny(prepare,Change(fields,"attestationRevision","1"),"non-attestation denied");
            await Deny(prepare,Change(fields,"recipientRevision","01"),"noncanonical revision denied");
            await Deny(read,discovery,"no discovery before publication",3);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED","true");
            await using var writeWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
            async Task WriteDeny(string op,Dictionary<string,string> input,HttpStatusCode status,string label,
                int who=2,string host="delegation-a.example.test",string? raw=null,string? header=null,
                bool browser=true,bool csrf=true,bool anonymous=false)
            {
                using var response=await writeWire.Send(op,input,anonymous?null:tokens[who],host,raw,header,browser:browser,csrf:csrf);
                Check(response.StatusCode==status&&string.IsNullOrWhiteSpace(await response.Content.ReadAsStringAsync(ct))&&
                    response.Headers.CacheControl is {NoStore:true,Private:true},label);
            }
            async Task InspectCurrent(long recipientRevision,bool browser=true)
            {
                using var response=await writeWire.Send(inspect,discovery,tokens[2],browser:browser);
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                    "notice resolver exact authorized inspection");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var row=json.RootElement;
                Check(row.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(
                    new[]{"requestId","right","category","submittedAtUtc","expectedRevision","planRevision","recipientRevision",
                        "authorityRevision","attestationRevision","outcome","disposition"})&&
                    row.GetProperty("requestId").GetGuid()==requestId&&row.GetProperty("right").GetString()=="access"&&
                    row.GetProperty("category").GetString()=="identity"&&row.GetProperty("expectedRevision").GetString()=="0"&&
                    row.GetProperty("planRevision").GetString()=="1"&&
                    row.GetProperty("recipientRevision").GetString()==recipientRevision.ToString(CultureInfo.InvariantCulture)&&
                    row.GetProperty("authorityRevision").GetString()=="1"&&row.GetProperty("attestationRevision").GetString()=="2"&&
                    row.GetProperty("outcome").GetString()=="needs-evidence"&&row.GetProperty("disposition").GetString()=="pending",
                    "notice inspection exact minimal current metadata");
            }
            async Task CatalogCurrent(int who,int expectedCount,long recipientRevision=1,bool browser=true)
            {
                using var response=await writeWire.Send(catalog,firstPage,tokens[who],browser:browser);
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                    "notice catalog private HTTP page");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var page=json.RootElement;var items=page.GetProperty("items");
                Check(page.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{"items","nextCursor"})&&
                    items.GetArrayLength()==expectedCount&&page.GetProperty("nextCursor").ValueKind==JsonValueKind.Null,
                    "notice catalog exact count with no unauthorized continuation");
                if(expectedCount==1)
                {
                    var row=items[0];
                    Check(row.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(
                        new[]{"requestId","right","category","submittedAtUtc","expectedRevision","planRevision","recipientRevision",
                            "authorityRevision","attestationRevision","outcome","disposition"})&&
                        row.GetProperty("requestId").GetGuid()==requestId&&row.GetProperty("right").GetString()=="access"&&
                        row.GetProperty("category").GetString()=="identity"&&row.GetProperty("expectedRevision").GetString()=="0"&&
                        row.GetProperty("planRevision").GetString()=="1"&&
                        row.GetProperty("recipientRevision").GetString()==recipientRevision.ToString(CultureInfo.InvariantCulture)&&
                        row.GetProperty("authorityRevision").GetString()=="1"&&row.GetProperty("attestationRevision").GetString()=="2"&&
                        row.GetProperty("outcome").GetString()=="needs-evidence"&&row.GetProperty("disposition").GetString()=="pending",
                        "notice catalog returns only exact current authorized metadata");
                }
            }
            async Task<C06PrivacyPreparation> WritePrepare(Dictionary<string,string> input)
            {
                using var response=await writeWire.Send(prepare,input,tokens[2],browser:true);
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true}&&
                    response.Headers.Contains("X-Crecisol-Session-Expires-At"),"actual private notice HTTP preparation");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var row=json.RootElement;
                Check(row.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal)
                    .SetEquals(new[]{"challenge","expiresAtUtc"}),"notice HTTP prepare exact minimal projection");
                var challenge=row.GetProperty("challenge").GetString()!;
                var expires=row.GetProperty("expiresAtUtc").GetDateTimeOffset();
                Check(challenge.Length==64&&challenge.All(Uri.IsHexDigit)&&expires>DateTimeOffset.UtcNow&&
                    expires<=DateTimeOffset.UtcNow.AddMinutes(5),"notice HTTP bounded opaque proof");
                return new(challenge,expires);
            }
            using(var hidden=await writeWire.Send(read,discovery,tokens[3]))
                Check(hidden.StatusCode==HttpStatusCode.NotFound,"publication flag cannot register subject discovery");
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED",null);
            await WriteDeny(prepare,fields,HttpStatusCode.NotFound,"notice publication disabled after registration");
            await WriteDeny(inspect,discovery,HttpStatusCode.NotFound,"notice inspection disabled after registration");
            await WriteDeny(catalog,firstPage,HttpStatusCode.NotFound,"notice catalog disabled after registration");
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED","true");
            await WriteDeny(prepare,fields,HttpStatusCode.Unauthorized,"notice HTTP requires authenticated resolver",anonymous:true);
            await WriteDeny(prepare,fields,HttpStatusCode.Unauthorized,"notice HTTP denies assessor",who:0);
            await WriteDeny(prepare,fields,HttpStatusCode.Unauthorized,"notice HTTP denies attester",who:1);
            await WriteDeny(prepare,fields,HttpStatusCode.Unauthorized,"notice HTTP denies self-resolution",who:3);
            await WriteDeny(prepare,fields,HttpStatusCode.Unauthorized,"notice HTTP denies foreign host",host:"delegation-b.example.test");
            await WriteDeny(prepare,fields,HttpStatusCode.BadRequest,"notice publication browser requires CSRF",csrf:false);
            await WriteDeny(prepare,fields,HttpStatusCode.BadRequest,"notice publication denies tenant header",header:"X-Tenant-Id");
            await WriteDeny(prepare,Change(fields,"subjectId",Id("31").ToString("D")),HttpStatusCode.BadRequest,"notice publication denies subject selector");
            await WriteDeny(prepare,Change(fields,"effect","erase"),HttpStatusCode.BadRequest,"notice publication denies category effect selector");
            await WriteDeny(prepare,fields,HttpStatusCode.BadRequest,"notice publication denies duplicate requestId",
                raw:JsonSerializer.Serialize(fields).TrimEnd('}')+",\"requestId\":\""+requestId.ToString("D")+"\"}");
            // Syntactically valid Int64 revisions reach authorization/CAS;
            // malformed revisions never reach the transactional writer.
            var validationCounter=await Counter();
            var inspectionProofs=Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation"));
            await WriteDeny(inspect,discovery,HttpStatusCode.Unauthorized,"notice inspection denies anonymous",anonymous:true);
            await WriteDeny(inspect,discovery,HttpStatusCode.Unauthorized,"notice inspection denies assessor",who:0);
            await WriteDeny(inspect,discovery,HttpStatusCode.Unauthorized,"notice inspection denies attester",who:1);
            await WriteDeny(inspect,discovery,HttpStatusCode.Unauthorized,"notice inspection denies subject",who:3);
            await WriteDeny(inspect,discovery,HttpStatusCode.Unauthorized,"notice inspection denies foreign host",host:"delegation-b.example.test");
            await WriteDeny(inspect,Change(discovery,"requestId",Guid.NewGuid().ToString("D")),HttpStatusCode.Unauthorized,"notice inspection denies unknown request");
            await WriteDeny(inspect,Change(discovery,"planRevision","1"),HttpStatusCode.BadRequest,"notice inspection denies revision override");
            await WriteDeny(inspect,discovery,HttpStatusCode.BadRequest,"notice inspection requires CSRF",csrf:false);
            await InspectCurrent(1,false);
            await InspectCurrent(1);
            await WriteDeny(catalog,firstPage,HttpStatusCode.Unauthorized,"notice catalog denies anonymous",anonymous:true);
            await WriteDeny(catalog,firstPage,HttpStatusCode.Unauthorized,"notice catalog denies foreign host",host:"delegation-b.example.test");
            await WriteDeny(catalog,firstPage,HttpStatusCode.BadRequest,"notice catalog requires CSRF",csrf:false);
            await WriteDeny(catalog,Change(firstPage,"requestId",requestId.ToString("D")),HttpStatusCode.BadRequest,
                "notice catalog denies arbitrary request filter");
            await WriteDeny(catalog,Change(firstPage,"cursor","not-a-cursor"),HttpStatusCode.BadRequest,"notice catalog rejects malformed cursor");
            await WriteDeny(catalog,Change(firstPage,"cursor",Convert.ToBase64String(RandomNumberGenerator.GetBytes(52))),
                HttpStatusCode.Unauthorized,"notice catalog rejects unauthenticated opaque cursor");
            await CatalogCurrent(2,1,browser:false);
            await CatalogCurrent(2,1);
            await CatalogCurrent(0,0);
            await CatalogCurrent(1,0);
            await CatalogCurrent(3,0);
            Check(await Notices()==0&&await Consumed()==0&&await SuccessAudit()==0&&Equals(validationCounter,await Counter())&&
                inspectionProofs==Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation")),
                "notice inspection creates no proof consumes no MFA and publishes nothing");
            var validationProofs=Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation"));
            await WriteDeny(prepare,Change(fields,"expectedRevision","10000000000"),HttpStatusCode.Unauthorized,
                "publication HTTP accepts canonical eleven-digit stale revision");
            await WriteDeny(prepare,Change(fields,"expectedRevision","9223372036854775806"),HttpStatusCode.Unauthorized,
                "publication HTTP accepts maximum incrementable stale revision");
            foreach(var invalid in new[]{"00","-1","+1","9223372036854775807","9223372036854775808"})
                await WriteDeny(prepare,Change(fields,"expectedRevision",invalid),HttpStatusCode.BadRequest,
                    "publication HTTP rejects noncanonical or overflowing revision");
            await WriteDeny(prepare,Change(fields,"requestId",Guid.Empty.ToString("D")),HttpStatusCode.BadRequest,
                "publication HTTP rejects empty request reference");
            await WriteDeny(prepare,Change(fields,"planRevision","0"),HttpStatusCode.BadRequest,
                "publication HTTP rejects zero source revision");
            await WriteDeny(prepare,Change(fields,"attestationRevision","1"),HttpStatusCode.BadRequest,
                "publication HTTP rejects non-attestation revision");
            Check(await Notices()==0&&await Consumed()==0&&await SuccessAudit()==0&&Equals(validationCounter,await Counter())&&
                validationProofs==Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation")),
                "publication invalid and stale intents preserve proof ledger factor and notice");
            var shapeNow=DateTimeOffset.UtcNow;
            var shapeProof=new C06PrivacyPreparation(new string('A',64),shapeNow.AddMinutes(1));
            var envelope=new OperationalIdentityResult(true,shapeProof){SessionIdleMinutes=30,SessionExpiresAtUtc=shapeNow.AddMinutes(2)};
            Check(C06PrivacyNoticeWriteHttpContract.TryApply(prepare,fields,envelope,out var projectedProof)&&projectedProof.Allowed,
                "publication projection accepts bounded typed preparation");
            foreach(var value in new object[]{new {challenge=new string('A',64),expiresAtUtc=shapeNow.AddMinutes(1),secret="not-public"},
                new C06PrivacyPreparation("bad",shapeNow.AddMinutes(1)),new C06PrivacyPreparation(new string('A',64),shapeNow.AddMinutes(-1)),
                new C06PrivacyPreparation(new string('A',64),shapeNow.AddMinutes(3))})
                Check(!C06PrivacyNoticeWriteHttpContract.TryApply(prepare,fields,envelope with {Value=value},out _),
                    "publication projection rejects malformed untyped or out-of-session proof");
            var shapedInspection=new C06PrivacyNoticeInspection(requestId,"access","identity",shapeNow,0,1,1,1,2,C06PrivacyReviewOutcome.NeedsEvidence);
            Check(C06PrivacyNoticeWriteHttpContract.TryApply(inspect,discovery,envelope with {Value=shapedInspection},out var projectedInspection)&&
                projectedInspection.Allowed,"notice inspection projection accepts exact typed scope");
            foreach(var bad in new object[]{shapedInspection with {RequestId=Guid.NewGuid()},shapedInspection with {ExpectedRevision=long.MaxValue},
                shapedInspection with {RecipientRevision=0},shapedInspection with {Outcome=C06PrivacyReviewOutcome.FurtherReview},
                new {requestId,subject="not-public"}})
                Check(!C06PrivacyNoticeWriteHttpContract.TryApply(inspect,discovery,envelope with {Value=bad},out _),
                    "notice inspection projection rejects wrong scope revision outcome or type");
            var shapedPage=new C06PrivacyNoticePage(new[]{shapedInspection},null);
            Check(C06PrivacyNoticeWriteHttpContract.TryApply(catalog,firstPage,envelope with {Value=shapedPage},out var projectedPage)&&
                projectedPage.Allowed,"notice catalog projection accepts one exact authorized item");
            var opaque=Convert.ToBase64String(RandomNumberGenerator.GetBytes(52));
            var syntheticRows=Enumerable.Range(0,3).Select(_=>shapedInspection with {RequestId=Guid.NewGuid()}).ToArray();
            Check(C06PrivacyNoticeWriteHttpContract.TryApply(catalog,firstPage,envelope with
                {Value=new C06PrivacyNoticePage(syntheticRows,opaque)},out _),"notice catalog projection accepts full page shape");
            foreach(var badPage in new object[]{new C06PrivacyNoticePage(new[]{shapedInspection},opaque),
                new C06PrivacyNoticePage(new[]{shapedInspection,shapedInspection},null),
                new C06PrivacyNoticePage(syntheticRows.Append(shapedInspection).ToArray(),null),
                new C06PrivacyNoticePage(syntheticRows,"bad"),
                new C06PrivacyNoticePage(new[]{shapedInspection with {RecipientRevision=0}},null),
                new {items=syntheticRows,nextCursor=opaque,privateDetail="not-public"}})
                Check(!C06PrivacyNoticeWriteHttpContract.TryApply(catalog,firstPage,envelope with {Value=badPage},out _),
                    "notice catalog projection rejects excess duplicate invalid or untyped page");
            Check(!C06PrivacyNoticeWriteHttpContract.TryApply(catalog,Change(firstPage,"cursor",opaque),envelope with
                {Value=new C06PrivacyNoticePage(syntheticRows,opaque)},out _),"notice catalog projection rejects repeated continuation");
            var shapedIntent=Confirm(fields,shapeProof,"123456");
            var shapedNotice=new C06PrivacyNoticeReceipt(requestId,Guid.NewGuid(),1,C06PrivacyResolutionStatus.EvidenceRequested,shapeNow);
            Check(C06PrivacyNoticeWriteHttpContract.TryApply(confirm,shapedIntent,envelope with {Value=shapedNotice},out var projectedNotice)&&projectedNotice.Allowed,
                "publication projection accepts exact typed new revision");
            foreach(var value in new object[]{shapedNotice with {RequestId=Guid.NewGuid()},shapedNotice with {Revision=2},
                shapedNotice with {PublicationId=Guid.Empty},shapedNotice with {Status=C06PrivacyResolutionStatus.CategoryActionRecorded},
                new {accepted=true,privateDetail="not-public"}})
                Check(!C06PrivacyNoticeWriteHttpContract.TryApply(confirm,shapedIntent,envelope with {Value=value},out _),
                    "publication projection rejects wrong request revision effect or receipt type");
            Check(C06PrivacyNoticeWriteHttpContract.TryApply(confirm,shapedIntent,new(false,new {privateDetail="not-public"}),out var neutral)&&
                !neutral.Allowed&&neutral.Value is null,"publication projection strips denied payload");
            var proof=await WritePrepare(fields);var before=await Counter();
            await WriteDeny(confirm,Confirm(fields,proof,new string('A',32)),HttpStatusCode.BadRequest,"notice publication requires six ASCII digits");
            await WriteDeny(confirm,Confirm(fields,proof,Code(2)),HttpStatusCode.Unauthorized,"notice HTTP proof bound to exact session",who:4);
            await WriteDeny(confirm,Confirm(Change(fields,"recipientRevision","2"),proof,Code(2)),HttpStatusCode.Unauthorized,"notice HTTP proof bound to exact recipient revision");
            Check(await Notices()==0&&await Consumed()==0,"preparation alone does not publish or consume");
            await Deny(confirm,Confirm(fields,proof,Code(2)),"same actor another session cannot consume",4);
            await Deny(confirm,Confirm(Change(fields,"recipientRevision","2"),proof,Code(2)),"proof cannot replace recipient");
            var wrong=Enumerable.Range(0,1000000).Select(n=>n.ToString("D6",CultureInfo.InvariantCulture))
                .First(code=>Enumerable.Range(-2,5).All(delta=>code!=TotpSha1Verifier.ComputeCode(seeds[2],TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow)+delta)));
            await Deny(confirm,Confirm(fields,proof,wrong),"incorrect real TOTP rejected");
            Check(Equals(before,await Counter())&&await Consumed()==0,"denials preserve factor and pending proof");
            // Replace a genuinely current source after preparation, before
            // the MFA is consumed. Neither the stale selector nor rebinding
            // the previous challenge to the new revision may authorize it.
            Check(await Exec("""
                INSERT INTO c06_privacy_resolution_recipient
                (tenant_id,request_id,recipient_id,revision,subject_account_id,verification_ref,valid_from_utc,valid_until_utc)
                VALUES(@t,@q,@id,2,@subject,@ref,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 20 MINUTE)
                """,("t",t),("q",q),("id",recipient),("subject",subject),("ref",Key(Guid.NewGuid())))==1,
                "recipient source actually superseded after MFA preparation");
            await Deny(confirm,Confirm(fields,proof,Code(2)),"superseded recipient invalidates pending notice proof");
            var newFields=Change(fields,"recipientRevision","2");
            await InspectCurrent(2);
            await CatalogCurrent(2,1,2);
            await Deny(confirm,Confirm(newFields,proof,Code(2)),"old notice proof cannot bind to new recipient revision");
            Check(await Notices()==0&&await Consumed()==0&&Equals(before,await Counter())&&await SuccessAudit()==0,
                "source replacement denials preserve factor proof notice and audit");
            fields=newFields;
            proof=await WritePrepare(fields);
            try
            {
                var failed=await Call(confirm,Confirm(fields,proof,Code(2)),target:rollbackFlow);
                Check(!failed.Allowed,"late publication privilege failure denied");
            }
            catch(MySqlException ex) when(ex.Number==1142){Check(true,"late publication privilege failure denied");}
            Check(await Notices()==0&&await Consumed()==0&&Equals(before,await Counter())&&await SuccessAudit()==0,
                "late publication failure rolls back MFA, proof, publication and audit");
            C06PrivacyNoticeReceipt receipt;
            using(var response=await writeWire.Send(confirm,Confirm(fields,proof,Code(2)),tokens[2],browser:true))
            {
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true}&&
                    response.Headers.Contains("X-Crecisol-Session-Expires-At"),"actual notice HTTP MFA commits protected structured publication");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var row=json.RootElement;
                Check(row.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(
                    new[]{"requestId","publicationId","revision","status","recordedAtUtc","disposition"})&&
                    row.GetProperty("requestId").GetGuid()==requestId&&row.GetProperty("revision").GetString()=="1"&&
                    row.GetProperty("status").GetString()=="evidence-requested"&&row.GetProperty("disposition").GetString()=="pending",
                    "notice HTTP confirm exact committed receipt without category fulfilment");
                receipt=new(row.GetProperty("requestId").GetGuid(),row.GetProperty("publicationId").GetGuid(),1,
                    C06PrivacyResolutionStatus.EvidenceRequested,row.GetProperty("recordedAtUtc").GetDateTimeOffset());
            }
            Check(receipt.Revision==1&&receipt.Status==C06PrivacyResolutionStatus.EvidenceRequested,
                "actual notice MFA commits protected structured publication");
            await WriteDeny(confirm,Confirm(fields,proof,Code(2)),HttpStatusCode.Unauthorized,"notice HTTP committed proof cannot replay");
            await WriteDeny(inspect,discovery,HttpStatusCode.Unauthorized,"notice inspection denies already published attestation");
            await CatalogCurrent(2,0);
            Check(receipt.RequestId==requestId&&receipt.PublicationId!=Guid.Empty&&
                await Notices()==1&&await Consumed()==1&&await SuccessAudit()==1&&!Equals(before,await Counter()),
                "exact one notice, proof, factor counter and audit committed");
            await Deny(confirm,Confirm(fields,proof,Code(2)),"notice proof replay denied");
            await Deny(prepare,Change(fields,"expectedRevision","1"),"same attestation cannot publish again");
            var selector=new Dictionary<string,string>(StringComparer.Ordinal)
            {["requestId"]=requestId.ToString("D"),["publicationId"]=receipt.PublicationId.ToString("D")};
            var own=await Call(read,selector,3);
            Check(own.Allowed&&own.Value is C06PrivacyNoticeReceipt ownReceipt&&ownReceipt==receipt,
                "only verified subject obtains exact publication receipt");
            var discovered=await Call(read,discovery,3);
            Check(discovered.Allowed&&discovered.Value is C06PrivacyNoticeReceipt found&&found==receipt,
                "subject discovers own latest receipt without publication identifier");
            await Deny(read,discovery,"resolver cannot discover subject notice",2);
            await Deny(read,discovery,"same-tenant reviewer cannot discover subject notice",0);
            await Deny(read,discovery,"cross-tenant discovery denied",3,"delegation-b.example.test");
            await Deny(read,Change(discovery,"requestId",Guid.NewGuid().ToString("D")),"invented request discovery denied",3);
            await Deny(read,Change(discovery,"subjectId",Id("31").ToString("D")),"untrusted subject discovery selector denied",3);
            await Deny(read,Change(discovery,"publicationId","invalid"),"invalid explicit publication cannot fall back to discovery",3);
            await Deny(read,Change(discovery,"publicationId",Guid.Empty.ToString("D")),"empty explicit publication cannot fall back to discovery",3);
            await Deny(read,selector,"resolver cannot read subject inbox");
            await Deny(read,selector,"same-tenant reviewer cannot read subject inbox",0);
            await Deny(read,selector,"subject cross-tenant host denied",3,"delegation-b.example.test");
            await Deny(read,Change(selector,"publicationId",Guid.NewGuid().ToString("D")),"invented publication denied",3);
            await Deny(read,Change(selector,"subjectId",Id("31").ToString("D")),"untrusted subject selector denied",3);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED","true");
            await using var noticeWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
            async Task WireDeny(string operation,Dictionary<string,string> input,HttpStatusCode status,string label,
                int who=3,string host="delegation-a.example.test",string? raw=null,string? header=null,
                bool browser=false,bool csrf=true,bool anonymous=false)
            {
                using var response=await noticeWire.Send(operation,input,anonymous?null:tokens[who],host,raw,header,
                    browser:browser,csrf:csrf);
                Check(response.StatusCode==status&&string.IsNullOrWhiteSpace(await response.Content.ReadAsStringAsync(ct))&&
                    (status==HttpStatusCode.NotFound||(response.Headers.CacheControl?.NoStore==true&&response.Headers.CacheControl?.Private==true)),
                    label);
            }
            await WireDeny(inspect,discovery,HttpStatusCode.NotFound,"subject notice flag cannot register resolver inspection");
            await WireDeny(catalog,firstPage,HttpStatusCode.NotFound,"subject notice flag cannot register resolver catalog");
            await WireDeny(prepare,fields,HttpStatusCode.NotFound,"notice preparation remains unregistered");
            await WireDeny(confirm,fields,HttpStatusCode.NotFound,"notice confirmation remains unregistered");
            await WireDeny(read,discovery,HttpStatusCode.Unauthorized,"notice HTTP requires authenticated subject",anonymous:true);
            await WireDeny(read,discovery,HttpStatusCode.Unauthorized,"notice HTTP denies resolver",who:2);
            await WireDeny(read,discovery,HttpStatusCode.Unauthorized,"notice HTTP denies same-tenant reviewer",who:0);
            await WireDeny(read,discovery,HttpStatusCode.Unauthorized,"notice HTTP denies foreign tenant",host:"delegation-b.example.test");
            await WireDeny(read,Change(discovery,"requestId",Guid.NewGuid().ToString("D")),HttpStatusCode.Unauthorized,"notice HTTP denies unknown request");
            await WireDeny(read,selector,HttpStatusCode.BadRequest,"notice HTTP accepts only requestId");
            await WireDeny(read,Change(discovery,"subjectId",Id("31").ToString("D")),HttpStatusCode.BadRequest,"notice HTTP denies subject selector");
            await WireDeny(read,discovery,HttpStatusCode.BadRequest,"notice HTTP denies tenant header",header:"X-Tenant-ID");
            await WireDeny(read,discovery,HttpStatusCode.BadRequest,"notice HTTP denies duplicate requestId",
                raw:JsonSerializer.Serialize(discovery).TrimEnd('}')+",\"requestId\":\""+requestId.ToString("D")+"\"}");
            await WireDeny(read,discovery,HttpStatusCode.BadRequest,"notice HTTP browser requires CSRF",browser:true,csrf:false);
            foreach(bool browser in new[]{false,true})
            {
                using var response=await noticeWire.Send(read,discovery,tokens[3],browser:browser);
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl?.NoStore==true&&
                    response.Headers.CacheControl?.Private==true,"notice HTTP successful private response "+browser);
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var row=json.RootElement;
                var names=row.EnumerateObject().Select(p=>p.Name).ToArray();
                Check(names.Length==6&&names.ToHashSet(StringComparer.Ordinal).SetEquals(
                    new[]{"requestId","publicationId","revision","status","recordedAtUtc","disposition"})&&
                    row.GetProperty("requestId").GetGuid()==receipt.RequestId&&
                    row.GetProperty("publicationId").GetGuid()==receipt.PublicationId&&
                    row.GetProperty("revision").GetString()==receipt.Revision.ToString(CultureInfo.InvariantCulture)&&
                    row.GetProperty("status").GetString()=="evidence-requested"&&
                    row.GetProperty("recordedAtUtc").GetDateTimeOffset()==receipt.RecordedAtUtc&&
                    row.GetProperty("disposition").GetString()=="pending","notice HTTP exact minimal projection "+browser);
            }
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED",null);
            await WireDeny(read,discovery,HttpStatusCode.NotFound,"notice HTTP disabled after registration");
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED","true");
            Check(await Exec("""
                UPDATE c06_privacy_resolution_recipient SET withdrawn_at_utc=UTC_TIMESTAMP(6)
                WHERE tenant_id=@t AND request_id=@q AND recipient_id=@id AND revision=2
                """,("t",t),("q",q),("id",recipient))==1,"current recipient withdrawn");
            Check(Convert.ToInt64(await Scalar("""
                SELECT COUNT(*) FROM c06_privacy_resolution_recipient WHERE tenant_id=@t AND request_id=@q
                  AND recipient_id=@id AND revision=1 AND withdrawn_at_utc IS NULL AND valid_until_utc>UTC_TIMESTAMP(6)
                """,("t",t),("q",q),("id",recipient)))==1,"older recipient remains active but cannot revive");
            await Deny(read,selector,"withdrawn recipient fails closed",3);
            await Deny(read,discovery,"withdrawn recipient discovery fails closed",3);
            await WireDeny(read,discovery,HttpStatusCode.Unauthorized,"notice HTTP withdrawal fails closed");
            Check(await Notices()==1&&await Consumed()==1&&await SuccessAudit()==1,
                "denials preserve immutable publication and exact proof");
            // Four genuinely received extra requests, not SQL-invented intake,
            // assessment, attestation, confirmations or provenance.
            using var intakeFlow=new MySqlOperationalIdentityFlow(intake.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox);
            var extraNonce=RandomNumberGenerator.GetBytes(12);var extraCipher=new byte[seeds[3].Length];var extraTag=new byte[16];
            try
            {
                using(var aes=new AesGcm(encryption,16))
                    aes.Encrypt(extraNonce,seeds[3],extraCipher,extraTag,Encoding.UTF8.GetBytes(
                        "C05/operational/v1/factor:"+Hex(catalogSubject)+Hex(factorIds[3])));
                Check(await Exec("""
                    INSERT INTO c05_identity_mfa_factor
                    (account_id,factor_id,factor_kind,protected_secret,secret_nonce,secret_tag,key_version,factor_state,enrolled_at_utc)
                    VALUES(@a,@f,1,@cipher,@nonce,@tag,1,1,UTC_TIMESTAMP(6)-INTERVAL 2 MINUTE)
                    """,("a",catalogSubject),("f",factorIds[3]),("cipher",extraCipher),("nonce",extraNonce),("tag",extraTag))==1,
                    "catalog synthetic subject independent factor");
            }
            finally{CryptographicOperations.ZeroMemory(extraCipher);}
            await Session(4,factorIds[3],tokens[5]);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_REQUESTS_LAB_ENABLED","true");
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED","true");
            async Task FreshStep(byte[] a,byte[] f)
            {
                var raw=await Scalar("SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f",("a",a),("f",f));
                var accepted=raw is null or DBNull?-1:Convert.ToInt64(raw,CultureInfo.InvariantCulture);
                var deadline=DateTimeOffset.UtcNow.AddSeconds(65);
                while(TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow)<=accepted)
                {
                    if(DateTimeOffset.UtcNow>=deadline)throw new InvalidOperationException("Fresh real TOTP window unavailable.");
                    await Task.Delay(250,ct);
                }
            }
            var extraRequests=new HashSet<Guid>();
            var extraAuthorities=new Dictionary<Guid,byte[]>();
            for(int n=0;n<4;n++)
            {
                await FreshStep(catalogSubject,factorIds[3]);
                var intakeFields=new Dictionary<string,string>(StringComparer.Ordinal)
                {
                    ["requestKey"]=Guid.NewGuid().ToString("D"),["right"]="access",["category"]="identity",
                    ["reason"]="Synthetic catalog pagination request "+n.ToString(CultureInfo.InvariantCulture)
                };
                var intakeProofResult=await intakeFlow.ExecuteAsync(new("delegation-a.example.test","::ffff:127.0.0.5",
                    "privacy/requests/prepare",intakeFields,tokens[5]),ct);
                Check(intakeProofResult.Allowed&&intakeProofResult.Value is C06PrivacyPreparation,"catalog genuine intake preparation");
                var intakeProof=(C06PrivacyPreparation)intakeProofResult.Value!;
                var intakeResult=await intakeFlow.ExecuteAsync(new("delegation-a.example.test","::ffff:127.0.0.5",
                    "privacy/requests/confirm",Confirm(intakeFields,intakeProof,Code(3)),tokens[5]),ct);
                Check(intakeResult.Allowed&&intakeResult.Value is C06PrivacyReceipt,"catalog genuine MFA intake receipt");
                var intakeReceipt=(C06PrivacyReceipt)intakeResult.Value!;
                Check(extraRequests.Add(intakeReceipt.RequestId)&&intakeReceipt.Right=="access"&&intakeReceipt.Category=="identity",
                    "catalog distinct real receipt");
                var extraQ=Key(intakeReceipt.RequestId);var extraBasis=Key(Guid.NewGuid());
                Check(await Exec("""
                    INSERT INTO c06_privacy_review_basis
                    (tenant_id,request_id,basis_id,revision,policy_id,policy_revision,identity_ref,purpose_ref,legal_ref,
                     retention_ref,hold_ref,verification_ref,applicability,retention_state,retain_until_utc,hold_state,evaluated_at_utc)
                    VALUES(@t,@q,@id,1,@policy,1,@ref,@ref,NULL,@ref,@ref,@ref,1,0,NULL,0,UTC_TIMESTAMP(6))
                    """,("t",t),("q",extraQ),("id",extraBasis),("policy",qPolicy),("ref",Key(Guid.NewGuid())))==1,
                    "catalog independent missing-evidence basis");
                for(int reviewer=0;reviewer<2;reviewer++)
                {
                    Check(await Exec("""
                        INSERT INTO c06_privacy_review_authority
                        (tenant_id,request_id,authority_id,revision,reviewer_account_id,reviewer_membership_id,
                         account_revision,membership_revision,authority_ref,may_assess,may_attest,valid_from_utc,valid_until_utc)
                        SELECT @t,@q,@id,1,a.account_id,m.membership_id,a.security_revision,m.approval_revision,
                          @ref,@assess,@attest,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 20 MINUTE
                        FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id
                        WHERE a.account_id=@a AND m.tenant_id=@t AND m.membership_id=@m
                        """,("t",t),("q",extraQ),("id",Key(Guid.NewGuid())),("ref",Key(Guid.NewGuid())),
                        ("assess",reviewer==0?1:0),("attest",reviewer==1?1:0),("a",accounts[reviewer]),("m",members[reviewer]))==1,
                        "catalog separate exact reviewer authority");
                }
                var reviewFields=new Dictionary<string,string>(StringComparer.Ordinal)
                {
                    ["requestId"]=intakeReceipt.RequestId.ToString("D"),["command"]="assess",["expectedRevision"]="0",
                    ["policyRevision"]="1",["basisRevision"]="1",["authorityRevision"]="1",["outcome"]="needs-evidence"
                };
                await FreshStep(accounts[0],factorIds[0]);
                var assessProof=await Prepare("privacy/review/prepare",reviewFields,0);
                var assessed=await Call("privacy/review/confirm",Confirm(reviewFields,assessProof,Code(0)),0);
                Check(assessed.Allowed&&assessed.Value is C06PrivacyReviewReceipt {Revision:1,Outcome:C06PrivacyReviewOutcome.NeedsEvidence},
                    "catalog genuine independent assessment MFA");
                var attestFields=Change(Change(reviewFields,"command","attest"),"expectedRevision","1");
                await FreshStep(accounts[1],factorIds[1]);
                var attestProof=await Prepare("privacy/review/prepare",attestFields,1);
                var attested=await Call("privacy/review/confirm",Confirm(attestFields,attestProof,Code(1)),1);
                Check(attested.Allowed&&attested.Value is C06PrivacyReviewReceipt {Revision:2,Outcome:C06PrivacyReviewOutcome.NeedsEvidence},
                    "catalog genuine independent attestation MFA");
                var extraAttestation=(C06PrivacyReviewReceipt)attested.Value!;
                Check(Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_review_provenance WHERE tenant_id=@t AND request_id=@q",
                    ("t",t),("q",extraQ)))==2,"catalog exact real review provenance");
                Check(await Exec("""
                    INSERT INTO c06_privacy_resolution_recipient
                    (tenant_id,request_id,recipient_id,revision,subject_account_id,verification_ref,valid_from_utc,valid_until_utc)
                    VALUES(@t,@q,@id,1,@subject,@ref,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 20 MINUTE)
                    """,("t",t),("q",extraQ),("id",Key(Guid.NewGuid())),("subject",catalogSubject),("ref",Key(Guid.NewGuid())))==1,
                    "catalog exact verified recipient source");
                Check(await Exec("""
                    INSERT INTO c06_privacy_resolution_plan
                    (tenant_id,request_id,plan_id,revision,attestation_id,attestation_revision,policy_id,policy_revision,
                     basis_id,basis_revision,response_template_id,response_template_revision,effect_code,approval_ref,
                     protected_records_excluded,valid_from_utc,valid_until_utc)
                    VALUES(@t,@q,@id,1,@att,2,@policy,1,@basis,1,@template,1,1,@ref,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE)
                    """,("t",t),("q",extraQ),("id",Key(Guid.NewGuid())),("att",Key(extraAttestation.EventId)),("policy",qPolicy),
                    ("basis",extraBasis),("template",Key(Guid.NewGuid())),("ref",Key(Guid.NewGuid())))==1,
                    "catalog notice-only plan backed by real reviews");
                var extraAuthority=Key(Guid.NewGuid());extraAuthorities.Add(intakeReceipt.RequestId,extraAuthority);
                Check(await Exec("""
                    INSERT INTO c06_privacy_resolution_authority
                    (tenant_id,request_id,authority_id,revision,resolver_account_id,resolver_membership_id,account_revision,
                     membership_revision,approval_ref,effect_code,valid_from_utc,valid_until_utc)
                    SELECT @t,@q,@id,1,a.account_id,m.membership_id,a.security_revision,m.approval_revision,
                      @ref,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 5 MINUTE
                    FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id
                    WHERE a.account_id=@a AND m.tenant_id=@t AND m.membership_id=@m
                    """,("t",t),("q",extraQ),("id",extraAuthority),("ref",Key(Guid.NewGuid())),("a",accounts[2]),("m",members[2]))==1,
                    "catalog independent resolution authority");
            }
            var catalogCounter=await Counter();
            var catalogProofs=Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation"));
            async Task<(Guid[] Ids,string? Next,double Ms)> RealPage(string cursor,Guid? revisedRequest=null,long revisedAuthority=1)
            {
                var timer=System.Diagnostics.Stopwatch.StartNew();
                using var response=await writeWire.Send(catalog,Change(firstPage,"cursor",cursor),tokens[2],browser:true);
                timer.Stop();
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                    "catalog real multi-request HTTP page");
                using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
                var page=json.RootElement;
                var rows=page.GetProperty("items").EnumerateArray().ToArray();
                Check(page.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{"items","nextCursor"})&&
                    rows.Length<=3&&rows.All(row=>row.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(
                        new[]{"requestId","right","category","submittedAtUtc","expectedRevision","planRevision","recipientRevision",
                            "authorityRevision","attestationRevision","outcome","disposition"})&&
                        row.GetProperty("right").GetString()=="access"&&row.GetProperty("category").GetString()=="identity"&&
                        row.GetProperty("expectedRevision").GetString()=="0"&&row.GetProperty("planRevision").GetString()=="1"&&
                        row.GetProperty("recipientRevision").GetString()=="1"&&row.GetProperty("authorityRevision").GetString()==(row.GetProperty("requestId").GetGuid()==revisedRequest?
                            revisedAuthority.ToString(CultureInfo.InvariantCulture):"1")&&
                        row.GetProperty("attestationRevision").GetString()=="2"&&row.GetProperty("outcome").GetString()=="needs-evidence"&&
                        row.GetProperty("disposition").GetString()=="pending"),"catalog real page closed projection");
                return (rows.Select(row=>row.GetProperty("requestId").GetGuid()).ToArray(),page.GetProperty("nextCursor").GetString(),timer.Elapsed.TotalMilliseconds);
            }
            var page1=await RealPage("start");
            Check(page1.Ids.Length==3&&page1.Ids.Distinct().Count()==3&&page1.Ids.All(extraRequests.Contains)&&
                page1.Next is {Length:72},"catalog actual fourth authorized choice yields opaque continuation");
            var continuation=page1.Next!;
            await WriteDeny(catalog,Change(firstPage,"cursor",continuation),HttpStatusCode.Unauthorized,
                "catalog real cursor rejects another session of same resolver",who:4);
            await WriteDeny(catalog,Change(firstPage,"cursor",continuation),HttpStatusCode.Unauthorized,
                "catalog real cursor rejects another actor",who:0);
            var damaged=Convert.FromBase64String(continuation);damaged[0]^=1;
            await WriteDeny(catalog,Change(firstPage,"cursor",Convert.ToBase64String(damaged)),HttpStatusCode.Unauthorized,
                "catalog real cursor rejects authenticated ciphertext tampering");
            var page2=await RealPage(continuation);
            Check(page2.Ids.Length==1&&page2.Next is null&&page1.Ids.Concat(page2.Ids).ToHashSet().SetEquals(extraRequests)&&
                !page1.Ids.Intersect(page2.Ids).Any(),"catalog real continuation exhaustive without duplicates or foreign choices");
            var revokedRequest=page2.Ids.Single();
            Check(await Exec("""
                UPDATE c06_privacy_resolution_authority SET revoked_at_utc=UTC_TIMESTAMP(6)
                WHERE tenant_id=@t AND request_id=@q AND authority_id=@id AND revision=1
                """,("t",t),("q",Key(revokedRequest)),("id",extraAuthorities[revokedRequest]))==1,
                "catalog independent authority revoked one way");
            var afterRevocation=await RealPage(continuation);
            Check(afterRevocation.Ids.Length==0&&afterRevocation.Next is null,
                "catalog existing cursor rechecks revoked continuation and reveals nothing");
            await WriteDeny(inspect,Change(discovery,"requestId",revokedRequest.ToString("D")),HttpStatusCode.Unauthorized,
                "catalog revoked choice cannot be inspected");
            var restarted=await RealPage("start");
            Check(restarted.Ids.ToHashSet().SetEquals(page1.Ids)&&restarted.Next is null,
                "catalog restart excludes revoked choice and has no phantom continuation");
            // Stress historical revisions of a genuinely reviewed request.
            // Only synthetic source approvals are appended, by the disposable
            // fixture principal. No receipt, review, MFA or publication forged.
            var historicalRequest=page1.Ids[0];
            var historicalAuthority=extraAuthorities[historicalRequest];
            const int historicalRevisions=81;
            for(int revision=2;revision<=historicalRevisions;revision++)
            {
                Check(await Exec("""
                    INSERT INTO c06_privacy_resolution_authority
                    (tenant_id,request_id,authority_id,revision,resolver_account_id,resolver_membership_id,account_revision,
                     membership_revision,approval_ref,effect_code,valid_from_utc,valid_until_utc)
                    SELECT tenant_id,request_id,authority_id,@rev,resolver_account_id,resolver_membership_id,account_revision,
                      membership_revision,@ref,effect_code,valid_from_utc,valid_until_utc
                    FROM c06_privacy_resolution_authority
                    WHERE tenant_id=@t AND request_id=@q AND authority_id=@id AND revision=1
                    """,("t",t),("q",Key(historicalRequest)),("id",historicalAuthority),("rev",revision),
                    ("ref",Key(Guid.NewGuid())))==1,"catalog independent synthetic authority revision "+revision);
            }
            var historicPage=await RealPage("start",historicalRequest,historicalRevisions);
            Check(historicPage.Ids.SequenceEqual(restarted.Ids)&&historicPage.Next is null,
                "catalog eighty-one authority revisions produce one latest choice without duplicate or lost request");
            var staleSelection=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["requestId"]=historicalRequest.ToString("D"),["expectedRevision"]="0",["planRevision"]="1",
                ["recipientRevision"]="1",["authorityRevision"]="1",["attestationRevision"]="2"
            };
            await WriteDeny(prepare,staleSelection,HttpStatusCode.Unauthorized,
                "catalog superseded authority cannot prepare notice despite active old source");
            Check(await Exec("""
                UPDATE c06_privacy_resolution_authority SET revoked_at_utc=UTC_TIMESTAMP(6)
                WHERE tenant_id=@t AND request_id=@q AND authority_id=@id AND revision=@rev
                """,("t",t),("q",Key(historicalRequest)),("id",historicalAuthority),("rev",historicalRevisions))==1,
                "catalog latest historical authority revoked");
            Check(Convert.ToInt64(await Scalar("""
                SELECT COUNT(*) FROM c06_privacy_resolution_authority
                WHERE tenant_id=@t AND request_id=@q AND authority_id=@id AND revision<@rev
                  AND revoked_at_utc IS NULL AND valid_until_utc>UTC_TIMESTAMP(6)
                """,("t",t),("q",Key(historicalRequest)),("id",historicalAuthority),("rev",historicalRevisions)))==80,
                "catalog eighty older authorities remain active but cannot revive");
            var historicRevokedPage=await RealPage("start");
            Check(historicRevokedPage.Ids.SequenceEqual(restarted.Ids.Skip(1))&&historicRevokedPage.Next is null,
                "catalog latest revocation hides all eighty active older revisions");
            await WriteDeny(inspect,Change(discovery,"requestId",historicalRequest.ToString("D")),HttpStatusCode.Unauthorized,
                "catalog latest revoked authority denies exact inspection");
            Console.WriteLine(FormattableString.Invariant($"MEASURE C06-11 NOTICE HISTORY revisions={historicalRevisions} latest_ms={historicPage.Ms:F2} revoked_ms={historicRevokedPage.Ms:F2}"));

            Check(await Notices()==1&&await Consumed()==1&&await SuccessAudit()==1&&Equals(catalogCounter,await Counter())&&
                catalogProofs==Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation")),
                "catalog multipage and revocation preserve publication proof factor and audit");
            Console.WriteLine(FormattableString.Invariant($"MEASURE C06-11 NOTICE CATALOG eligible=4 first_ms={page1.Ms:F2} next_ms={page2.Ms:F2} revoked_ms={afterRevocation.Ms:F2} restart_ms={restarted.Ms:F2}"));
            Console.WriteLine($"PASS C06-11 PRIVACY NOTICE MFA MYSQL checks={checks}; structured internal publication only, no legal fulfilment");

            // New category scenario after the historical notice assertions.
            // Only approval sources are synthetic; intake, review, MFA,
            // publication and profile writes use the actual runtime flow.
            var paProfile=new Dictionary<string,string>(StringComparer.Ordinal)
            {["displayName"]="Synthetic Profile V1",["language"]="es-HN",["timeZone"]="America/Tegucigalpa"};
            Check((await Call("profile/save",paProfile,5)).Allowed,"profile actual source saved by subject");
            await FreshStep(catalogSubject,factorIds[3]);
            var paIntake=new Dictionary<string,string>(StringComparer.Ordinal)
            {["requestKey"]=Guid.NewGuid().ToString("D"),["right"]="access",["category"]="profile",["reason"]="Synthetic profile access"};
            var paIntakePrepared=await intakeFlow.ExecuteAsync(new("delegation-a.example.test","::ffff:127.0.0.5",
                "privacy/requests/prepare",paIntake,tokens[5]),ct);
            Check(paIntakePrepared.Allowed&&paIntakePrepared.Value is C06PrivacyPreparation,"profile actual intake preparation");
            var paReceived=await intakeFlow.ExecuteAsync(new("delegation-a.example.test","::ffff:127.0.0.5",
                "privacy/requests/confirm",Confirm(paIntake,(C06PrivacyPreparation)paIntakePrepared.Value!,Code(3)),tokens[5]),ct);
            Check(paReceived.Allowed&&paReceived.Value is C06PrivacyReceipt,"profile genuine MFA intake receipt");
            var paRequest=((C06PrivacyReceipt)paReceived.Value!).RequestId;var paQ=Key(paRequest);
            var paPolicy=Key(Guid.NewGuid());var paRef=Key(Guid.NewGuid());
            var paPolicyRev=1L+Convert.ToInt64(await Scalar("""
                SELECT COALESCE(MAX(revision),0) FROM c06_privacy_review_policy
                WHERE tenant_id=@t AND right_code='access' AND category_code='profile'
                """,("t",t)));
            Check(await Exec("""
                INSERT INTO c06_privacy_review_policy
                (tenant_id,policy_id,revision,right_code,category_code,approval_ref,purpose_rule_ref,legal_basis_rule_ref,
                 retention_rule_ref,valid_from_utc,valid_until_utc)
                VALUES(@t,@id,@rev,'access','profile',@ref,@ref,@ref,@ref,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 20 MINUTE)
                """,("t",t),("id",paPolicy),("rev",paPolicyRev),("ref",paRef))==1,"profile synthetic independent policy");
            async Task<byte[]> AppendProfileBasis(long revision)
            {
                var basisId=Key(Guid.NewGuid());
                Check(await Exec("""
                    INSERT INTO c06_privacy_review_basis
                    (tenant_id,request_id,basis_id,revision,policy_id,policy_revision,identity_ref,purpose_ref,legal_ref,
                     retention_ref,hold_ref,verification_ref,applicability,retention_state,retain_until_utc,hold_state,evaluated_at_utc)
                    VALUES(@t,@q,@id,@rev,@policy,@pr,@ref,@ref,@ref,@ref,@ref,@ref,1,1,NULL,1,UTC_TIMESTAMP(6))
                    """,("t",t),("q",paQ),("id",basisId),("rev",revision),("policy",paPolicy),("pr",paPolicyRev),
                    ("ref",Key(Guid.NewGuid())))==1,"profile independent basis revision "+revision);
                return basisId;
            }
            var paBasis=await AppendProfileBasis(1);
            for(int reviewer=0;reviewer<2;reviewer++)
            {
                Check(await Exec("""
                    INSERT INTO c06_privacy_review_authority
                    (tenant_id,request_id,authority_id,revision,reviewer_account_id,reviewer_membership_id,
                     account_revision,membership_revision,authority_ref,may_assess,may_attest,valid_from_utc,valid_until_utc)
                    SELECT @t,@q,@id,1,a.account_id,m.membership_id,a.security_revision,m.approval_revision,
                     @ref,@assess,@attest,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 20 MINUTE
                    FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id
                    WHERE a.account_id=@a AND m.tenant_id=@t AND m.membership_id=@m
                    """,("t",t),("q",paQ),("id",Key(Guid.NewGuid())),("ref",Key(Guid.NewGuid())),
                    ("assess",reviewer==0?1:0),("attest",reviewer==1?1:0),("a",accounts[reviewer]),("m",members[reviewer]))==1,
                    "profile independent reviewer authority");
            }
            var paReview=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["requestId"]=paRequest.ToString("D"),["command"]="assess",["expectedRevision"]="0",
                ["policyRevision"]=paPolicyRev.ToString(CultureInfo.InvariantCulture),["basisRevision"]="1",
                ["authorityRevision"]="1",["outcome"]="further-review"
            };
            await FreshStep(accounts[0],factorIds[0]);
            var paAssessProof=await Prepare("privacy/review/prepare",paReview,0);
            var paAssessed=await Call("privacy/review/confirm",Confirm(paReview,paAssessProof,Code(0)),0);
            Check(paAssessed.Allowed&&paAssessed.Value is C06PrivacyReviewReceipt {Revision:1,Outcome:C06PrivacyReviewOutcome.FurtherReview},
                "profile genuine assessment MFA");
            var paAttest=Change(Change(paReview,"command","attest"),"expectedRevision","1");
            await FreshStep(accounts[1],factorIds[1]);
            var paAttestProof=await Prepare("privacy/review/prepare",paAttest,1);
            var paAttested=await Call("privacy/review/confirm",Confirm(paAttest,paAttestProof,Code(1)),1);
            Check(paAttested.Allowed&&paAttested.Value is C06PrivacyReviewReceipt {Revision:2,Outcome:C06PrivacyReviewOutcome.FurtherReview},
                "profile independent attestation MFA");
            var paAttestation=Key(((C06PrivacyReviewReceipt)paAttested.Value!).EventId);
            var paHandler=Key(Guid.Parse("7f060011-a001-4000-8000-000000000001"));
            var paTarget=Key(Guid.NewGuid());var paPlan=Key(Guid.NewGuid());var paTemplate=Key(Guid.NewGuid());
            async Task StageProfileVersion(long revision)
            {
                var verifiedRef=Key(Guid.NewGuid());
                Check(await Exec("""
                    INSERT INTO c06_privacy_resolution_target
                    (tenant_id,request_id,target_id,revision,subject_account_id,handler_id,handler_revision,
                     verification_ref,protected_records_excluded,verified_at_utc)
                    VALUES(@t,@q,@id,@rev,@subject,@handler,1,@ref,1,UTC_TIMESTAMP(6))
                    """,("t",t),("q",paQ),("id",paTarget),("rev",revision),("subject",catalogSubject),
                    ("handler",paHandler),("ref",verifiedRef))==1,"profile independent target revision "+revision);
                byte[] protectedProfile,profilePhoto;long photoState;DateTime updated;
                await using(var cmd=new MySqlCommand("""
                    SELECT protected_profile,photo_state,photo_png,updated_at_utc
                    FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a
                    """,db))
                {
                    cmd.Parameters.AddWithValue("@t",t);cmd.Parameters.AddWithValue("@a",catalogSubject);
                    await using var reader=await cmd.ExecuteReaderAsync(ct);
                    Check(await reader.ReadAsync(ct),"profile exact target source row");
                    protectedProfile=(byte[])reader.GetValue(0);photoState=Convert.ToInt64(reader.GetValue(1));
                    profilePhoto=reader.IsDBNull(2)?Array.Empty<byte>():(byte[])reader.GetValue(2);updated=reader.GetDateTime(3);
                }
                using(var stream=new MemoryStream())
                {
                    using var writer=new BinaryWriter(stream,Encoding.UTF8,true);
                    writer.Write("CRECISOL/C06/profile-access-target/v1");writer.Write(t);writer.Write(catalogSubject);
                    writer.Write(paQ);writer.Write(paTarget);writer.Write(revision);writer.Write(updated.Ticks);
                    writer.Write(protectedProfile.Length);writer.Write(protectedProfile);writer.Write(photoState);
                    writer.Write(profilePhoto.Length);writer.Write(profilePhoto);writer.Flush();
                    var encoded=stream.ToArray();var commitment=HMACSHA256.HashData(tokenKey,encoded);
                    try
                    {
                        Check(await Exec("""
                            INSERT INTO c06_privacy_profile_access_target
                            (tenant_id,request_id,target_revision,target_id,subject_account_id,verification_ref,profile_updated_at_utc,profile_commitment)
                            VALUES(@t,@q,@rev,@target,@subject,@ref,@updated,@commitment)
                            """,("t",t),("q",paQ),("rev",revision),("target",paTarget),("subject",catalogSubject),
                            ("ref",verifiedRef),("updated",updated),("commitment",commitment))==1,"profile version independently committed");
                    }
                    finally{CryptographicOperations.ZeroMemory(encoded);CryptographicOperations.ZeroMemory(commitment);
                        CryptographicOperations.ZeroMemory(protectedProfile);CryptographicOperations.ZeroMemory(profilePhoto);
                        if(stream.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());}
                }
                Check(await Exec("""
                    INSERT INTO c06_privacy_resolution_plan
                    (tenant_id,request_id,plan_id,revision,attestation_id,attestation_revision,policy_id,policy_revision,
                     basis_id,basis_revision,response_template_id,response_template_revision,handler_id,handler_revision,target_id,target_revision,
                     effect_code,approval_ref,protected_records_excluded,valid_from_utc,valid_until_utc)
                    VALUES(@t,@q,@id,@rev,@att,2,@policy,@pr,@basis,1,@template,1,@handler,1,@target,@rev,2,@ref,1,
                     UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE)
                    """,("t",t),("q",paQ),("id",paPlan),("rev",revision),("att",paAttestation),("policy",paPolicy),("pr",paPolicyRev),
                    ("basis",paBasis),("template",paTemplate),("handler",paHandler),("target",paTarget),("ref",Key(Guid.NewGuid())))==1,
                    "profile exact plan revision "+revision);
            }
            Check(await Exec("""
                INSERT INTO c06_privacy_resolution_recipient
                (tenant_id,request_id,recipient_id,revision,subject_account_id,verification_ref,valid_from_utc,valid_until_utc)
                VALUES(@t,@q,@id,1,@subject,@ref,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 15 MINUTE)
                """,("t",t),("q",paQ),("id",Key(Guid.NewGuid())),("subject",catalogSubject),("ref",Key(Guid.NewGuid())))==1,
                "profile exact recipient");
            await StageProfileVersion(1);
            Check(await Exec("""
                INSERT INTO c06_privacy_resolution_authority
                (tenant_id,request_id,authority_id,revision,resolver_account_id,resolver_membership_id,account_revision,
                 membership_revision,approval_ref,effect_code,valid_from_utc,valid_until_utc)
                SELECT @t,@q,@id,1,a.account_id,m.membership_id,a.security_revision,m.approval_revision,
                 @ref,2,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 5 MINUTE
                FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id
                WHERE a.account_id=@a AND m.tenant_id=@t AND m.membership_id=@m
                """,("t",t),("q",paQ),("id",Key(Guid.NewGuid())),("ref",Key(Guid.NewGuid())),("a",accounts[2]),("m",members[2]))==1,
                "profile independent resolution authority");
            const string paPrepare="privacy/profile-access/prepare",paConfirm="privacy/profile-access/confirm",paRead="privacy/profile-access/read";
            var paFields=new Dictionary<string,string>(StringComparer.Ordinal)
            {["requestId"]=paRequest.ToString("D"),["expectedRevision"]="0",["planRevision"]="1",
             ["recipientRevision"]="1",["authorityRevision"]="1",["attestationRevision"]="2"};
            await Deny(paPrepare,paFields,"profile disabled by default",4);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED","true");
            await Deny(paPrepare,paFields,"profile reviewer cannot resolve",0);
            await Deny(paPrepare,paFields,"profile subject cannot self resolve",5);
            await Deny(prepare,paFields,"profile category cannot pass notice-only path",4);
            var paProof1=await Prepare(paPrepare,paFields,4);
            var paCounter=await Counter();
            Check((await Call("profile/save",Change(paProfile,"displayName","Synthetic Profile V2"),5)).Allowed,
                "profile changed through real subject path");
            var paPixels=new byte[64*64*4];
            Array.Fill(paPixels,(byte)127);
            Check((await Call("profile/photo-upload",new(StringComparer.Ordinal){["pixels"]=Convert.ToBase64String(paPixels)},5)).Allowed,
                "profile actual raster saved");
            var paExpectedPng=Convert.ToBase64String(C06ProtectedContent.EncodePhoto(paPixels));
            await Deny(paConfirm,Confirm(paFields,paProof1,Code(2)),"profile changed target denies old MFA intent",4);
            async Task<long> ProfileEvents()=>Convert.ToInt64(await Scalar(
                "SELECT COUNT(*) FROM c06_privacy_notice_event WHERE tenant_id=@t AND request_id=@q",("t",t),("q",paQ)));
            async Task<long> ProfileConsumed()=>Convert.ToInt64(await Scalar(
                "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE tenant_id=@t AND request_id=@q AND consumed_at_utc IS NOT NULL",
                ("t",t),("q",paQ)));
            async Task<long> ProfileSuccessAudit()=>Convert.ToInt64(await Scalar("""
                SELECT COUNT(*) FROM c05_identity_audit WHERE tenant_id=@t AND actor_account_id=@a
                 AND action_code='privacy/profile-access/confirm' AND outcome_code=1
                """,("t",t),("a",accounts[2])));
            Check(await ProfileEvents()==0&&await ProfileConsumed()==0&&Equals(paCounter,await Counter())&&await ProfileSuccessAudit()==0,
                "profile changed source preserves proof counter and publication");
            await StageProfileVersion(2);
            var paCurrent=Change(paFields,"planRevision","2");
            await Deny(paConfirm,Confirm(paCurrent,paProof1,Code(2)),"profile superseded proof cannot follow new version",4);
            await FreshStep(accounts[2],factorIds[2]);
            const string resolverFlag="CRECISOL_C06_PRIVACY_PROFILE_RESOLVER_HTTP_LAB_ENABLED";
            const string paInspect="privacy/profile-access/inspect",paCatalog="privacy/profile-access/catalog";
            var paFind=new Dictionary<string,string>{{"requestId",paRequest.ToString("D")}};
            Environment.SetEnvironmentVariable(resolverFlag,"true");
            await using var profileResolverWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
            async Task ProfileResolverDeny(string op,Dictionary<string,string> fields,HttpStatusCode status,string label,
                int who=4,bool anonymous=false,string host="delegation-a.example.test",bool csrf=true)
            {
                using var response=await profileResolverWire.Send(op,fields,anonymous?null:tokens[who],host,browser:true,csrf:csrf);
                Check(response.StatusCode==status&&string.IsNullOrWhiteSpace(await response.Content.ReadAsStringAsync(ct))&&
                    response.Headers.CacheControl is {NoStore:true,Private:true},label);
            }
            await ProfileResolverDeny(paInspect,paFind,HttpStatusCode.Unauthorized,"profile resolver HTTP denies anonymous",anonymous:true);
            await ProfileResolverDeny(paInspect,paFind,HttpStatusCode.Unauthorized,"profile resolver HTTP denies reviewer",who:0);
            await ProfileResolverDeny(paInspect,paFind,HttpStatusCode.Unauthorized,"profile resolver HTTP denies subject",who:5);
            await ProfileResolverDeny(paInspect,paFind,HttpStatusCode.Unauthorized,"profile resolver HTTP denies foreign host",host:"delegation-b.example.test");
            await ProfileResolverDeny(paInspect,paFind,HttpStatusCode.BadRequest,"profile resolver HTTP requires CSRF",csrf:false);
            await ProfileResolverDeny(paPrepare,Change(paCurrent,"planRevision","01"),HttpStatusCode.BadRequest,"profile resolver HTTP rejects noncanonical revision");
            await ProfileResolverDeny(paPrepare,paFields,HttpStatusCode.Unauthorized,"profile resolver HTTP rejects stale plan");
            await ProfileResolverDeny(paPrepare,Change(paCurrent,"effect","erase"),HttpStatusCode.BadRequest,"profile resolver HTTP rejects effect selector");
            // Both routes are registered and the same resolver holds a live
            // notice authority for another request. Neither purpose may borrow
            // the other's plan, authority, challenge or data.
            var noticeOnlyRequest=historicRevokedPage.Ids[0];
            var noticeOnlyFind=Change(paFind,"requestId",noticeOnlyRequest.ToString("D"));
            var noticeOnlySelection=new Dictionary<string,string>(StringComparer.Ordinal)
            {["requestId"]=noticeOnlyRequest.ToString("D"),["expectedRevision"]="0",["planRevision"]="1",
             ["recipientRevision"]="1",["authorityRevision"]="1",["attestationRevision"]="2"};
            var crossProofCount=Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation"));
            using(var response=await profileResolverWire.Send(inspect,noticeOnlyFind,tokens[4],browser:true))
            {
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                    "effect isolation positive control same resolver can inspect live notice");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("requestId").GetGuid()==noticeOnlyRequest&&
                    json.RootElement.GetProperty("outcome").GetString()!="further-review",
                    "effect isolation positive control exact notice metadata");
            }
            await ProfileResolverDeny(paInspect,noticeOnlyFind,HttpStatusCode.Unauthorized,"profile resolver denies live notice authority");
            await ProfileResolverDeny(paPrepare,noticeOnlySelection,HttpStatusCode.Unauthorized,"profile resolver denies live notice plan");
            await ProfileResolverDeny(inspect,paFind,HttpStatusCode.Unauthorized,"notice resolver denies live profile authority");
            await ProfileResolverDeny(prepare,paCurrent,HttpStatusCode.Unauthorized,"notice resolver denies live profile plan");
            var stillValidNoticeCursor=await RealPage(continuation);
            Check(stillValidNoticeCursor.Ids.Length==0&&stillValidNoticeCursor.Next is null,
                "effect isolation positive control notice cursor remains authentic after revocation");
            await ProfileResolverDeny(paCatalog,Change(firstPage,"cursor",continuation),HttpStatusCode.Unauthorized,
                "profile resolver denies authentic notice cursor in same session",who:2);
            await ProfileResolverDeny(paCatalog,new Dictionary<string,string>{{"cursor",Convert.ToBase64String(RandomNumberGenerator.GetBytes(52))}},
                HttpStatusCode.Unauthorized,"profile resolver denies unauthenticated cursor");
            await ProfileResolverDeny(paCatalog,new Dictionary<string,string>{{"cursor","not-a-cursor"}},
                HttpStatusCode.BadRequest,"profile resolver rejects malformed cursor");
            using(var response=await profileResolverWire.Send(paInspect,paFind,tokens[4]))
            {
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                    "profile resolver bearer positive control");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.GetProperty("requestId").GetGuid()==paRequest&&
                    json.RootElement.GetProperty("right").GetString()=="access"&&
                    json.RootElement.GetProperty("category").GetString()=="profile"&&
                    json.RootElement.EnumerateObject().Count()==11,"profile resolver bearer returns metadata only");
            }
            Check(await Notices()==1&&await Consumed()==1&&await ProfileEvents()==0&&await ProfileConsumed()==0&&
                crossProofCount==Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation"))&&
                Equals(paCounter,await Counter()),"effect isolation denies without proof consumption publication or MFA counter change");
            using(var response=await profileResolverWire.Send(paCatalog,new Dictionary<string,string>{{"cursor","start"}},tokens[4],browser:true))
            {
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},"profile resolver HTTP bounded private catalog");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var page=json.RootElement;
                Check(page.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{"items","nextCursor"})&&
                    page.GetProperty("items").GetArrayLength()==1&&page.GetProperty("nextCursor").ValueKind==JsonValueKind.Null&&
                    page.GetProperty("items")[0].GetProperty("requestId").GetGuid()==paRequest,"profile resolver HTTP exact own authorized catalog");
            }
            using(var response=await profileResolverWire.Send(paInspect,paFind,tokens[4],browser:true))
            {
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},"profile resolver HTTP authorized inspection");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));var row=json.RootElement;
                Check(row.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{
                    "requestId","right","category","submittedAtUtc","expectedRevision","planRevision","recipientRevision","authorityRevision","attestationRevision","outcome","disposition"})&&
                    row.GetProperty("requestId").GetGuid()==paRequest&&row.GetProperty("planRevision").GetString()=="2"&&
                    row.GetProperty("right").GetString()=="access"&&row.GetProperty("category").GetString()=="profile"&&
                    row.GetProperty("outcome").GetString()=="further-review","profile resolver HTTP metadata only");
            }
            Check(await ProfileEvents()==0&&await ProfileConsumed()==0&&Equals(paCounter,await Counter()),"profile resolver HTTP discovery has no effect");
            C06PrivacyPreparation paProof2;
            using(var response=await profileResolverWire.Send(paPrepare,paCurrent,tokens[4],browser:true))
            {
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},"profile resolver HTTP exact preparation");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                Check(json.RootElement.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{"challenge","expiresAtUtc"}),
                    "profile resolver HTTP preparation contains challenge only");
                paProof2=new(json.RootElement.GetProperty("challenge").GetString()!,json.RootElement.GetProperty("expiresAtUtc").GetDateTimeOffset());
            }
            // The challenge is fresh and valid for profile confirmation;
            // presenting it to the notice route must not consume it.
            await ProfileResolverDeny(confirm,Confirm(paCurrent,paProof2,Code(2)),HttpStatusCode.Unauthorized,
                "notice resolver denies fresh profile challenge");
            Check(await ProfileEvents()==0&&await ProfileConsumed()==0&&Equals(paCounter,await Counter()),
                "cross-effect challenge rejection preserves current MFA and publication");
            const string rectPrepare="privacy/profile-rectification/prepare",rectConfirm="privacy/profile-rectification/confirm";
            const string rectFlag="CRECISOL_C06_PRIVACY_PROFILE_RECTIFICATION_LAB_ENABLED";
            var rectKeys=Enumerable.Range(0,4).Select(_=>RandomNumberGenerator.GetBytes(32)).ToArray();
            try
            {
                using var config=new Crecisol.Infrastructure.Authorization.C06ProfileRectificationKeys(
                    1,rectKeys[0],1,rectKeys[1],rectKeys[2],rectKeys[3]);
                using var rectFlow=new MySqlOperationalIdentityFlow(runtime.ConnectionString,tokenKey,encryption,login,
                    crypto,new OperationalPasskeyCrypto(),mailbox,config);
                Environment.SetEnvironmentVariable(rectFlag,null);
                Check(!(await Call(rectPrepare,paCurrent,4,target:rectFlow)).Allowed,"rectification default disabled");
                Environment.SetEnvironmentVariable(rectFlag,"true");
                Check(!(await Call(rectPrepare,paCurrent,4)).Allowed,"rectification enabled without keys denied");
                Check(!(await Call(rectPrepare,paCurrent,4,target:rectFlow)).Allowed,"rectification cannot reuse access authority");
                Check(!(await Call(rectConfirm,Confirm(paCurrent,paProof2,Code(2)),4,target:rectFlow)).Allowed,
                    "rectification cannot consume access confirmation");
                Check(!(await Call(rectPrepare,paCurrent,4,host:"delegation-b.example.test",target:rectFlow)).Allowed,
                    "rectification foreign tenant denied");
                await using var rectWire=await DelegationWireFixture.Start(runtime.ConnectionString,rectFlow,tokenKey,encryption,login,mailbox);
                using(var response=await rectWire.Send(rectPrepare,paCurrent,tokens[4]))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"rectification no HTTP route even with keys and flag");
                using(var response=await rectWire.Send("privacy/profile-rectification/read",
                    new Dictionary<string,string>(StringComparer.Ordinal){["requestId"]=paRequest.ToString("D")},tokens[4]))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"rectification receipt has no HTTP route even with keys and flag");
                Check(await ProfileEvents()==0&&await ProfileConsumed()==0&&Equals(paCounter,await Counter())&&await ProfileSuccessAudit()==0,
                    "rectification denials preserve fresh access proof, MFA counter and publication");
            }
            finally
            {
                Environment.SetEnvironmentVariable(rectFlag,null);
                foreach(var key in rectKeys)CryptographicOperations.ZeroMemory(key);
            }
            try
            {
                var failed=await Call(paConfirm,Confirm(paCurrent,paProof2,Code(2)),4,target:rollbackFlow);
                Check(!failed.Allowed,"profile late publication failure denied");
            }
            catch(MySqlException ex) when(ex.Number==1142){Check(true,"profile late publication failure denied");}
            Check(await ProfileEvents()==0&&await ProfileConsumed()==0&&Equals(paCounter,await Counter())&&await ProfileSuccessAudit()==0,
                "profile rollback preserves proof counter and publication");
            C06ProfileAccessPublication paReceipt;
            using(var response=await profileResolverWire.Send(paConfirm,Confirm(paCurrent,paProof2,Code(2)),tokens[4],browser:true))
            {
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},"profile resolver HTTP real MFA confirmation");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));var row=json.RootElement;
                Check(row.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{
                    "requestId","publicationId","revision","recordedAtUtc","status","disposition"})&&
                    row.GetProperty("requestId").GetGuid()==paRequest&&row.GetProperty("revision").GetString()=="1"&&
                    row.GetProperty("status").GetString()=="category-action-recorded"&&row.GetProperty("disposition").GetString()=="pending",
                    "profile actual MFA publication contains receipt only");
                paReceipt=new(paRequest,row.GetProperty("publicationId").GetGuid(),1,row.GetProperty("recordedAtUtc").GetDateTimeOffset());
            }
            await ProfileResolverDeny(paInspect,paFind,HttpStatusCode.Unauthorized,"profile resolver HTTP cannot reuse published attestation");
            await ProfileResolverDeny(paConfirm,Confirm(paCurrent,paProof2,Code(2)),HttpStatusCode.Unauthorized,"profile resolver HTTP rejects committed replay");
            Environment.SetEnvironmentVariable(resolverFlag,null);
            await ProfileResolverDeny(paInspect,paFind,HttpStatusCode.NotFound,"profile resolver HTTP disabled after registration");
            var paSelector=new Dictionary<string,string>(StringComparer.Ordinal)
            {["requestId"]=paRequest.ToString("D"),["publicationId"]=paReceipt.PublicationId.ToString("D")};
            await Deny(paRead,paSelector,"profile resolver cannot read private data",4);
            await Deny(paRead,paSelector,"profile same-tenant reviewer denied",0);
            await Deny(paRead,paSelector,"profile foreign host denied",5,"delegation-b.example.test");
            await Deny(paRead,Change(paSelector,"publicationId",Guid.NewGuid().ToString("D")),"profile forged publication denied",5);
            await Deny(paRead,Change(paSelector,"subjectId",Guid.NewGuid().ToString("D")),"profile browser subject selector denied",5);
            await Deny(read,paSelector,"profile generic notice route cannot disclose data",5);
            var paOpened=await Call(paRead,paSelector,5);
            Check(paOpened.Allowed&&paOpened.Value is C06ProfileAccessProjection paProjection&&paProjection.Publication==paReceipt&&
                paProjection.DisplayName=="Synthetic Profile V2"&&paProjection.Language=="es-HN"&&
                paProjection.TimeZone=="America/Tegucigalpa"&&paProjection.PhotoPngBase64==paExpectedPng,
                "profile subject receives exact actual profile and canonical raster");

            // Expose only the subject's already committed profile projection.
            // The HTTP client has no publication, tenant or subject selector.
            var paDiscovery=new Dictionary<string,string>(StringComparer.Ordinal){["requestId"]=paRequest.ToString("D")};
            Check((await Call(paRead,paDiscovery,5)).Value is C06ProfileAccessProjection discoveredProfile&&
                discoveredProfile.Publication==paReceipt,"profile own discovery resolves exact latest publication");
            await Deny(paRead,Change(paDiscovery,"publicationId","invalid"),"profile invalid explicit selector cannot discover",5);
            await Deny(paRead,paDiscovery,"profile resolver cannot discover subject profile",4);
            const string paHttpFlag="CRECISOL_C06_PRIVACY_PROFILE_ACCESS_HTTP_LAB_ENABLED";
            const string paInternalFlag="CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED";
            Environment.SetEnvironmentVariable(paHttpFlag,null);
            await using(var noProfileHttp=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
            {
                using var response=await noProfileHttp.Send(paRead,paDiscovery,tokens[5]);
                Check(response.StatusCode==HttpStatusCode.NotFound,"profile HTTP internal flag alone cannot register read");
            }
            Environment.SetEnvironmentVariable(paHttpFlag,"true");
            Environment.SetEnvironmentVariable(paInternalFlag,null);
            await using(var noProfileInternal=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
            {
                using var response=await noProfileInternal.Send(paRead,paDiscovery,tokens[5]);
                Check(response.StatusCode==HttpStatusCode.NotFound,"profile HTTP flag alone cannot register read");
            }
            Environment.SetEnvironmentVariable(paInternalFlag,"true");
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED",null);
            await using(var noProfileNotice=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
            {
                using var response=await noProfileNotice.Send(paRead,paDiscovery,tokens[5]);
                Check(response.StatusCode==HttpStatusCode.NotFound,"profile HTTP requires notice runtime gate");
            }
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED","true");
            await using var paWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
            async Task PaWireDeny(Dictionary<string,string> input,HttpStatusCode status,string label,
                int who=5,string host="delegation-a.example.test",bool browser=false,bool csrf=true,
                bool anonymous=false,string? header=null,string? raw=null)
            {
                using var response=await paWire.Send(paRead,input,anonymous?null:tokens[who],host,raw,header,browser:browser,csrf:csrf);
                Check(response.StatusCode==status&&string.IsNullOrWhiteSpace(await response.Content.ReadAsStringAsync(ct))&&
                    response.Headers.CacheControl is {NoStore:true,Private:true},label);
            }
            await PaWireDeny(paDiscovery,HttpStatusCode.Unauthorized,"profile HTTP requires subject session",anonymous:true);
            await PaWireDeny(paDiscovery,HttpStatusCode.Unauthorized,"profile HTTP denies resolver",who:4);
            await PaWireDeny(paDiscovery,HttpStatusCode.Unauthorized,"profile HTTP denies other tenant actor",who:0);
            await PaWireDeny(paDiscovery,HttpStatusCode.Unauthorized,"profile HTTP denies cross-tenant host",host:"delegation-b.example.test");
            await PaWireDeny(Change(paDiscovery,"requestId",Guid.NewGuid().ToString("D")),HttpStatusCode.Unauthorized,"profile HTTP denies unknown request");
            await PaWireDeny(Change(paDiscovery,"requestId","invalid"),HttpStatusCode.BadRequest,"profile HTTP rejects malformed request ID");
            await PaWireDeny(paSelector,HttpStatusCode.BadRequest,"profile HTTP rejects publication selector");
            await PaWireDeny(Change(paDiscovery,"subjectId",Guid.NewGuid().ToString("D")),HttpStatusCode.BadRequest,"profile HTTP rejects subject selector");
            await PaWireDeny(paDiscovery,HttpStatusCode.BadRequest,"profile HTTP rejects tenant header",header:"X-Tenant-ID");
            await PaWireDeny(paDiscovery,HttpStatusCode.BadRequest,"profile HTTP rejects duplicate request selector",
                raw:JsonSerializer.Serialize(paDiscovery).TrimEnd('}')+",\"requestId\":\""+paRequest.ToString("D")+"\"}");
            await PaWireDeny(paDiscovery,HttpStatusCode.BadRequest,"profile HTTP browser requires CSRF",browser:true,csrf:false);
            foreach(bool browser in new[]{false,true})
            {
                using var response=await paWire.Send(paRead,paDiscovery,tokens[5],browser:browser);
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                    "profile HTTP returns private subject response "+browser);
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var item=json.RootElement;
                var names=item.EnumerateObject().Select(property=>property.Name).ToArray();
                Check(names.Length==9&&names.ToHashSet(StringComparer.Ordinal).SetEquals(new[]{
                    "requestId","publicationId","revision","recordedAtUtc","displayName","language","timeZone","photoPngBase64","disposition"})&&
                    item.GetProperty("requestId").GetGuid()==paRequest&&item.GetProperty("publicationId").GetGuid()==paReceipt.PublicationId&&
                    item.GetProperty("revision").GetString()==paReceipt.Revision.ToString(CultureInfo.InvariantCulture)&&
                    item.GetProperty("recordedAtUtc").GetDateTimeOffset()==paReceipt.RecordedAtUtc&&
                    item.GetProperty("displayName").GetString()=="Synthetic Profile V2"&&item.GetProperty("language").GetString()=="es-HN"&&
                    item.GetProperty("timeZone").GetString()=="America/Tegucigalpa"&&item.GetProperty("photoPngBase64").GetString()==paExpectedPng&&
                    item.GetProperty("disposition").GetString()=="pending","profile HTTP exact nine-field projection "+browser);
            }
            foreach(var op in new[]{paPrepare,paConfirm})
            {
                using var response=await paWire.Send(op,paCurrent,tokens[4]);
                Check(response.StatusCode==HttpStatusCode.NotFound,"profile HTTP does not register resolver "+op);
            }
            Environment.SetEnvironmentVariable(paHttpFlag,null);
            await PaWireDeny(paDiscovery,HttpStatusCode.NotFound,"profile HTTP deactivation after registration");
            Environment.SetEnvironmentVariable(paHttpFlag,"true");
            await Deny(paConfirm,Confirm(paCurrent,paProof2,Code(2)),"profile committed MFA replay denied",4);
            await AppendProfileBasis(2);
            await Deny(paRead,paSelector,"profile superseded basis denies disclosure without profile change",5);
            await PaWireDeny(paDiscovery,HttpStatusCode.Unauthorized,"profile HTTP superseded basis denies disclosure");
            Environment.SetEnvironmentVariable(paHttpFlag,null);
            Check(await ProfileEvents()==1&&await ProfileConsumed()==1&&!Equals(paCounter,await Counter())&&await ProfileSuccessAudit()==1,
                "profile one immutable publication and one real MFA proof");
            Console.WriteLine($"PASS C06-11 PROFILE ACCESS MFA MYSQL cumulative checks={checks}; isolated profile only");


        }
        finally
        {
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_RESOLVER_HTTP_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_ACCESS_HTTP_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_REQUESTS_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED",null);
            foreach(var value in seeds.Concat(new[]{tokenKey,encryption,login,mailbox}))CryptographicOperations.ZeroMemory(value);
        }
    }
}
