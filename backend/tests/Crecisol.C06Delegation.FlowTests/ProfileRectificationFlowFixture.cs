using System.Globalization;
using System.Net;
using Crecisol.Api.Contracts;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Crecisol.Application.Identity;
using Crecisol.CredentialSecurity;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using Crecisol.Infrastructure.Identity;
using MySqlConnector;

namespace Crecisol.C06Delegation.FlowTests;

// The historical notice/access and held-source fixtures run first, unchanged.
// All identities and approvals here are newly generated, disposable fixtures.
// Intake, independent reviews, MFA, CAS, readback, audit and publication are
// the real server paths. Never treat this as legal disposition or live data.
internal static class ProfileRectificationFlowFixture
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
        static byte[] Key(Guid id)=>id.ToByteArray(true);
        static string Hex(byte[] bytes)=>Convert.ToHexString(bytes);
        var t=Convert.FromHexString(new string('1',32));
        static byte[][] FixtureIds(string name)
        {
            var values=(Environment.GetEnvironmentVariable(name)??"").Split(':');
            if(values.Length!=4||values.Any(v=>v.Length!=32||!v.All(Uri.IsHexDigit))||
               values.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=4)
                throw new InvalidOperationException("Four independent synthetic fixture identifiers required.");
            var ids=values.Select(Convert.FromHexString).ToArray();
            if(ids.Any(v=>new Guid(v,true)==Guid.Empty))throw new InvalidOperationException("Invalid synthetic identifier.");
            return ids;
        }
        var accounts=FixtureIds("C06_RECT_ACCOUNTS");var members=FixtureIds("C06_RECT_MEMBERS");
        var rectKeys=Enumerable.Range(0,4).Select(_=>RandomNumberGenerator.GetBytes(32)).ToArray();
        const string rectFlag="CRECISOL_C06_PRIVACY_PROFILE_RECTIFICATION_LAB_ENABLED";
        const string resolverHttp="CRECISOL_C06_PRIVACY_RECTIFICATION_RESOLVER_HTTP_LAB_ENABLED";
        const string receiptHttp="CRECISOL_C06_PRIVACY_RECTIFICATION_RECEIPT_HTTP_LAB_ENABLED";
        var factorIds=Enumerable.Range(0,4).Select(_=>Key(Guid.NewGuid())).ToArray();
        var seeds=Enumerable.Range(0,4).Select(_=>TotpSha1Verifier.GenerateSeed()).ToArray();
        var tokens=Enumerable.Range(0,4).Select(_=>Hex(RandomNumberGenerator.GetBytes(32))).ToArray();
        var tokenKey=RandomNumberGenerator.GetBytes(32);var encryption=RandomNumberGenerator.GetBytes(32);
        var login=RandomNumberGenerator.GetBytes(32);var mailbox=RandomNumberGenerator.GetBytes(32);
        var ct=CancellationToken.None;int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 RECTIFICATION FLOW FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 RECTIFICATION FLOW "+label);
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
            for(int i=0;i<4;i++)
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
            var crypto=new OperationalIdentityCrypto(new Argon2idPasswordHasher(PasswordHashingPolicy.Default,
                new KnownCompromisedPasswordScreen()));
            using var keySet=new C06ProfileRectificationKeys(1,rectKeys[0],1,rectKeys[1],rectKeys[2],rectKeys[3]);
            using var flow=new MySqlOperationalIdentityFlow(runtime.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,keySet);
            using var rollbackFlow=new MySqlOperationalIdentityFlow(rollback.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,keySet);
            using var intakeFlow=new MySqlOperationalIdentityFlow(intake.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox);
            Task<OperationalIdentityResult> Call(string op,Dictionary<string,string> f,int who=2,string host="delegation-a.example.test",
                MySqlOperationalIdentityFlow? target=null)=>
                (target??flow).ExecuteAsync(new(host,"::ffff:127.0.0.9",op,f,tokens[who]),ct);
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
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_REQUESTS_LAB_ENABLED","true");
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED","true");
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED","true");
            Environment.SetEnvironmentVariable(rectFlag,"true");
            Environment.SetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED","true");
            var profile=new Dictionary<string,string>(StringComparer.Ordinal)
                {["displayName"]="Synthetic Original",["language"]="es-HN",["timeZone"]="America/Tegucigalpa"};
            Check((await Call("profile/save",profile,3)).Allowed,"actual subject profile saved");
            var pixels=Enumerable.Repeat((byte)127,64*64*4).ToArray();
            Check((await Call("profile/photo-upload",new(StringComparer.Ordinal){["pixels"]=Convert.ToBase64String(pixels)},3)).Allowed,
                "actual subject photograph saved");
            CryptographicOperations.ZeroMemory(pixels);
            var intakeFields=new Dictionary<string,string>(StringComparer.Ordinal)
                {["requestKey"]=Guid.NewGuid().ToString("D"),["right"]="rectify",["category"]="profile",["reason"]="Synthetic name correction"};
            var intakePrepared=await Call("privacy/requests/prepare",intakeFields,3,target:intakeFlow);
            Check(intakePrepared.Allowed&&intakePrepared.Value is C06PrivacyPreparation,"rectification genuine intake prepare");
            var received=await Call("privacy/requests/confirm",Confirm(intakeFields,(C06PrivacyPreparation)intakePrepared.Value!,Code(3)),3,target:intakeFlow);
            Check(received.Allowed&&received.Value is C06PrivacyReceipt,"rectification genuine intake MFA");
            var request=((C06PrivacyReceipt)received.Value!).RequestId;var q=Key(request);
            var policy=Key(Guid.NewGuid());var policyRef=Key(Guid.NewGuid());
            var policyRev=1L+Convert.ToInt64(await Scalar("""
                SELECT COALESCE(MAX(revision),0) FROM c06_privacy_review_policy
                WHERE tenant_id=@t AND right_code='rectify' AND category_code='profile'
                """,("t",t)));
            Check(await Exec("""
                INSERT INTO c06_privacy_review_policy
                (tenant_id,policy_id,revision,right_code,category_code,approval_ref,purpose_rule_ref,legal_basis_rule_ref,
                 retention_rule_ref,valid_from_utc,valid_until_utc)
                VALUES(@t,@id,@rev,'rectify','profile',@ref,@ref,@ref,@ref,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 20 MINUTE)
                """,("t",t),("id",policy),("rev",policyRev),("ref",policyRef))==1,"rectification synthetic independent policy");
            async Task<byte[]> AppendBasis(long revision)
            {
                var basisId=Key(Guid.NewGuid());
                Check(await Exec("""
                    INSERT INTO c06_privacy_review_basis
                    (tenant_id,request_id,basis_id,revision,policy_id,policy_revision,identity_ref,purpose_ref,legal_ref,
                     retention_ref,hold_ref,verification_ref,applicability,retention_state,retain_until_utc,hold_state,evaluated_at_utc)
                    VALUES(@t,@q,@id,@rev,@policy,@pr,@ref,@ref,@ref,@ref,@ref,@ref,1,1,NULL,1,UTC_TIMESTAMP(6))
                    """,("t",t),("q",q),("id",basisId),("rev",revision),("policy",policy),("pr",policyRev),
                    ("ref",Key(Guid.NewGuid())))==1,"rectification independent basis revision "+revision);
                return basisId;
            }
            var basis=await AppendBasis(1);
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
                    """,("t",t),("q",q),("id",Key(Guid.NewGuid())),("ref",Key(Guid.NewGuid())),
                    ("assess",reviewer==0?1:0),("attest",reviewer==1?1:0),("a",accounts[reviewer]),("m",members[reviewer]))==1,
                    "rectification independent reviewer authority");
            }
            var review=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["requestId"]=request.ToString("D"),["command"]="assess",["expectedRevision"]="0",
                ["policyRevision"]=policyRev.ToString(CultureInfo.InvariantCulture),["basisRevision"]="1",
                ["authorityRevision"]="1",["outcome"]="further-review"
            };
            var assessProof=await Prepare("privacy/review/prepare",review,0);
            var assessed=await Call("privacy/review/confirm",Confirm(review,assessProof,Code(0)),0);
            Check(assessed.Allowed&&assessed.Value is C06PrivacyReviewReceipt {Revision:1,Outcome:C06PrivacyReviewOutcome.FurtherReview},
                "rectification genuine assessment MFA");
            var attest=Change(Change(review,"command","attest"),"expectedRevision","1");
            var attestProof=await Prepare("privacy/review/prepare",attest,1);
            var attested=await Call("privacy/review/confirm",Confirm(attest,attestProof,Code(1)),1);
            Check(attested.Allowed&&attested.Value is C06PrivacyReviewReceipt {Revision:2,Outcome:C06PrivacyReviewOutcome.FurtherReview},
                "rectification independent attestation MFA");
            var attestation=Key(((C06PrivacyReviewReceipt)attested.Value!).EventId);
            var handler=C06ProfileRectificationPolicy.Handler;
            var plan=Guid.NewGuid();var targetId=Guid.NewGuid();var verified=Guid.NewGuid();
            var approved=Guid.NewGuid();var replacement=Guid.NewGuid();
            Check(await Exec("""
                INSERT INTO c06_privacy_resolution_target
                (tenant_id,request_id,target_id,revision,subject_account_id,handler_id,handler_revision,
                 verification_ref,protected_records_excluded,verified_at_utc)
                VALUES(@t,@q,@id,1,@subject,@handler,1,@ref,1,UTC_TIMESTAMP(6))
                """,("t",t),("q",q),("id",Key(targetId)),("subject",accounts[3]),("handler",Key(handler.Id)),("ref",Key(verified)))==1,
                "rectification exact independently verified target");
            Check(await Exec("""
                INSERT INTO c06_privacy_resolution_plan
                (tenant_id,request_id,plan_id,revision,attestation_id,attestation_revision,policy_id,policy_revision,
                 basis_id,basis_revision,response_template_id,response_template_revision,handler_id,handler_revision,target_id,target_revision,
                 effect_code,approval_ref,protected_records_excluded,valid_from_utc,valid_until_utc)
                VALUES(@t,@q,@id,1,@att,2,@policy,@pr,@basis,1,@template,1,@handler,1,@target,1,3,@ref,1,
                 UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE)
                """,("t",t),("q",q),("id",Key(plan)),("att",attestation),("policy",policy),("pr",policyRev),
                ("basis",basis),("template",Key(Guid.NewGuid())),("handler",Key(handler.Id)),("target",Key(targetId)),("ref",Key(approved)))==1,
                "rectification independently approved plan");
            Check(await Exec("""
                INSERT INTO c06_privacy_resolution_recipient
                (tenant_id,request_id,recipient_id,revision,subject_account_id,verification_ref,valid_from_utc,valid_until_utc)
                VALUES(@t,@q,@id,1,@subject,@ref,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 15 MINUTE)
                """,("t",t),("q",q),("id",Key(Guid.NewGuid())),("subject",accounts[3]),("ref",Key(Guid.NewGuid())))==1,
                "rectification exact recipient");
            Check(await Exec("""
                INSERT INTO c06_privacy_resolution_authority
                (tenant_id,request_id,authority_id,revision,resolver_account_id,resolver_membership_id,account_revision,
                 membership_revision,approval_ref,effect_code,valid_from_utc,valid_until_utc)
                SELECT @t,@q,@id,1,a.account_id,m.membership_id,a.security_revision,m.approval_revision,
                 @ref,3,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 5 MINUTE
                FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id
                WHERE a.account_id=@a AND m.tenant_id=@t AND m.membership_id=@m
                """,("t",t),("q",q),("id",Key(Guid.NewGuid())),("ref",Key(Guid.NewGuid())),("a",accounts[2]),("m",members[2]))==1,
                "rectification independent resolution authority");

            byte[] previousCipher,previousPhoto;DateTime previousTime;int previousState;
            await using(var cmd=new MySqlCommand("""
                SELECT protected_profile,photo_png,updated_at_utc,photo_state
                FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a
                """,db))
            {
                cmd.Parameters.AddWithValue("@t",t);cmd.Parameters.AddWithValue("@a",accounts[3]);
                await using var reader=await cmd.ExecuteReaderAsync(ct);
                Check(await reader.ReadAsync(ct),"rectification original profile source");
                previousCipher=(byte[])reader.GetValue(0);previousPhoto=(byte[])reader.GetValue(1);
                previousTime=reader.GetDateTime(2);previousState=Convert.ToInt32(reader.GetValue(3));
            }
            Check(previousState==2&&previousPhoto.Length>0,"rectification original photo present");
            var scope=new C06PrivacyReviewScope(TenantId.From(new Guid(t,true)),TenantActorId.From(new Guid(accounts[3],true)),request,"rectify","profile");
            var binding=new C06ProfileRectificationBinding(scope,new(plan,1),new(targetId,1),handler,approved,verified,replacement,
                new DateTimeOffset(DateTime.SpecifyKind(previousTime,DateTimeKind.Utc)),previousState);
            const string corrected="Synthetic Corrected";
            var envelope=C06ProfileRectificationReplacementEnvelope.Seal(rectKeys[1],1,binding,corrected)
                ??throw new InvalidOperationException("Synthetic replacement denied.");
            var commitment=C06ProfileRectificationCommitment.Compute(rectKeys[0],binding,previousCipher,previousPhoto,envelope)
                ??throw new InvalidOperationException("Synthetic source commitment denied.");
            try
            {
                Check(await Exec("""
                    INSERT INTO c06_privacy_profile_rectification_source
                    (tenant_id,request_id,plan_revision,plan_id,target_revision,target_id,subject_account_id,
                     plan_approval_ref,target_verification_ref,replacement_evidence_id,profile_updated_at_utc,photo_state,
                     commitment_key_version,source_commitment,recorded_at_utc)
                    VALUES(@t,@q,1,@plan,1,@target,@a,@approval,@verified,@replacement,@time,@photo,1,@commitment,UTC_TIMESTAMP(6))
                    """,("t",t),("q",q),("plan",Key(plan)),("target",Key(targetId)),("a",accounts[3]),
                    ("approval",Key(approved)),("verified",Key(verified)),("replacement",Key(replacement)),
                    ("time",previousTime),("photo",previousState),("commitment",commitment))==1,"rectification exact source staged");
                Check(await Exec("""
                    INSERT INTO c06_privacy_profile_rectification_replacement
                    (tenant_id,request_id,plan_revision,replacement_evidence_id,encryption_key_version,replacement_envelope,recorded_at_utc)
                    VALUES(@t,@q,1,@replacement,1,@envelope,UTC_TIMESTAMP(6))
                    """,("t",t),("q",q),("replacement",Key(replacement)),("envelope",envelope))==1,"rectification authenticated replacement staged");
                const string prepare="privacy/profile-rectification/prepare",confirm="privacy/profile-rectification/confirm";
                var fields=new Dictionary<string,string>(StringComparer.Ordinal)
                    {["requestId"]=request.ToString("D"),["expectedRevision"]="0",["planRevision"]="1",
                     ["recipientRevision"]="1",["authorityRevision"]="1",["attestationRevision"]="2"};
                async Task<long> Events()=>Convert.ToInt64(await Scalar(
                    "SELECT COUNT(*) FROM c06_privacy_notice_event WHERE tenant_id=@t AND request_id=@q",("t",t),("q",q)));
                async Task<long> Executions()=>Convert.ToInt64(await Scalar(
                    "SELECT COUNT(*) FROM c06_privacy_profile_rectification_execution WHERE tenant_id=@t AND request_id=@q",("t",t),("q",q)));
                async Task<long> Consumed()=>Convert.ToInt64(await Scalar(
                    "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE tenant_id=@t AND request_id=@q AND consumed_at_utc IS NOT NULL",("t",t),("q",q)));
                async Task<long> Effects()=>Convert.ToInt64(await Scalar("""
                    SELECT COUNT(*) FROM c05_identity_audit WHERE tenant_id=@t AND subject_account_id=@a
                      AND action_code='privacy/profile-rectification/effect' AND outcome_code=1
                    """,("t",t),("a",accounts[3])));
                Task<object?> Counter()=>Scalar("SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f",
                    ("a",accounts[2]),("f",factorIds[2]));
                Task<object?> ProfileHash()=>Scalar("""
                    SELECT SHA2(CONCAT(HEX(protected_profile),':',photo_state,':',HEX(photo_png),':',updated_at_utc),256)
                    FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a
                    """,("t",t),("a",accounts[3]));
                var counter=await Counter();var before=await ProfileHash();
                async Task Unchanged(string label)=>Check(await Events()==0&&await Executions()==0&&await Consumed()==0&&await Effects()==0
                    &&Equals(counter,await Counter())&&Equals(before,await ProfileHash()),label);
                await Deny(prepare,fields,"rectification subject cannot resolve",3);
                await Deny(prepare,fields,"rectification reviewer cannot resolve",0);
                await Deny(prepare,fields,"rectification cross-tenant denied",2,"delegation-b.example.test");
                await Deny("privacy/profile-access/prepare",fields,"rectification authority cannot disclose",2);
                const string receiptRead="privacy/profile-rectification/read";
                var readFields=new Dictionary<string,string>(StringComparer.Ordinal){["requestId"]=request.ToString("D")};
                await Deny(receiptRead,readFields,"rectification receipt unavailable before effect",3);
                const string catalogOp="privacy/profile-rectification/catalog",inspectOp="privacy/profile-rectification/inspect";
                var catalogFields=new Dictionary<string,string>(StringComparer.Ordinal){["cursor"]="start"};
                Environment.SetEnvironmentVariable(resolverHttp,null);
                Environment.SetEnvironmentVariable(receiptHttp,null);
                await using(var disabledWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
                {
                    using var response=await disabledWire.Send(inspectOp,readFields,tokens[2]);
                    Check(response.StatusCode==HttpStatusCode.NotFound,"rectification HTTP resolver default off");
                }
                Environment.SetEnvironmentVariable(resolverHttp,"true");
                await using var wire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
                async Task WireDeny(string operation,Dictionary<string,string> input,HttpStatusCode expected,string label,
                    int? who=2,string host="delegation-a.example.test",bool browser=false,bool csrf=true)
                {
                    using var response=await wire.Send(operation,input,who is int actorIndex?tokens[actorIndex]:null,host,browser:browser,csrf:csrf);
                    Check(response.StatusCode==expected&&string.IsNullOrEmpty(await response.Content.ReadAsStringAsync(ct)),label);
                }
                using(var response=await wire.Send(receiptRead,readFields,tokens[3]))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"rectification resolver flag cannot register subject receipt");
                await WireDeny(inspectOp,readFields,HttpStatusCode.Unauthorized,"rectification HTTP anonymous denied",null);
                await WireDeny(inspectOp,readFields,HttpStatusCode.Unauthorized,"rectification HTTP subject denied",3);
                await WireDeny(inspectOp,readFields,HttpStatusCode.Unauthorized,"rectification HTTP reviewer denied",0);
                await WireDeny(inspectOp,readFields,HttpStatusCode.Unauthorized,"rectification HTTP foreign tenant denied",2,"delegation-b.example.test");
                await WireDeny(inspectOp,readFields,HttpStatusCode.BadRequest,"rectification HTTP CSRF required",browser:true,csrf:false);
                await WireDeny(inspectOp,Change(readFields,"subjectAccountId",Guid.NewGuid().ToString("D")),HttpStatusCode.BadRequest,
                    "rectification HTTP rejects client subject");
                using(var response=await wire.Send(catalogOp,catalogFields,tokens[2],browser:true))
                {
                    Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                        "rectification HTTP exact authorized catalog");
                    using var pageJson=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    var page=pageJson.RootElement;
                    Check(page.GetProperty("items").GetArrayLength()==1&&page.GetProperty("items")[0].GetProperty("requestId").GetGuid()==request&&
                        page.GetProperty("nextCursor").ValueKind==JsonValueKind.Null,"rectification HTTP catalog exact one eligible item");
                }
                using(var response=await wire.Send(inspectOp,readFields,tokens[2],browser:true))
                {
                    Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                        "rectification HTTP exact inspection");
                    using var itemJson=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    var item=itemJson.RootElement;
                    Check(item.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{
                        "requestId","right","category","submittedAtUtc","expectedRevision","planRevision","recipientRevision","authorityRevision",
                        "attestationRevision","outcome","disposition"})&&item.GetProperty("requestId").GetGuid()==request&&
                        item.GetProperty("right").GetString()=="rectify"&&item.GetProperty("category").GetString()=="profile"&&
                        item.GetProperty("disposition").GetString()=="pending","rectification HTTP inspection metadata only");
                }
                // Projection-only malformed server response oracles use current
                // authorized metadata; synthetic rows are never sent to SQL.
                var inspectionResult=await Call(inspectOp,readFields,2);
                Check(inspectionResult.Allowed&&inspectionResult.Value is C06PrivacyNoticeInspection,
                    "rectification actual inspection for projection oracles");
                var inspected=(C06PrivacyNoticeInspection)inspectionResult.Value!;
                var rows=new[]{inspected,inspected with{RequestId=Guid.NewGuid()},inspected with{RequestId=Guid.NewGuid()}};
                var syntacticCursor=Change(catalogFields,"cursor",Convert.ToBase64String(new byte[52]));
                Check(C06PrivacyProfileRectificationHttpContract.TryApply(catalogOp,syntacticCursor,
                    inspectionResult with{Value=new C06PrivacyNoticePage(rows,null)},out var projectedPage)&&projectedPage.Allowed,
                    "rectification projection accepts complete bounded page");
                Check(!C06PrivacyProfileRectificationHttpContract.TryApply(catalogOp,syntacticCursor,
                    inspectionResult with{Value=new C06PrivacyNoticePage(rows,"start")},out var loopPage)&&
                    !loopPage.Allowed&&loopPage.Value is null,"rectification projection rejects start as continuation");
                Check(!C06PrivacyProfileRectificationHttpContract.TryApply(catalogOp,syntacticCursor,
                    inspectionResult with{Value=new C06PrivacyNoticePage(new[]{inspected,inspected},null)},out var duplicatePage)&&
                    !duplicatePage.Allowed&&duplicatePage.Value is null,"rectification projection rejects duplicate requests");
                Check(Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE tenant_id=@t AND request_id=@q",("t",t),("q",q)))==0,
                    "rectification HTTP discovery issues no confirmation proof");
                await Unchanged("rectification HTTP discovery has no effect");
                C06PrivacyPreparation wireProof;
                using(var response=await wire.Send(prepare,fields,tokens[2],browser:true))
                {
                    Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                        "rectification HTTP actual preparation");
                    using var proofJson=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    var p=proofJson.RootElement;
                    Check(p.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{"challenge","expiresAtUtc"}),
                        "rectification HTTP challenge only");
                    wireProof=new(p.GetProperty("challenge").GetString()!,p.GetProperty("expiresAtUtc").GetDateTimeOffset());
                }
                await WireDeny(prepare,Change(fields,"expectedRevision","00"),HttpStatusCode.BadRequest,"rectification HTTP rejects noncanonical revision");
                await WireDeny(confirm,Confirm(fields,wireProof,"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"),HttpStatusCode.BadRequest,"rectification HTTP rejects recovery code");
                await WireDeny(confirm,Confirm(fields,wireProof,Code(2)),HttpStatusCode.BadRequest,"rectification HTTP confirm requires CSRF",browser:true,csrf:false);
                var proof=await Prepare(prepare,fields,2);
                await Unchanged("rectification preparation has no effect");
                var step=TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow);
                var valid=Enumerable.Range(-2,5).Select(offset=>TotpSha1Verifier.ComputeCode(seeds[2],step+offset)).ToHashSet();
                var wrong=Enumerable.Range(0,100).Select(n=>n.ToString("D6",CultureInfo.InvariantCulture)).First(n=>!valid.Contains(n));
                await Deny(confirm,Confirm(fields,proof,wrong),"rectification invalid TOTP denied",2);
                await Unchanged("rectification invalid TOTP preserves all state");
                // An ordinary denial is not evidence of a failure after CAS.
                // This principal differs only in its final publication INSERT.
                bool publicationDenied=false;
                try{await Call(confirm,Confirm(fields,wireProof,Code(2)),2,target:rollbackFlow);}
                catch(MySqlException ex) when(ex.Number==1142&&
                    ex.Message.Contains("INSERT command denied",StringComparison.OrdinalIgnoreCase)&&
                    ex.Message.Contains("c06_privacy_notice_event",StringComparison.Ordinal))
                {publicationDenied=true;}
                Check(publicationDenied,"rectification exact final publication INSERT privilege denied");
                await Unchanged("rectification late failure rolls back CAS MFA audit execution and publication");
                var command=Confirm(fields,wireProof,Code(2));
                // Both requests use the same genuine browser proof, actor,
                // exact selectors and TOTP. No retry and no synthetic success.
                Task<HttpResponseMessage> Compete()=>wire.Send(confirm,command,tokens[2],browser:true);
                var attempts=await Task.WhenAll(Compete(),Compete());
                C06ProfileRectificationPublication publication;
                try
                {
                    Check(attempts.Count(x=>x.StatusCode==HttpStatusCode.OK)==1&&
                          attempts.Count(x=>x.StatusCode==HttpStatusCode.Unauthorized)==1,
                        "rectification concurrent confirmation succeeds once");
                    var success=attempts.Single(x=>x.StatusCode==HttpStatusCode.OK);
                    var denied=attempts.Single(x=>x.StatusCode==HttpStatusCode.Unauthorized);
                    Check(success.Headers.CacheControl is {NoStore:true,Private:true}&&
                          denied.Headers.CacheControl is {NoStore:true,Private:true}&&
                          string.IsNullOrEmpty(await denied.Content.ReadAsStringAsync(ct)),
                        "rectification HTTP confirmation race cache and empty denial");
                    using var projected=JsonDocument.Parse(await success.Content.ReadAsStringAsync(ct));
                    var item=projected.RootElement;
                    Check(item.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal).SetEquals(
                        new[]{"requestId","publicationId","revision","recordedAtUtc","status","disposition","effect"})&&
                        item.GetProperty("requestId").GetGuid()==request&&
                        item.GetProperty("publicationId").GetGuid()!=Guid.Empty&&
                        item.GetProperty("publicationId").GetGuid()!=request&&
                        item.GetProperty("revision").GetString()=="1"&&
                        item.GetProperty("status").GetString()=="category-action-recorded"&&
                        item.GetProperty("effect").GetString()=="profile-rectification"&&
                        item.GetProperty("disposition").GetString()=="pending",
                        "rectification HTTP actual positive confirmation exact protected receipt");
                    publication=new(request,item.GetProperty("publicationId").GetGuid(),1,item.GetProperty("recordedAtUtc").GetDateTimeOffset());
                }
                finally{foreach(var response in attempts)response.Dispose();}
                var projectionInput=inspectionResult with{Value=publication};
                Check(C06PrivacyProfileRectificationHttpContract.TryApply(confirm,command,projectionInput,out var validProjection)&&validProjection.Allowed,
                    "rectification projection accepts exact committed receipt");
                var wrongEffect=projectionInput with{Value=new C06ProfileAccessPublication(publication.RequestId,publication.PublicationId,
                    publication.Revision,publication.RecordedAtUtc)};
                Check(!C06PrivacyProfileRectificationHttpContract.TryApply(confirm,command,wrongEffect,out var wrongProjection)&&
                    !wrongProjection.Allowed&&wrongProjection.Value is null,"rectification projection rejects typed access receipt");
                Check(!C06PrivacyProfileRectificationHttpContract.TryApply(confirm,command,
                    projectionInput with{Value=publication with{Revision=2}},out var wrongRevision)&&!wrongRevision.Allowed&&wrongRevision.Value is null,
                    "rectification projection rejects unexpected revision");
                Check(C06PrivacyProfileRectificationHttpContract.TryApply(confirm,command,
                    projectionInput with{Allowed=false},out var deniedProjection)&&!deniedProjection.Allowed&&deniedProjection.Value is null,
                    "rectification denied projection removes payload");
                await WireDeny(confirm,Confirm(fields,proof,Code(2)),HttpStatusCode.Unauthorized,"rectification HTTP competing proof replay denied",browser:true);
                Check(await Events()==1&&await Executions()==1&&await Consumed()==1&&await Effects()==1&&!Equals(counter,await Counter()),
                    "rectification exactly one committed MFA effect audit and publication");
                Check(!Equals(before,await ProfileHash()),"rectification changes protected profile");
                Check(Convert.ToInt64(await Scalar("""
                    SELECT COUNT(*) FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a AND photo_state=@state AND photo_png=@photo
                    """,("t",t),("a",accounts[3]),("state",previousState),("photo",previousPhoto)))==1,"rectification exact photo bytes preserved");
                var read=await Call("profile/read",new(StringComparer.Ordinal),3);
                Check(read.Allowed&&read.Value is not null,"rectification subject actual profile read");
                using var json=JsonDocument.Parse(JsonSerializer.Serialize(read.Value,new JsonSerializerOptions(JsonSerializerDefaults.Web)));
                Check(json.RootElement.GetProperty("displayName").GetString()==corrected&&json.RootElement.GetProperty("language").GetString()=="es-HN"&&
                    json.RootElement.GetProperty("timeZone").GetString()=="America/Tegucigalpa"&&json.RootElement.GetProperty("hasPhoto").GetBoolean(),
                    "rectification only approved name changes");
                var after=await ProfileHash();var consumedCounter=await Counter();
                await Deny(confirm,command,"rectification consumed proof replay denied",2);
                Check(await Events()==1&&await Executions()==1&&await Consumed()==1&&await Effects()==1&&Equals(after,await ProfileHash())&&
                    Equals(consumedCounter,await Counter()),"rectification replay preserves committed state");
                Environment.SetEnvironmentVariable(resolverHttp,null);
                await WireDeny(inspectOp,readFields,HttpStatusCode.NotFound,"rectification HTTP resolver deactivated after mapping");
                Environment.SetEnvironmentVariable(receiptHttp,"true");
                await using var subjectWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
                using(var response=await subjectWire.Send(inspectOp,readFields,tokens[2]))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"rectification receipt flag cannot register resolver");
                using(var response=await subjectWire.Send(receiptRead,readFields,tokens[3],browser:true))
                {
                    Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                        "rectification HTTP subject actual receipt");
                    using var receiptJson=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    var r=receiptJson.RootElement;
                    Check(r.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal).SetEquals(
                        new[]{"requestId","publicationId","revision","recordedAtUtc","status","disposition","effect"})&&
                        r.GetProperty("requestId").GetGuid()==request&&r.GetProperty("publicationId").GetGuid()==publication.PublicationId&&
                        r.GetProperty("disposition").GetString()=="pending"&&r.GetProperty("effect").GetString()=="profile-rectification"&&
                        r.GetProperty("revision").GetString()=="1"&&r.GetProperty("recordedAtUtc").GetDateTimeOffset()==publication.RecordedAtUtc,
                        "rectification HTTP subject exact minimal receipt");
                }
                using(var response=await subjectWire.Send(receiptRead,readFields,tokens[2]))
                    Check(response.StatusCode==HttpStatusCode.Unauthorized,"rectification HTTP receipt resolver denied");
                using(var response=await subjectWire.Send(receiptRead,Change(readFields,"publicationId",publication.PublicationId.ToString("D")),tokens[3]))
                    Check(response.StatusCode==HttpStatusCode.BadRequest,"rectification HTTP receipt rejects extra selector");
                var discovered=await Call(receiptRead,readFields,3);
                Check(discovered.Allowed&&Equals(discovered.Value,publication),"rectification only subject discovers exact receipt");
                var exactFields=Change(readFields,"publicationId",publication.PublicationId.ToString("D"));
                var exactReceipt=await Call(receiptRead,exactFields,3);
                Check(exactReceipt.Allowed&&Equals(exactReceipt.Value,publication),"rectification exact explicit receipt");
                await Deny(receiptRead,readFields,"rectification resolver cannot read subject receipt",2);
                await Deny(receiptRead,readFields,"rectification same tenant reviewer cannot read receipt",0);
                await Deny(receiptRead,readFields,"rectification receipt cross tenant denied",3,"delegation-b.example.test");
                await Deny(receiptRead,Change(readFields,"requestId",Guid.NewGuid().ToString("D")),"rectification invented request denied",3);
                await Deny(receiptRead,Change(readFields,"publicationId","invalid"),"rectification malformed explicit receipt cannot fall back",3);
                await Deny(receiptRead,Change(readFields,"publicationId",Guid.NewGuid().ToString("D")),"rectification unrelated explicit receipt denied",3);
                await Deny(receiptRead,Change(readFields,"subjectAccountId",new Guid(accounts[3],true).ToString("D")),"rectification untrusted subject selector denied",3);
                await Deny("privacy/notice/read",readFields,"ordinary notice cannot return rectification receipt",3);
                await Deny("privacy/profile-access/read",readFields,"profile access cannot return rectification receipt",3);
                Environment.SetEnvironmentVariable(rectFlag,null);
                await Deny(receiptRead,readFields,"rectification receipt disabled by default",3);
                Environment.SetEnvironmentVariable(rectFlag,"true");
                using(var unconfigured=new MySqlOperationalIdentityFlow(runtime.ConnectionString,tokenKey,encryption,login,
                    crypto,new OperationalPasskeyCrypto(),mailbox))
                    Check(!(await Call(receiptRead,readFields,3,target:unconfigured)).Allowed,"rectification receipt without keys denied");
                Check(await Exec("""
                    UPDATE c06_privacy_resolution_recipient SET withdrawn_at_utc=UTC_TIMESTAMP(6)
                    WHERE tenant_id=@t AND request_id=@q AND revision=1 AND withdrawn_at_utc IS NULL
                    """,("t",t),("q",q))==1,"rectification verified recipient withdrawn");
                await Deny(receiptRead,readFields,"rectification withdrawn recipient denied",3);
                await Deny(receiptRead,exactFields,"rectification withdrawn explicit receipt denied",3);
                using(var response=await subjectWire.Send(receiptRead,readFields,tokens[3]))
                    Check(response.StatusCode==HttpStatusCode.Unauthorized,"rectification HTTP withdrawn recipient denied");
                Environment.SetEnvironmentVariable(receiptHttp,null);
                using(var response=await subjectWire.Send(receiptRead,readFields,tokens[3]))
                    Check(response.StatusCode==HttpStatusCode.NotFound,"rectification HTTP receipt deactivated after mapping");
                Check(await Events()==1&&await Executions()==1&&await Consumed()==1&&await Effects()==1&&
                    Equals(after,await ProfileHash())&&Equals(consumedCounter,await Counter()),
                    "rectification receipt queries preserve effect proof and profile");
                Check(Convert.ToInt64(await Scalar("""
                    SELECT COUNT(*) FROM c06_privacy_request WHERE tenant_id=@t AND request_id=@q AND disposition_state='pending'
                    """,("t",t),("q",q)))==1,"rectification is not final legal disposition");
                Console.WriteLine($"PASS C06-11 RECTIFICATION FLOW MYSQL checks={checks}; actual isolated MFA and category effect");
            }
            finally
            {
                foreach(var bytes in new[]{previousCipher,previousPhoto,envelope,commitment})CryptographicOperations.ZeroMemory(bytes);
            }
        }
        finally
        {
            foreach(var flag in new[]{rectFlag,resolverHttp,receiptHttp,"CRECISOL_C06_PRIVACY_REQUESTS_LAB_ENABLED","CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED","CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED","CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED"})
                Environment.SetEnvironmentVariable(flag,null);
            foreach(var value in seeds.Concat(rectKeys).Concat(new[]{tokenKey,encryption,login,mailbox}))CryptographicOperations.ZeroMemory(value);
        }
    }
}
