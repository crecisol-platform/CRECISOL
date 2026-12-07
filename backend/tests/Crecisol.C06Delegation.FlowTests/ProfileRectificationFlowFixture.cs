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
    internal static async Task Run(bool photoMinimization=false,bool photoRestriction=false,bool identityAccess=false)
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
        if((photoMinimization?1:0)+(photoRestriction?1:0)+(identityAccess?1:0)>1)throw new InvalidOperationException("One fixture effect required.");
        var rectFlag=identityAccess?"CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_ACCESS_LAB_ENABLED":photoRestriction?"CRECISOL_C06_PRIVACY_PROFILE_PHOTO_RESTRICTION_LAB_ENABLED":photoMinimization?"CRECISOL_C06_PRIVACY_PROFILE_PHOTO_MINIMIZATION_LAB_ENABLED":"CRECISOL_C06_PRIVACY_PROFILE_RECTIFICATION_LAB_ENABLED";
        var right=identityAccess?"access":photoRestriction?"object":photoMinimization?"erase":"rectify";var effectCode=identityAccess?2:photoRestriction?5:photoMinimization?4:3;
        var category=identityAccess?"identity":"profile";
        var resolverHttp=identityAccess?"CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_RESOLVER_HTTP_LAB_ENABLED":photoRestriction?"CRECISOL_C06_PRIVACY_PHOTO_RESTRICTION_RESOLVER_HTTP_LAB_ENABLED":photoMinimization?"CRECISOL_C06_PRIVACY_PHOTO_MINIMIZATION_RESOLVER_HTTP_LAB_ENABLED":"CRECISOL_C06_PRIVACY_RECTIFICATION_RESOLVER_HTTP_LAB_ENABLED";
        var receiptHttp=identityAccess?"CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_READ_HTTP_LAB_ENABLED":photoRestriction?"CRECISOL_C06_PRIVACY_PHOTO_RESTRICTION_RECEIPT_HTTP_LAB_ENABLED":photoMinimization?"CRECISOL_C06_PRIVACY_PHOTO_MINIMIZATION_RECEIPT_HTTP_LAB_ENABLED":"CRECISOL_C06_PRIVACY_RECTIFICATION_RECEIPT_HTTP_LAB_ENABLED";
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
            using var keySet=photoMinimization||photoRestriction?null:new C06ProfileRectificationKeys(1,rectKeys[0],1,rectKeys[1],rectKeys[2],rectKeys[3]);
            using var photoKeys=photoMinimization?new C06ProfilePhotoMinimizationKeys(1,rectKeys[0],rectKeys[2],rectKeys[3]):null;
            using var restrictionKeys=photoRestriction?new C06ProfilePhotoRestrictionKeys(1,rectKeys[0],rectKeys[2],rectKeys[3]):null;
            using var flow=photoRestriction
                ?MySqlOperationalIdentityFlow.CreatePhotoRestrictionLab(runtime.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,restrictionKeys!)
                :photoMinimization
                ?MySqlOperationalIdentityFlow.CreatePhotoMinimizationLab(runtime.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,photoKeys!)
                :new MySqlOperationalIdentityFlow(runtime.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,keySet!);
            using var rollbackFlow=photoRestriction
                ?MySqlOperationalIdentityFlow.CreatePhotoRestrictionLab(rollback.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,restrictionKeys!)
                :photoMinimization
                ?MySqlOperationalIdentityFlow.CreatePhotoMinimizationLab(rollback.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,photoKeys!)
                :new MySqlOperationalIdentityFlow(rollback.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,keySet!);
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
            if(!identityAccess)
            {
                Check((await Call("profile/save",profile,3)).Allowed,"actual subject profile saved");
                var pixels=Enumerable.Repeat((byte)127,64*64*4).ToArray();
                Check((await Call("profile/photo-upload",new(StringComparer.Ordinal){["pixels"]=Convert.ToBase64String(pixels)},3)).Allowed,
                    "actual subject photograph saved");
                CryptographicOperations.ZeroMemory(pixels);
            }
            var intakeFields=new Dictionary<string,string>(StringComparer.Ordinal)
                {["requestKey"]=Guid.NewGuid().ToString("D"),["right"]=right,["category"]=category,["reason"]=identityAccess?"Synthetic own membership access":photoRestriction?"Synthetic optional photo processing objection":photoMinimization?"Synthetic optional photo removal":"Synthetic name correction"};
            var intakePrepared=await Call("privacy/requests/prepare",intakeFields,3,target:intakeFlow);
            Check(intakePrepared.Allowed&&intakePrepared.Value is C06PrivacyPreparation,"rectification genuine intake prepare");
            var received=await Call("privacy/requests/confirm",Confirm(intakeFields,(C06PrivacyPreparation)intakePrepared.Value!,Code(3)),3,target:intakeFlow);
            Check(received.Allowed&&received.Value is C06PrivacyReceipt,"rectification genuine intake MFA");
            var request=((C06PrivacyReceipt)received.Value!).RequestId;var q=Key(request);
            var policy=Key(Guid.NewGuid());var policyRef=Key(Guid.NewGuid());
            var policyRev=1L+Convert.ToInt64(await Scalar("""
                SELECT COALESCE(MAX(revision),0) FROM c06_privacy_review_policy
                WHERE tenant_id=@t AND right_code=@right AND category_code=@category
                """,("t",t),("right",right),("category",category)));
            Check(await Exec("""
                INSERT INTO c06_privacy_review_policy
                (tenant_id,policy_id,revision,right_code,category_code,approval_ref,purpose_rule_ref,legal_basis_rule_ref,
                 retention_rule_ref,valid_from_utc,valid_until_utc)
                VALUES(@t,@id,@rev,@right,@category,@ref,@ref,@ref,@ref,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 20 MINUTE)
                """,("t",t),("id",policy),("rev",policyRev),("ref",policyRef),("right",right),("category",category))==1,"rectification synthetic independent policy");
            var restrictionPurpose=Guid.NewGuid();
            async Task<byte[]> AppendBasis(long revision)
            {
                var basisId=Key(Guid.NewGuid());var basisRef=Key(Guid.NewGuid());
                Check(await Exec("""
                    INSERT INTO c06_privacy_review_basis
                    (tenant_id,request_id,basis_id,revision,policy_id,policy_revision,identity_ref,purpose_ref,legal_ref,
                     retention_ref,hold_ref,verification_ref,applicability,retention_state,retain_until_utc,hold_state,evaluated_at_utc)
                    VALUES(@t,@q,@id,@rev,@policy,@pr,@ref,@purpose,@ref,@ref,@ref,@ref,1,@retention,NULL,@hold,UTC_TIMESTAMP(6))
                    """,("t",t),("q",q),("id",basisId),("rev",revision),("policy",policy),("pr",policyRev),
                    ("ref",basisRef),("purpose",photoRestriction?Key(restrictionPurpose):basisRef),("retention",photoRestriction?3:1),("hold",photoRestriction?2:1))==1,"rectification independent basis revision "+revision);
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
            var handler=identityAccess?new C06PrivacyVersionRef(Guid.Parse("7f060011-b101-4000-8000-000000000001"),1):photoRestriction?C06ProfilePhotoRestrictionPolicy.Handler:photoMinimization?C06ProfilePhotoMinimizationPolicy.Handler:C06ProfileRectificationPolicy.Handler;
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
                VALUES(@t,@q,@id,1,@att,2,@policy,@pr,@basis,1,@template,1,@handler,1,@target,1,@effect,@ref,1,
                 UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE)
                """,("t",t),("q",q),("id",Key(plan)),("att",attestation),("policy",policy),("pr",policyRev),
                ("basis",basis),("template",Key(Guid.NewGuid())),("handler",Key(handler.Id)),("target",Key(targetId)),("ref",Key(approved)),("effect",effectCode))==1,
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
                 @ref,@effect,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 5 MINUTE
                FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id
                WHERE a.account_id=@a AND m.tenant_id=@t AND m.membership_id=@m
                """,("t",t),("q",q),("id",Key(Guid.NewGuid())),("ref",Key(Guid.NewGuid())),("a",accounts[2]),("m",members[2]),("effect",effectCode))==1,
                "rectification independent resolution authority");

            if(identityAccess)
            {
                // Independently encode current, exact synthetic own data.
                byte[] membershipCommitment;string expectedRole;int expectedKind;long accountRevision,membershipRevision;
                DateTimeOffset[] dates;
                await using(var cmd=new MySqlCommand("""
                    SELECT a.security_revision,m.approval_revision,m.role_code,m.profile_kind,
                      m.granted_at_utc,m.expires_at_utc,m.changed_at_utc,a.created_at_utc,a.mailbox_verified_at_utc
                    FROM c05_identity_account a JOIN c05_identity_membership m ON m.account_id=a.account_id
                    WHERE a.account_id=@a AND m.tenant_id=@t AND m.membership_id=@m
                    """,db))
                {
                    cmd.Parameters.AddWithValue("@a",accounts[3]);cmd.Parameters.AddWithValue("@t",t);
                    cmd.Parameters.AddWithValue("@m",members[3]);
                    await using var row=await cmd.ExecuteReaderAsync(ct);
                    Check(await row.ReadAsync(ct),"identity membership exact source");
                    accountRevision=row.GetInt64(0);membershipRevision=row.GetInt64(1);
                    expectedRole=row.GetString(2);expectedKind=Convert.ToInt32(row.GetValue(3));
                    dates=Enumerable.Range(4,5).Select(i=>new DateTimeOffset(DateTime.SpecifyKind(row.GetDateTime(i),DateTimeKind.Utc))).ToArray();
                    using var buffer=new MemoryStream();using var writer=new BinaryWriter(buffer,Encoding.UTF8,true);
                    writer.Write("CRECISOL/C06/identity-membership-access/v1");
                    foreach(var id in new[]{Key(handler.Id),t,accounts[3],q,Key(targetId)})writer.Write(id);
                    writer.Write(1L);writer.Write(Key(verified));writer.Write(members[3]);writer.Write(accountRevision);
                    writer.Write(membershipRevision);writer.Write(1L);writer.Write(expectedRole);writer.Write(expectedKind);
                    foreach(var date in dates)writer.Write(date.UtcTicks);
                    writer.Flush();var payload=buffer.ToArray();
                    try{membershipCommitment=HMACSHA256.HashData(tokenKey,payload);}
                    finally{CryptographicOperations.ZeroMemory(payload);if(buffer.TryGetBuffer(out var segment))CryptographicOperations.ZeroMemory(segment.AsSpan());}
                    Check(!await row.ReadAsync(ct),"identity membership single source");
                }
                try
                {
                    Check(await Exec("""
                        INSERT INTO c06_privacy_identity_member_target(tenant_id,request_id,target_revision,target_id,
                         subject_account_id,membership_id,verification_ref,account_revision,membership_revision,key_version,
                         identity_commitment,recorded_at_utc)
                        VALUES(@t,@q,1,@target,@subject,@member,@verification,@ar,@mr,1,@commitment,UTC_TIMESTAMP(6))
                        """,("t",t),("q",q),("target",Key(targetId)),("subject",accounts[3]),("member",members[3]),
                        ("verification",Key(verified)),("ar",accountRevision),("mr",membershipRevision),("commitment",membershipCommitment))==1,
                        "identity membership independently authenticated source");
                }
                finally{CryptographicOperations.ZeroMemory(membershipCommitment);}
                const string prefix="privacy/identity-membership-access/";
                var own=new Dictionary<string,string>{{"requestId",request.ToString("D")}};
                var fields=new Dictionary<string,string>(own){{"expectedRevision","0"},{"planRevision","1"},
                    {"recipientRevision","1"},{"authorityRevision","1"},{"attestationRevision","2"}};
                Environment.SetEnvironmentVariable(rectFlag,null);
                await Deny(prefix+"prepare",fields,"identity membership default off");
                Environment.SetEnvironmentVariable(rectFlag,"true");
                Environment.SetEnvironmentVariable(resolverHttp,null);
                Environment.SetEnvironmentVariable(receiptHttp,null);
                await using(var defaultWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
                {
                    using var deniedRoute=await defaultWire.Send(prefix+"read",own,tokens[3]);
                    Check(deniedRoute.StatusCode==HttpStatusCode.NotFound,"identity membership HTTP default off");
                }
                Environment.SetEnvironmentVariable(resolverHttp,"true");
                await using(var resolverOnlyWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
                {
                    using var deniedRead=await resolverOnlyWire.Send(prefix+"read",own,tokens[3]);
                    Check(deniedRead.StatusCode==HttpStatusCode.NotFound,"identity membership resolver flag cannot map read");
                }
                Environment.SetEnvironmentVariable(resolverHttp,null);
                Environment.SetEnvironmentVariable(receiptHttp,"true");
                await using(var subjectOnlyWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
                {
                    using var deniedPrepare=await subjectOnlyWire.Send(prefix+"prepare",fields,tokens[2]);
                    Check(deniedPrepare.StatusCode==HttpStatusCode.NotFound,"identity membership read flag cannot map resolver");
                }
                Environment.SetEnvironmentVariable(resolverHttp,"true");
                await using var membershipWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
                async Task MembershipHttpDeny(string op,Dictionary<string,string> input,HttpStatusCode status,int? who,
                    string host="delegation-a.example.test",bool browser=false,bool csrf=true)
                {
                    using var response=await membershipWire.Send(prefix+op,input,who is int index?tokens[index]:null,host,browser:browser,csrf:csrf);
                    Check(response.StatusCode==status&&string.IsNullOrEmpty(await response.Content.ReadAsStringAsync(ct)),
                        "identity membership HTTP denial "+op+" "+status+" "+who);
                }
                await MembershipHttpDeny("read",own,HttpStatusCode.Unauthorized,3);
                await MembershipHttpDeny("read",own,HttpStatusCode.Unauthorized,null);
                await MembershipHttpDeny("read",own,HttpStatusCode.BadRequest,3,browser:true,csrf:false);
                await MembershipHttpDeny("read",Change(own,"subjectAccountId",new Guid(accounts[3],true).ToString("D")),HttpStatusCode.BadRequest,3);
                await MembershipHttpDeny("inspect",own,HttpStatusCode.Unauthorized,0);
                await MembershipHttpDeny("inspect",own,HttpStatusCode.Unauthorized,3);
                await Deny(prefix+"read",own,"identity membership no unpublished data",3);
                await Deny(prefix+"prepare",fields,"identity membership reviewer denied",0);
                await Deny(prefix+"prepare",fields,"identity membership subject cannot self publish",3);
                await Deny("privacy/profile-access/prepare",fields,"identity membership cannot use profile handler");
                await Deny("privacy/notice/prepare",fields,"identity membership cannot use notice handler");
                var catalog=await Call(prefix+"catalog",new(StringComparer.Ordinal){{"cursor","start"}});
                Check(catalog.Allowed&&catalog.Value is C06PrivacyNoticePage page&&page.Items.Count==1&&
                    page.Items[0].RequestId==request&&page.Items[0].Category=="identity","identity membership exact catalog without data");
                var inspect=await Call(prefix+"inspect",own);
                Check(inspect.Allowed&&inspect.Value is C06PrivacyNoticeInspection info&&info.Category=="identity"&&
                    info.RequestId==request,"identity membership exact inspection");
                using(var response=await membershipWire.Send(prefix+"catalog",new Dictionary<string,string>{{"cursor","start"}},tokens[2],browser:true))
                {
                    Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                        "identity membership HTTP catalog private");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    var items=json.RootElement.GetProperty("items");
                    Check(items.GetArrayLength()==1&&items[0].GetProperty("requestId").GetGuid()==request&&
                        items[0].GetProperty("category").GetString()=="identity"&&items[0].EnumerateObject().Count()==11,
                        "identity membership HTTP catalog exact minimal metadata");
                }
                using(var response=await membershipWire.Send(prefix+"inspect",own,tokens[2],browser:true))
                {
                    Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                        "identity membership HTTP inspect private");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    Check(json.RootElement.GetProperty("requestId").GetGuid()==request&&
                        json.RootElement.GetProperty("category").GetString()=="identity"&&json.RootElement.EnumerateObject().Count()==11,
                        "identity membership HTTP inspect exact minimal metadata");
                }
                Task<object?> Counter()=>Scalar("SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f",
                    ("a",accounts[2]),("f",factorIds[2]));
                async Task<long> Count(string table,string extra="")=>Convert.ToInt64(await Scalar(
                    "SELECT COUNT(*) FROM "+table+" WHERE tenant_id=@t AND request_id=@q"+extra,("t",t),("q",q)));
                var initialCounter=await Counter();
                C06PrivacyPreparation proof;
                using(var response=await membershipWire.Send(prefix+"prepare",fields,tokens[2],browser:true))
                {
                    Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                        "identity membership HTTP prepare private");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    var prepared=json.RootElement;
                    Check(prepared.EnumerateObject().Count()==2,"identity membership HTTP preparation contains proof only");
                    proof=new C06PrivacyPreparation(prepared.GetProperty("challenge").GetString()!,
                        prepared.GetProperty("expiresAtUtc").GetDateTimeOffset());
                }
                Check(await Count("c06_privacy_notice_event")==0&&Equals(initialCounter,await Counter()),"identity membership preparation no effect");
                var deniedRollback=false;
                try{var failed=await Call(prefix+"confirm",Confirm(fields,proof,Code(2)),2,target:rollbackFlow);deniedRollback=!failed.Allowed;}
                catch(MySqlException ex) when(ex.Number==1142){deniedRollback=true;}
                Check(deniedRollback&&await Count("c06_privacy_notice_event")==0&&
                    await Count("c06_privacy_notice_confirmation"," AND consumed_at_utc IS NOT NULL")==0&&
                    Equals(initialCounter,await Counter()),"identity membership rollback preserves MFA and publication");
                C06IdentityMembershipAccessPublication publication;
                using(var response=await membershipWire.Send(prefix+"confirm",Confirm(fields,proof,Code(2)),tokens[2],browser:true))
                {
                    Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                        "identity membership genuine resolver MFA receipt only");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    var receipt=json.RootElement;
                    Check(receipt.EnumerateObject().Count()==7&&receipt.GetProperty("effect").GetString()=="identity-membership-access"&&
                        receipt.GetProperty("status").GetString()=="category-action-recorded"&&receipt.GetProperty("disposition").GetString()=="pending",
                        "identity membership HTTP resolver exact receipt no data");
                    publication=new(receipt.GetProperty("requestId").GetGuid(),receipt.GetProperty("publicationId").GetGuid(),
                        long.Parse(receipt.GetProperty("revision").GetString()!,CultureInfo.InvariantCulture),
                        receipt.GetProperty("recordedAtUtc").GetDateTimeOffset());
                }
                Check(publication.RequestId==request&&publication.Revision==1&&publication.PublicationId!=Guid.Empty&&
                    await Count("c06_privacy_notice_event")==1&&await Count("c06_privacy_notice_confirmation"," AND consumed_at_utc IS NOT NULL")==1&&
                    !Equals(initialCounter,await Counter()),"identity membership atomic exact publication");
                await Deny(prefix+"confirm",Confirm(fields,proof,Code(2)),"identity membership replay denied");
                await Deny(prefix+"read",own,"identity membership resolver denied data",2);
                await Deny(prefix+"read",own,"identity membership other tenant denied",3,"delegation-b.example.test");
                await Deny(prefix+"read",own,"identity membership reviewer denied data",1);
                await Deny("privacy/profile-access/read",own,"identity membership profile read cannot disclose",3);
                await Deny("privacy/notice/read",own,"identity membership notice read cannot disclose",3);
                var result=await Call(prefix+"read",own,3);
                Check(result.Allowed&&result.Value is C06IdentityMembershipAccessProjection value&&value.Publication==publication&&
                    value.RoleCode==expectedRole&&value.ProfileKind==expectedKind&&value.GrantedAtUtc==dates[0]&&
                    value.ExpiresAtUtc==dates[1]&&value.ChangedAtUtc==dates[2]&&value.AccountCreatedAtUtc==dates[3]&&
                    value.MailboxVerifiedAtUtc==dates[4],"identity membership own exact authorized metadata");
                await MembershipHttpDeny("read",own,HttpStatusCode.Unauthorized,2);
                await MembershipHttpDeny("read",own,HttpStatusCode.Unauthorized,1);
                await MembershipHttpDeny("read",own,HttpStatusCode.Unauthorized,3,"delegation-b.example.test");
                await MembershipHttpDeny("read",Change(own,"publicationId",publication.PublicationId.ToString("D")),HttpStatusCode.BadRequest,3);
                using(var response=await membershipWire.Send(prefix+"read",own,tokens[3],browser:true))
                {
                    Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},
                        "identity membership HTTP subject private projection");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                    var data=json.RootElement;
                    Check(data.EnumerateObject().Count()==13&&data.GetProperty("requestId").GetGuid()==request&&
                        data.GetProperty("publicationId").GetGuid()==publication.PublicationId&&
                        data.GetProperty("roleCode").GetString()==expectedRole&&data.GetProperty("profileKind").GetInt32()==expectedKind&&
                        data.GetProperty("grantedAtUtc").GetDateTimeOffset()==dates[0]&&data.GetProperty("expiresAtUtc").GetDateTimeOffset()==dates[1]&&
                        data.GetProperty("changedAtUtc").GetDateTimeOffset()==dates[2]&&data.GetProperty("accountCreatedAtUtc").GetDateTimeOffset()==dates[3]&&
                        data.GetProperty("mailboxVerifiedAtUtc").GetDateTimeOffset()==dates[4]&&
                        data.GetProperty("disposition").GetString()=="pending"&&data.GetProperty("effect").GetString()=="identity-membership-access",
                        "identity membership HTTP subject exact bounded metadata");
                }
                Environment.SetEnvironmentVariable(receiptHttp,null);
                await MembershipHttpDeny("read",own,HttpStatusCode.NotFound,3);
                Environment.SetEnvironmentVariable(receiptHttp,"true");
                var explicitRead=Change(own,"publicationId",publication.PublicationId.ToString("D"));
                Check(Equals((await Call(prefix+"read",explicitRead,3)).Value,result.Value),"identity membership exact explicit publication");
                await Deny(prefix+"read",Change(own,"publicationId","invalid"),"identity membership malformed selector denied",3);
                await Deny(prefix+"read",Change(own,"publicationId",Guid.NewGuid().ToString("D")),"identity membership unrelated publication denied",3);
                Check(await Exec("UPDATE c06_privacy_resolution_recipient SET withdrawn_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=@t AND request_id=@q",
                    ("t",t),("q",q))==1,"identity membership withdraw recipient");
                await Deny(prefix+"read",own,"identity membership withdrawn recipient denied",3);
                await MembershipHttpDeny("read",own,HttpStatusCode.Unauthorized,3);
                Check(await Count("c06_privacy_notice_event")==1&&await Count("c06_privacy_request"," AND disposition_state='pending'")==1,
                    "identity membership history preserved and no legal closure");
                Console.WriteLine($"PASS C06-11 IDENTITY MEMBERSHIP ACCESS FLOW MYSQL checks={checks}; authenticated local MFA, HTTP and exact subject projection");
                return;
            }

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
            if(photoRestriction)
            {
                var objectScope=new C06PrivacyReviewScope(TenantId.From(new Guid(t,true)),
                    TenantActorId.From(new Guid(accounts[3],true)),request,"object","profile");
                var recorded=new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await Scalar("SELECT UTC_TIMESTAMP(6)"))!,DateTimeKind.Utc));
                var absence=new C06ProfilePhotoRestrictionState(objectScope.Tenant,objectScope.Subject,0,null,null);
                var source=new C06ProfilePhotoRestrictionSource(objectScope,new(plan,1),new(targetId,1),
                    handler,approved,verified,new Guid(policyRef,true),restrictionPurpose,replacement,absence,recorded,true);
                var sourceMac=C06ProfilePhotoRestrictionCommitment.Source(rectKeys[0],1,source,recorded)
                    ??throw new InvalidOperationException("Synthetic restriction source denied.");
                try
                {
                    const string prepare="privacy/profile-photo-restriction/prepare",confirm="privacy/profile-photo-restriction/confirm";
                    var fields=new Dictionary<string,string>(StringComparer.Ordinal)
                        {["requestId"]=request.ToString("D"),["expectedRevision"]="0",["planRevision"]="1",
                         ["recipientRevision"]="1",["authorityRevision"]="1",["attestationRevision"]="2"};
                    var readFields=new Dictionary<string,string>(StringComparer.Ordinal){["requestId"]=request.ToString("D")};
                    async Task<long> Count(string sql)=>Convert.ToInt64(await Scalar(sql,("t",t),("q",q)));
                    Task<long> Events()=>Count("SELECT COUNT(*) FROM c06_privacy_notice_event WHERE tenant_id=@t AND request_id=@q");
                    Task<long> Executions()=>Count("SELECT COUNT(*) FROM c06_privacy_profile_photo_restriction_execution WHERE tenant_id=@t AND request_id=@q");
                    Task<long> Consumed()=>Count("SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE tenant_id=@t AND request_id=@q AND consumed_at_utc IS NOT NULL");
                    async Task<long> Effects()=>Convert.ToInt64(await Scalar("""
                        SELECT COUNT(*) FROM c05_identity_audit WHERE tenant_id=@t AND subject_account_id=@a
                          AND action_code='privacy/profile-photo-restriction/effect' AND outcome_code=1
                        """,("t",t),("a",accounts[3])));
                    Task<object?> Counter()=>Scalar("SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f",
                        ("a",accounts[2]),("f",factorIds[2]));
                    Task<object?> ProfileHash()=>Scalar("""
                        SELECT SHA2(CONCAT(HEX(protected_profile),':',photo_state,':',HEX(photo_png),':',updated_at_utc),256)
                        FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a
                        """,("t",t),("a",accounts[3]));
                    var before=await ProfileHash();var counter=await Counter();
                    async Task Unchanged(string label)=>Check(await Events()==0&&await Executions()==0&&
                        await Consumed()==0&&await Effects()==0&&Equals(counter,await Counter())&&Equals(before,await ProfileHash()),label);
                    await Deny(prepare,fields,"restriction missing source denied");
                    Check(await Exec("""
                        INSERT INTO c06_privacy_profile_photo_restriction_source
                        (tenant_id,request_id,plan_revision,plan_id,target_revision,target_id,subject_account_id,
                         plan_approval_ref,target_verification_ref,restriction_approval_id,purpose_rule_ref,purpose_evidence_ref,
                         commitment_key_version,source_commitment,recorded_at_utc)
                        VALUES(@t,@q,1,@plan,1,@target,@a,@approval,@verified,@restriction,@rule,@purpose,1,@mac,@now)
                        """,("t",t),("q",q),("plan",Key(plan)),("target",Key(targetId)),("a",accounts[3]),
                        ("approval",Key(approved)),("verified",Key(verified)),("restriction",Key(replacement)),
                        ("rule",policyRef),("purpose",Key(restrictionPurpose)),("mac",sourceMac),("now",recorded.UtcDateTime))==1,
                        "restriction authentic source after real intake assessment and attestation");
                    await Unchanged("restriction source alone has no applied state");
                    var emptyFields=new Dictionary<string,string>(StringComparer.Ordinal);
                    var uploadPixels=Enumerable.Repeat((byte)83,64*64*4).ToArray();
                    var uploadFields=new Dictionary<string,string>(StringComparer.Ordinal)
                        {["pixels"]=Convert.ToBase64String(uploadPixels)};
                    CryptographicOperations.ZeroMemory(uploadPixels);
                    async Task CheckOrdinaryProjection(bool hasPhoto,string label,MySqlOperationalIdentityFlow? target=null,int who=3)
                    {
                        var result=await Call("profile/read",emptyFields,who,target:target);
                        Check(result.Allowed&&result.Value is not null,label+" non-photo fields available");
                        using var json=JsonDocument.Parse(JsonSerializer.Serialize(result.Value,new JsonSerializerOptions(JsonSerializerDefaults.Web)));
                        Check(json.RootElement.GetProperty("hasPhoto").GetBoolean()==hasPhoto&&
                            json.RootElement.GetProperty("displayName").GetString()=="Synthetic Original",label+" exact photo flag");
                    }
                    await CheckOrdinaryProjection(true,"restriction before execution");
                    Check((await Call("profile/photo",emptyFields,3)).Allowed,"restriction source alone does not block raster");
                    Environment.SetEnvironmentVariable(rectFlag,null);
                    await Deny(prepare,fields,"restriction disabled by default");
                    Environment.SetEnvironmentVariable(rectFlag,"true");
                    using(var unconfigured=new MySqlOperationalIdentityFlow(runtime.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox))
                        Check(!(await Call(prepare,fields,target:unconfigured)).Allowed,"restriction keys required");
                    var wrongMaterial=RandomNumberGenerator.GetBytes(32);
                    try
                    {
                        using var wrongKeys=new C06ProfilePhotoRestrictionKeys(1,wrongMaterial,rectKeys[2],rectKeys[3]);
                        using var wrongFlow=MySqlOperationalIdentityFlow.CreatePhotoRestrictionLab(runtime.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,wrongKeys);
                        Check(!(await Call(prepare,fields,target:wrongFlow)).Allowed,"restriction incorrect source key denied");
                    }
                    finally{CryptographicOperations.ZeroMemory(wrongMaterial);}
                    bool restrictionKeyRejected=false;
                    try
                    {
                        using var reused=new C06ProfilePhotoRestrictionKeys(1,tokenKey,rectKeys[2],rectKeys[3]);
                        using var badFlow=MySqlOperationalIdentityFlow.CreatePhotoRestrictionLab(runtime.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,reused);
                    }
                    catch(InvalidOperationException ex) when(ex.Message=="Photo restriction and identity key separation required.")
                    {restrictionKeyRejected=true;}
                    Check(restrictionKeyRejected,"restriction identity key reuse denied");
                    await Deny(prepare,fields,"restriction subject cannot resolve",3);
                    await Deny(prepare,fields,"restriction assessor cannot resolve",0);
                    await Deny(prepare,fields,"restriction attester cannot resolve",1);
                    await Deny(prepare,fields,"restriction foreign tenant denied",2,"delegation-b.example.test");
                    await Deny(prepare,Change(fields,"planRevision","2"),"restriction stale plan denied");
                    await Deny(prepare,Change(fields,"subjectAccountId",Guid.NewGuid().ToString("D")),"restriction untrusted subject denied");
                    await Deny("privacy/notice/prepare",fields,"restriction cannot become ordinary notice");
                    await Deny("privacy/profile-access/prepare",fields,"restriction cannot disclose");
                    await using(var wire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
                    {
                        using var response=await wire.Send(prepare,fields,tokens[2],browser:true);
                        Check(response.StatusCode==HttpStatusCode.NotFound,"restriction deliberately no HTTP route");
                    }
                    const string inspect="privacy/profile-photo-restriction/inspect",catalog="privacy/profile-photo-restriction/catalog",readReceipt="privacy/profile-photo-restriction/read";
                    Environment.SetEnvironmentVariable(resolverHttp,"true");
                    Environment.SetEnvironmentVariable(receiptHttp,"true");
                    await using var resolutionWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
                    using(var noReceipt=await resolutionWire.Send(readReceipt,readFields,tokens[3],browser:true))
                        Check(noReceipt.StatusCode==HttpStatusCode.Unauthorized,"restriction no receipt before committed effect");
                    using(var page=await resolutionWire.Send(catalog,new Dictionary<string,string>{{"cursor","start"}},tokens[2],browser:true))
                    {
                        Check(page.StatusCode==HttpStatusCode.OK,"restriction real HTTP authorized catalog");
                        using var pageJson=JsonDocument.Parse(await page.Content.ReadAsStringAsync(ct));
                        var items=pageJson.RootElement.GetProperty("items");
                        Check(items.GetArrayLength()==1&&items[0].GetProperty("requestId").GetGuid()==request&&
                            items[0].GetProperty("right").GetString()=="object"&&items[0].GetProperty("category").GetString()=="profile",
                            "restriction catalog exact scope");
                    }
                    foreach(var who in new[]{0,1,3})
                    {
                        using var denied=await resolutionWire.Send(inspect,readFields,tokens[who],browser:true);
                        Check(denied.StatusCode==HttpStatusCode.Unauthorized,"restriction HTTP independent resolver required "+who);
                    }
                    using(var denied=await resolutionWire.Send(inspect,readFields,tokens[2],host:"delegation-b.example.test"))
                        Check(denied.StatusCode==HttpStatusCode.Unauthorized,"restriction HTTP foreign resolver host denied");
                    using(var denied=await resolutionWire.Send(inspect,readFields,tokens[2],browser:true,csrf:false))
                        Check(denied.StatusCode==HttpStatusCode.Unauthorized||denied.StatusCode==HttpStatusCode.BadRequest,"restriction HTTP CSRF required");
                    using(var inspection=await resolutionWire.Send(inspect,readFields,tokens[2],browser:true))
                    {
                        Check(inspection.StatusCode==HttpStatusCode.OK,"restriction real HTTP exact inspection");
                        using var json=JsonDocument.Parse(await inspection.Content.ReadAsStringAsync(ct));
                        var row=json.RootElement;
                        Check(row.EnumerateObject().Count()==11&&row.GetProperty("requestId").GetGuid()==request&&
                            row.GetProperty("right").GetString()=="object"&&row.GetProperty("disposition").GetString()=="pending",
                            "restriction inspection minimal metadata only");
                    }
                    await Unchanged("restriction discovery no effect or consumed MFA");
                    C06PrivacyPreparation proof;
                    using(var prepared=await resolutionWire.Send(prepare,fields,tokens[2],browser:true))
                    {
                        Check(prepared.StatusCode==HttpStatusCode.OK,"restriction real HTTP preparation");
                        using var json=JsonDocument.Parse(await prepared.Content.ReadAsStringAsync(ct));
                        proof=new(json.RootElement.GetProperty("challenge").GetString()!,json.RootElement.GetProperty("expiresAtUtc").GetDateTimeOffset());
                    }
                    var step=TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow);
                    var acceptedCodes=Enumerable.Range(-2,5).Select(offset=>TotpSha1Verifier.ComputeCode(seeds[2],step+offset)).ToHashSet(StringComparer.Ordinal);
                    var bad=Enumerable.Range(0,1000000).Select(n=>n.ToString("D6",CultureInfo.InvariantCulture)).First(c=>!acceptedCodes.Contains(c));
                    await Deny(confirm,Confirm(fields,proof,bad),"restriction incorrect TOTP denied");
                    await Unchanged("restriction wrong TOTP preserves all state");
                    var publicationDenied=false;
                    try{await Call(confirm,Confirm(fields,proof,Code(2)),target:rollbackFlow);}
                    catch(MySqlException ex) when(ex.Number==1142&&ex.Message.Contains("c06_privacy_notice_event",StringComparison.Ordinal))
                    {publicationDenied=true;}
                    Check(publicationDenied,"restriction exact final publication INSERT privilege denied");
                    await Unchanged("restriction late failure rolls back MFA audit execution and publication");
                    await CheckOrdinaryProjection(true,"restriction rollback leaves ordinary projection available");
                    Check((await Call("profile/photo",emptyFields,3)).Allowed,"restriction rollback leaves raster available");
                    // The real photo path and the confirmation compete for the same
                    // durable subject state. A pre-commit read may succeed, but it
                    // must be the exact authorized raster; a denial is neutral.
                    string originalRaster;
                    using(var ordinaryBeforeRace=await resolutionWire.Send("profile/photo",emptyFields,tokens[3],browser:true))
                    {
                        Check(ordinaryBeforeRace.StatusCode==HttpStatusCode.OK&&
                            ordinaryBeforeRace.Headers.CacheControl is {NoStore:true,Private:true},
                            "restriction pre-race real HTTP raster available");
                        originalRaster=await ordinaryBeforeRace.Content.ReadAsStringAsync(ct);
                    }
                    var command=Confirm(fields,proof,Code(2));
                    var launch=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    async Task<HttpResponseMessage> StartTogether(string operation,Dictionary<string,string> input,int who)
                    {
                        await launch.Task;
                        return await resolutionWire.Send(operation,input,tokens[who],browser:true);
                    }
                    var pending=new[]{StartTogether(confirm,command,2),StartTogether(confirm,command,2)}
                        .Concat(Enumerable.Range(0,3).Select(_=>StartTogether("profile/photo",emptyFields,3))).ToArray();
                    launch.SetResult(true);
                    var racing=await Task.WhenAll(pending);
                    var attempts=racing.Take(2).ToArray();
                    string committedReceipt;
                    try
                    {
                        Check(attempts.Count(x=>x.StatusCode==HttpStatusCode.OK)==1&&
                            attempts.Count(x=>x.StatusCode==HttpStatusCode.Unauthorized)==1,
                            "restriction concurrent HTTP confirmation exactly one winner");
                        var winner=attempts.Single(x=>x.StatusCode==HttpStatusCode.OK);
                        committedReceipt=await winner.Content.ReadAsStringAsync(ct);
                        using var json=JsonDocument.Parse(committedReceipt);
                        var receipt=json.RootElement;
                        Check(receipt.EnumerateObject().Count()==7&&receipt.GetProperty("requestId").GetGuid()==request&&
                            receipt.GetProperty("publicationId").GetGuid()!=Guid.Empty&&
                            receipt.GetProperty("revision").GetString()=="1"&&
                            receipt.GetProperty("status").GetString()=="category-action-recorded"&&
                            receipt.GetProperty("disposition").GetString()=="pending"&&
                            receipt.GetProperty("effect").GetString()=="profile-photo-restriction"&&
                            winner.Headers.CacheControl is {NoStore:true,Private:true},
                            "restriction exact committed HTTP receipt without private content");
                        foreach(var ordinary in racing.Skip(2))
                        {
                            var body=await ordinary.Content.ReadAsStringAsync(ct);
                            Check(ordinary.Headers.CacheControl is {NoStore:true,Private:true}&&
                                ((ordinary.StatusCode==HttpStatusCode.OK&&body==originalRaster)||
                                 (ordinary.StatusCode==HttpStatusCode.Unauthorized&&string.IsNullOrWhiteSpace(body))),
                                "restriction concurrent ordinary read exact or neutral");
                        }
                    }
                    finally{foreach(var response in racing)response.Dispose();}
                    Check(await Events()==1&&await Executions()==1&&await Consumed()==1&&await Effects()==1&&
                        !Equals(counter,await Counter()),"restriction exactly one genuine committed MFA audit execution publication");
                    Check(Equals(before,await ProfileHash())&&Convert.ToInt64(await Scalar("""
                        SELECT COUNT(*) FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a
                          AND protected_profile=@cipher AND photo_png=@photo AND photo_state=2 AND updated_at_utc=@time
                        """,("t",t),("a",accounts[3]),("cipher",previousCipher),("photo",previousPhoto),("time",previousTime)))==1,
                        "restriction preserves exact ciphertext photo and timestamp");
                    await Deny(confirm,command,"restriction proof replay denied");
                    await Deny("privacy/notice/read",readFields,"restriction no ordinary notice receipt",3);
                    await Deny("privacy/profile-access/read",readFields,"restriction no subject access receipt",3);
                    Check(Convert.ToInt64(await Scalar("""
                        SELECT COUNT(*) FROM c06_privacy_request WHERE tenant_id=@t AND request_id=@q AND disposition_state='pending'
                        """,("t",t),("q",q)))==1,"restriction no final legal disposition");
                    // Gate survives resolver deactivation and an instance without resolver keys.
                    Environment.SetEnvironmentVariable(rectFlag,null);
                    using var plainFlow=new MySqlOperationalIdentityFlow(runtime.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox);
                    Environment.SetEnvironmentVariable(resolverHttp,null);
                    await using(var subjectWire=await DelegationWireFixture.Start(runtime.ConnectionString,plainFlow,tokenKey,encryption,login,mailbox))
                    {
                        using var noResolver=await subjectWire.Send(prepare,fields,tokens[2],browser:true);
                        Check(noResolver.StatusCode==HttpStatusCode.NotFound,"restriction receipt flag cannot enable resolver");
                        foreach(var who in new[]{0,1,2})
                        {
                            using var denied=await subjectWire.Send(readReceipt,readFields,tokens[who],browser:true);
                            Check(denied.StatusCode==HttpStatusCode.Unauthorized,"restriction receipt other actor denied "+who);
                        }
                        using(var foreign=await subjectWire.Send(readReceipt,readFields,tokens[3],host:"delegation-b.example.test"))
                            Check(foreign.StatusCode==HttpStatusCode.Unauthorized,"restriction receipt foreign tenant denied");
                        using(var wrong=await subjectWire.Send(readReceipt,Change(readFields,"requestId",Guid.NewGuid().ToString("D")),tokens[3],browser:true))
                            Check(wrong.StatusCode==HttpStatusCode.Unauthorized,"restriction receipt unknown request denied");
                        using(var exact=await subjectWire.Send(readReceipt,readFields,tokens[3],browser:true))
                            Check(exact.StatusCode==HttpStatusCode.OK&&exact.Headers.CacheControl is {NoStore:true,Private:true}&&
                                await exact.Content.ReadAsStringAsync(ct)==committedReceipt,"restriction subject exact durable HTTP receipt without resolver keys");
                        Environment.SetEnvironmentVariable(receiptHttp,null);
                        using var disabled=await subjectWire.Send(readReceipt,readFields,tokens[3],browser:true);
                        Check(disabled.StatusCode==HttpStatusCode.NotFound,"restriction receipt deactivation after mapping");
                    }
                    await CheckOrdinaryProjection(false,"restriction flag off");
                    await CheckOrdinaryProjection(false,"restriction independent instance without keys",plainFlow);
                    foreach(var instance in new[]{flow,plainFlow,intakeFlow})
                    {
                        var deniedPhoto=await Call("profile/photo",emptyFields,3,target:instance);
                        var deniedUpload=await Call("profile/photo-upload",uploadFields,3,target:instance);
                        Check(!deniedPhoto.Allowed&&deniedPhoto.Value is null&&
                              !deniedUpload.Allowed&&deniedUpload.Value is null,
                            "restriction raster and upload denied across instances or missing ledger SELECT");
                    }
                    await CheckOrdinaryProjection(false,"restriction missing ledger grant masks flag",intakeFlow);
                    Check(Equals(before,await ProfileHash()),"restriction denied treatments preserve ciphertext raster and timestamp");
                    await using(var ordinaryWire=await DelegationWireFixture.Start(runtime.ConnectionString,plainFlow,tokenKey,encryption,login,mailbox))
                    {
                        using var read=await ordinaryWire.Send("profile/read",emptyFields,tokens[3],browser:true);
                        Check(read.StatusCode==HttpStatusCode.OK&&read.Headers.CacheControl is {NoStore:true,Private:true},
                            "restriction real HTTP ordinary profile and private cache policy");
                        using var readJson=JsonDocument.Parse(await read.Content.ReadAsStringAsync(ct));
                        Check(!readJson.RootElement.GetProperty("hasPhoto").GetBoolean()&&
                            readJson.RootElement.GetProperty("displayName").GetString()=="Synthetic Original",
                            "restriction real HTTP hides flag but preserves ordinary name");
                        foreach(var operation in new[]{"profile/photo","profile/photo-upload"})
                        {
                            using var denied=await ordinaryWire.Send(operation,operation=="profile/photo"?emptyFields:uploadFields,tokens[3],browser:true);
                            Check(denied.StatusCode==HttpStatusCode.Unauthorized&&
                                string.IsNullOrWhiteSpace(await denied.Content.ReadAsStringAsync(ct)),
                                "restriction real HTTP neutral denial "+operation);
                        }
                        // Every request in this batch starts after the committed receipt.
                        // Exercise read and upload concurrently on the same subject,
                        // without relaxing the quota or any ordinary authorization.
                        var blocked=await Task.WhenAll(Enumerable.Range(0,4).SelectMany(_=>new[]{
                            ordinaryWire.Send("profile/photo",emptyFields,tokens[3],browser:true),
                            ordinaryWire.Send("profile/photo-upload",uploadFields,tokens[3],browser:true)}));
                        try
                        {
                            foreach(var response in blocked)
                                Check(response.StatusCode==HttpStatusCode.Unauthorized&&
                                    response.Headers.CacheControl is {NoStore:true,Private:true}&&
                                    string.IsNullOrWhiteSpace(await response.Content.ReadAsStringAsync(ct)),
                                    "restriction post-commit concurrent treatment denied");
                        }
                        finally{foreach(var response in blocked)response.Dispose();}
                        using var foreign=await ordinaryWire.Send("profile/photo",emptyFields,tokens[3],host:"delegation-b.example.test");
                        Check(foreign.StatusCode==HttpStatusCode.Unauthorized,"restriction foreign host cannot bypass gate");
                    }
                    Check((await Call("profile/save",profile,0,target:plainFlow)).Allowed&&
                        (await Call("profile/photo-upload",uploadFields,0,target:plainFlow)).Allowed&&
                        (await Call("profile/photo",emptyFields,0,target:plainFlow)).Allowed,
                        "restriction isolated to exact subject");
                    // Same wire peer and route must still serve a different,
                    // authorized subject: the previous denials are not exhaustion.
                    using(var control=await resolutionWire.Send("profile/photo",emptyFields,tokens[0],browser:true))
                        Check(control.StatusCode==HttpStatusCode.OK&&control.Headers.CacheControl is {NoStore:true,Private:true},
                            "restriction concurrent batch did not deny unrelated subject by quota");
                    Check(Equals(before,await ProfileHash()),"restriction concurrent treatments preserve retained profile");
                    await CheckOrdinaryProjection(true,"restriction other subject",plainFlow,0);
                    Check((await Call("profile/save",profile,3,target:plainFlow)).Allowed,
                        "restriction permits non-photo profile edit");
                    Check(Convert.ToInt64(await Scalar("""
                        SELECT COUNT(*) FROM c05_identity_scoped_profile
                        WHERE tenant_id=@t AND account_id=@a AND photo_state=2 AND photo_png=@photo
                        """,("t",t),("a",accounts[3]),("photo",previousPhoto)))==1,
                        "restriction non-photo edit preserves retained raster");
                    Check((await Call("profile/photo-remove",emptyFields,3,target:plainFlow)).Allowed,
                        "restriction permits deliberate photo removal");
                    Check(await Executions()==1&&!(await Call("profile/photo-upload",uploadFields,3,target:plainFlow)).Allowed,
                        "restriction survives deliberate removal and prevents new upload");
                    await CheckOrdinaryProjection(false,"restriction after deliberate removal",plainFlow);
                    Console.WriteLine($"PASS C06-11 PHOTO RESTRICTION FLOW MYSQL checks={checks}; genuine isolated MFA, durable register and ordinary treatment enforcement");
                }
                finally{foreach(var bytes in new[]{previousCipher,previousPhoto,sourceMac})CryptographicOperations.ZeroMemory(bytes);}
                return;
            }
            if(photoMinimization)
            {
                // The shared setup above issued real intake and independent
                // review MFA using fresh actors. No direct proof fabrication.
                var photoScope=new C06PrivacyReviewScope(TenantId.From(new Guid(t,true)),
                    TenantActorId.From(new Guid(accounts[3],true)),request,"erase","profile");
                var photoNow=new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await Scalar("SELECT UTC_TIMESTAMP(6)"))!,DateTimeKind.Utc));
                var photoSnapshot=C06ProfilePhotoMinimizationCommitment.Snapshot(rectKeys[0],1,photoScope,
                    new DateTimeOffset(DateTime.SpecifyKind(previousTime,DateTimeKind.Utc)),previousState,previousCipher,previousPhoto)
                    ??throw new InvalidOperationException("Synthetic photo minimization snapshot denied.");
                var photoSource=new C06ProfilePhotoMinimizationSource(photoScope,new(plan,1),new(targetId,1),
                    handler,approved,verified,replacement,photoSnapshot,photoNow,true);
                var photoMac=C06ProfilePhotoMinimizationCommitment.Source(rectKeys[0],photoSource)
                    ??throw new InvalidOperationException("Synthetic photo minimization source denied.");
                try
                {
                    Check(await Exec("""
                        INSERT INTO c06_privacy_profile_photo_minimization_source
                        (tenant_id,request_id,plan_revision,plan_id,target_revision,target_id,subject_account_id,
                         plan_approval_ref,target_verification_ref,photo_removal_evidence_id,profile_updated_at_utc,photo_state,
                         commitment_key_version,profile_commitment,photo_commitment,source_commitment,recorded_at_utc)
                        VALUES(@t,@q,1,@plan,1,@target,@a,@approval,@verified,@removal,@time,2,1,
                         UNHEX(@profile),UNHEX(@photo),@commitment,@now)
                        """,("t",t),("q",q),("plan",Key(plan)),("target",Key(targetId)),("a",accounts[3]),
                        ("approval",Key(approved)),("verified",Key(verified)),("removal",Key(replacement)),("time",previousTime),
                        ("profile",photoSnapshot.ProtectedProfileCommitment),("photo",photoSnapshot.PhotoCommitment!),
                        ("commitment",photoMac),("now",photoNow.UtcDateTime))==1,"photo minimization authentic source staged");
                    const string photoPrepare="privacy/profile-photo-minimization/prepare";
                    const string photoConfirm="privacy/profile-photo-minimization/confirm";
                    const string photoRead="privacy/profile-photo-minimization/read";
                    var photoFields=new Dictionary<string,string>(StringComparer.Ordinal)
                        {["requestId"]=request.ToString("D"),["expectedRevision"]="0",["planRevision"]="1",
                         ["recipientRevision"]="1",["authorityRevision"]="1",["attestationRevision"]="2"};
                    var photoReadFields=new Dictionary<string,string>(StringComparer.Ordinal){["requestId"]=request.ToString("D")};
                    async Task<long> PhotoEvents()=>Convert.ToInt64(await Scalar(
                        "SELECT COUNT(*) FROM c06_privacy_notice_event WHERE tenant_id=@t AND request_id=@q",("t",t),("q",q)));
                    async Task<long> PhotoExecutions()=>Convert.ToInt64(await Scalar(
                        "SELECT COUNT(*) FROM c06_privacy_profile_photo_minimization_execution WHERE tenant_id=@t AND request_id=@q",("t",t),("q",q)));
                    async Task<long> PhotoConsumed()=>Convert.ToInt64(await Scalar(
                        "SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE tenant_id=@t AND request_id=@q AND consumed_at_utc IS NOT NULL",("t",t),("q",q)));
                    async Task<long> PhotoEffects()=>Convert.ToInt64(await Scalar("""
                        SELECT COUNT(*) FROM c05_identity_audit WHERE tenant_id=@t AND subject_account_id=@a
                          AND action_code='privacy/profile-photo-minimization/effect' AND outcome_code=1
                        """,("t",t),("a",accounts[3])));
                    Task<object?> PhotoCounter()=>Scalar("SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f",
                        ("a",accounts[2]),("f",factorIds[2]));
                    Task<object?> PhotoHash()=>Scalar("""
                        SELECT SHA2(CONCAT(HEX(protected_profile),':',photo_state,':',COALESCE(HEX(photo_png),'NULL'),':',updated_at_utc),256)
                        FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a
                        """,("t",t),("a",accounts[3]));
                    var photoCounter=await PhotoCounter();var photoBefore=await PhotoHash();
                    async Task PhotoUnchanged(string label)=>Check(await PhotoEvents()==0&&await PhotoExecutions()==0&&
                        await PhotoConsumed()==0&&await PhotoEffects()==0&&Equals(photoCounter,await PhotoCounter())&&
                        Equals(photoBefore,await PhotoHash()),label);
                    Environment.SetEnvironmentVariable(rectFlag,null);
                    await Deny(photoPrepare,photoFields,"photo minimization disabled by default",2);
                    Environment.SetEnvironmentVariable(rectFlag,"true");
                    using(var unconfiguredPhoto=new MySqlOperationalIdentityFlow(runtime.ConnectionString,tokenKey,encryption,login,
                        crypto,new OperationalPasskeyCrypto(),mailbox))
                        Check(!(await Call(photoPrepare,photoFields,2,target:unconfiguredPhoto)).Allowed,"photo minimization without keys denied");
                    bool keyRejected=false;
                    try
                    {
                        using var badKeys=new C06ProfilePhotoMinimizationKeys(1,tokenKey,rectKeys[2],rectKeys[3]);
                        using var badFlow=MySqlOperationalIdentityFlow.CreatePhotoMinimizationLab(runtime.ConnectionString,tokenKey,
                            encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox,badKeys);
                    }
                    catch(InvalidOperationException ex) when(ex.Message=="Photo minimization and identity key separation required.")
                    {keyRejected=true;}
                    Check(keyRejected,"photo minimization key reuse denied");
                    await Deny(photoPrepare,photoFields,"photo minimization subject cannot resolve",3);
                    await Deny(photoPrepare,photoFields,"photo minimization assessor cannot resolve",0);
                    await Deny(photoPrepare,photoFields,"photo minimization attester cannot resolve",1);
                    await Deny(photoPrepare,photoFields,"photo minimization cross-tenant denied",2,"delegation-b.example.test");
                    await Deny(photoPrepare,Change(photoFields,"planRevision","2"),"photo minimization unapproved plan denied",2);
                    await Deny(photoPrepare,Change(photoFields,"subjectAccountId",new Guid(accounts[3],true).ToString("D")),"photo minimization extra subject denied",2);
                    await Deny("privacy/profile-access/prepare",photoFields,"photo minimization authority cannot disclose",2);
                    await Deny("privacy/notice/prepare",photoFields,"photo minimization cannot become notice",2);
                    await Deny(photoRead,photoReadFields,"photo minimization receipt unavailable before effect",3);
                    const string photoCatalogOp="privacy/profile-photo-minimization/catalog";
                    const string photoInspectOp="privacy/profile-photo-minimization/inspect";
                    var photoCatalogFields=new Dictionary<string,string>(StringComparer.Ordinal){["cursor"]="start"};
                    Environment.SetEnvironmentVariable(resolverHttp,null);
                    Environment.SetEnvironmentVariable(receiptHttp,null);
                    await using(var disabledPhotoWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
                    {
                        using var response=await disabledPhotoWire.Send(photoPrepare,photoFields,tokens[2],browser:true);
                        Check(response.StatusCode==HttpStatusCode.NotFound,"photo minimization no HTTP route even with internal flag");
                    }
                    Environment.SetEnvironmentVariable(resolverHttp,"true");
                    await using var photoWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
                    async Task PhotoWireDeny(string op,Dictionary<string,string> fields,HttpStatusCode status,string label,
                        int? who=2,string host="delegation-a.example.test",bool browser=false,bool csrf=true)
                    {
                        using var response=await photoWire.Send(op,fields,who is int index?tokens[index]:null,host,browser:browser,csrf:csrf);
                        Check(response.StatusCode==status&&string.IsNullOrEmpty(await response.Content.ReadAsStringAsync(ct)),label);
                    }
                    await PhotoWireDeny(photoRead,photoReadFields,HttpStatusCode.NotFound,"photo minimization resolver flag cannot register receipt",3);
                    await PhotoWireDeny(photoInspectOp,photoReadFields,HttpStatusCode.Unauthorized,"photo minimization HTTP anonymous denied",null);
                    await PhotoWireDeny(photoInspectOp,photoReadFields,HttpStatusCode.Unauthorized,"photo minimization HTTP subject denied",3);
                    await PhotoWireDeny(photoInspectOp,photoReadFields,HttpStatusCode.Unauthorized,"photo minimization HTTP reviewer denied",0);
                    await PhotoWireDeny(photoInspectOp,photoReadFields,HttpStatusCode.Unauthorized,"photo minimization HTTP foreign tenant denied",2,"delegation-b.example.test");
                    await PhotoWireDeny(photoInspectOp,photoReadFields,HttpStatusCode.BadRequest,"photo minimization HTTP CSRF required",browser:true,csrf:false);
                    await PhotoWireDeny(photoInspectOp,Change(photoReadFields,"subjectAccountId",Guid.NewGuid().ToString("D")),HttpStatusCode.BadRequest,"photo minimization HTTP rejects extra subject");
                    using(var response=await photoWire.Send(photoCatalogOp,photoCatalogFields,tokens[2],browser:true))
                    {
                        Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},"photo minimization HTTP private authorized catalog");
                        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                        var page=json.RootElement;
                        Check(page.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{"items","nextCursor"})&&
                            page.GetProperty("items").GetArrayLength()==1&&page.GetProperty("items")[0].GetProperty("requestId").GetGuid()==request&&
                            page.GetProperty("nextCursor").ValueKind==JsonValueKind.Null,"photo minimization HTTP catalog one exact item");
                    }
                    var photoInspection=await Call(photoInspectOp,photoReadFields,2);
                    Check(photoInspection.Allowed&&photoInspection.Value is C06PrivacyNoticeInspection,"photo minimization exact inspection before proof");
                    using(var response=await photoWire.Send(photoInspectOp,photoReadFields,tokens[2],browser:true))
                    {
                        Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},"photo minimization HTTP exact inspection");
                        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                        var item=json.RootElement;
                        Check(item.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(
                            new[]{"requestId","right","category","submittedAtUtc","expectedRevision","planRevision","recipientRevision","authorityRevision","attestationRevision","outcome","disposition"})&&
                            item.GetProperty("requestId").GetGuid()==request&&item.GetProperty("right").GetString()=="erase"&&
                            item.GetProperty("category").GetString()=="profile"&&item.GetProperty("disposition").GetString()=="pending",
                            "photo minimization HTTP inspection metadata only");
                    }
                    Check(Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_privacy_notice_confirmation WHERE tenant_id=@t AND request_id=@q",("t",t),("q",q)))==0,
                        "photo minimization discovery creates no proof");
                    await PhotoUnchanged("photo minimization HTTP discovery has no effect");
                    var photoProof=await Prepare(photoPrepare,photoFields,2);
                    C06PrivacyPreparation photoWireProof;
                    using(var response=await photoWire.Send(photoPrepare,photoFields,tokens[2],browser:true))
                    {
                        Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},"photo minimization HTTP actual preparation");
                        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                        var item=json.RootElement;
                        Check(item.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{"challenge","expiresAtUtc"})&&
                            item.GetProperty("expiresAtUtc").GetDateTimeOffset()>DateTimeOffset.UtcNow,"photo minimization HTTP challenge only");
                        var challenge=item.GetProperty("challenge").GetString();
                        Check(challenge is {Length:64}&&challenge.All(Uri.IsHexDigit),"photo minimization HTTP canonical challenge");
                        photoWireProof=new(challenge!,item.GetProperty("expiresAtUtc").GetDateTimeOffset());
                    }
                    await PhotoWireDeny(photoPrepare,Change(photoFields,"expectedRevision","00"),HttpStatusCode.BadRequest,"photo minimization HTTP rejects noncanonical revision");
                    await PhotoWireDeny(photoConfirm,Confirm(photoFields,photoWireProof,"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"),HttpStatusCode.BadRequest,"photo minimization HTTP rejects recovery code");
                    await PhotoWireDeny(photoConfirm,Confirm(photoFields,photoWireProof,Code(2)),HttpStatusCode.BadRequest,"photo minimization HTTP confirm requires CSRF",browser:true,csrf:false);
                    await PhotoUnchanged("photo minimization preparation has no effect");
                    var photoStep=TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow);
                    var photoValid=Enumerable.Range(-2,5).Select(offset=>TotpSha1Verifier.ComputeCode(seeds[2],photoStep+offset)).ToHashSet();
                    var photoWrong=Enumerable.Range(0,100).Select(n=>n.ToString("D6",CultureInfo.InvariantCulture)).First(n=>!photoValid.Contains(n));
                    await Deny(photoConfirm,Confirm(photoFields,photoProof,photoWrong),"photo minimization invalid TOTP denied",2);
                    await PhotoUnchanged("photo minimization invalid TOTP preserves all state");
                    bool photoPublicationDenied=false;
                    try{await Call(photoConfirm,Confirm(photoFields,photoProof,Code(2)),2,target:rollbackFlow);}
                    catch(MySqlException ex) when(ex.Number==1142&&
                        ex.Message.Contains("INSERT command denied",StringComparison.OrdinalIgnoreCase)&&
                        ex.Message.Contains("c06_privacy_notice_event",StringComparison.Ordinal))
                    {photoPublicationDenied=true;}
                    Check(photoPublicationDenied,"photo minimization exact final publication INSERT privilege denied");
                    await PhotoUnchanged("photo minimization late failure rolls back CAS MFA audit execution and publication");
                    var photoCommand=Confirm(photoFields,photoWireProof,Code(2));
                    Task<HttpResponseMessage> PhotoCompete()=>photoWire.Send(photoConfirm,photoCommand,tokens[2],browser:true);
                    var photoAttempts=await Task.WhenAll(PhotoCompete(),PhotoCompete());
                    C06ProfilePhotoMinimizationPublication photoPublication;
                    try
                    {
                        Check(photoAttempts.Count(x=>x.StatusCode==HttpStatusCode.OK)==1&&
                            photoAttempts.Count(x=>x.StatusCode==HttpStatusCode.Unauthorized)==1,
                            "photo minimization concurrent confirmation exactly one winner");
                        var success=photoAttempts.Single(x=>x.StatusCode==HttpStatusCode.OK);
                        var denied=photoAttempts.Single(x=>x.StatusCode==HttpStatusCode.Unauthorized);
                        Check(success.Headers.CacheControl is {NoStore:true,Private:true}&&denied.Headers.CacheControl is {NoStore:true,Private:true}&&
                            string.IsNullOrEmpty(await denied.Content.ReadAsStringAsync(ct)),"photo minimization HTTP confirmation race cache and empty denial");
                        using var json=JsonDocument.Parse(await success.Content.ReadAsStringAsync(ct));
                        var item=json.RootElement;
                        Check(item.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(
                            new[]{"requestId","publicationId","revision","recordedAtUtc","status","disposition","effect"})&&
                            item.GetProperty("requestId").GetGuid()==request&&item.GetProperty("publicationId").GetGuid()!=Guid.Empty&&
                            item.GetProperty("publicationId").GetGuid()!=request&&item.GetProperty("revision").GetString()=="1"&&
                            item.GetProperty("status").GetString()=="category-action-recorded"&&item.GetProperty("disposition").GetString()=="pending"&&
                            item.GetProperty("effect").GetString()=="profile-photo-minimization","photo minimization HTTP positive exact minimal receipt");
                        photoPublication=new(request,item.GetProperty("publicationId").GetGuid(),1,item.GetProperty("recordedAtUtc").GetDateTimeOffset());
                    }
                    finally{foreach(var response in photoAttempts)response.Dispose();}
                    var photoProjection=photoInspection with{Value=photoPublication};
                    Check(C06PrivacyProfilePhotoMinimizationHttpContract.TryApply(photoConfirm,photoCommand,photoProjection,out var projectedPhoto)&&projectedPhoto.Allowed,
                        "photo minimization projection accepts exact receipt");
                    Check(!C06PrivacyProfilePhotoMinimizationHttpContract.TryApply(photoConfirm,photoCommand,
                        photoProjection with{Value=new C06ProfileRectificationPublication(request,photoPublication.PublicationId,1,photoPublication.RecordedAtUtc)},out var wrongPhotoEffect)&&
                        !wrongPhotoEffect.Allowed&&wrongPhotoEffect.Value is null,"photo minimization projection rejects rectification receipt");
                    Check(!C06PrivacyProfilePhotoMinimizationHttpContract.TryApply(photoConfirm,photoCommand,
                        photoProjection with{Value=photoPublication with{Revision=2}},out var wrongPhotoRevision)&&
                        !wrongPhotoRevision.Allowed&&wrongPhotoRevision.Value is null,"photo minimization projection rejects unexpected revision");
                    await PhotoWireDeny(photoConfirm,Confirm(photoFields,photoProof,Code(2)),HttpStatusCode.Unauthorized,"photo minimization HTTP competing proof replay denied",browser:true);
                    Check(photoPublication.RequestId==request&&photoPublication.PublicationId!=Guid.Empty&&photoPublication.Revision==1,
                        "photo minimization exact typed receipt");
                    Check(await PhotoEvents()==1&&await PhotoExecutions()==1&&await PhotoConsumed()==1&&await PhotoEffects()==1&&
                        !Equals(photoCounter,await PhotoCounter()),"photo minimization exactly one committed proof effect audit and publication");
                    Check(Convert.ToInt64(await Scalar("""
                        SELECT COUNT(*) FROM c05_identity_scoped_profile WHERE tenant_id=@t AND account_id=@a
                          AND photo_state=0 AND photo_png IS NULL AND protected_profile=@cipher
                        """,("t",t),("a",accounts[3]),("cipher",previousCipher)))==1,"photo minimization removes only photo preserves exact encrypted profile");
                    var photoProfile=await Call("profile/read",new(StringComparer.Ordinal),3);
                    Check(photoProfile.Allowed&&photoProfile.Value is not null,"photo minimization subject actual profile read");
                    using(var profileJson=JsonDocument.Parse(JsonSerializer.Serialize(photoProfile.Value,new JsonSerializerOptions(JsonSerializerDefaults.Web))))
                        Check(profileJson.RootElement.GetProperty("displayName").GetString()=="Synthetic Original"&&
                            profileJson.RootElement.GetProperty("language").GetString()=="es-HN"&&
                            profileJson.RootElement.GetProperty("timeZone").GetString()=="America/Tegucigalpa"&&
                            !profileJson.RootElement.GetProperty("hasPhoto").GetBoolean(),"photo minimization other profile fields preserved");
                    var photoAfter=await PhotoHash();var photoCommittedCounter=await PhotoCounter();
                    await Deny(photoConfirm,photoCommand,"photo minimization consumed proof replay denied",2);
                    Environment.SetEnvironmentVariable(resolverHttp,null);
                    await PhotoWireDeny(photoInspectOp,photoReadFields,HttpStatusCode.NotFound,"photo minimization HTTP resolver deactivated after mapping");
                    Environment.SetEnvironmentVariable(receiptHttp,"true");
                    await using var photoSubjectWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
                    using(var response=await photoSubjectWire.Send(photoPrepare,photoFields,tokens[2]))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"photo minimization receipt flag cannot register resolver");
                    using(var response=await photoSubjectWire.Send(photoRead,photoReadFields,tokens[3],browser:true))
                    {
                        Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},"photo minimization HTTP subject actual receipt");
                        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                        var item=json.RootElement;
                        Check(item.EnumerateObject().Count()==7&&item.GetProperty("publicationId").GetGuid()==photoPublication.PublicationId&&
                            item.GetProperty("requestId").GetGuid()==request&&item.GetProperty("effect").GetString()=="profile-photo-minimization"&&
                            item.GetProperty("disposition").GetString()=="pending","photo minimization HTTP subject minimal receipt");
                    }
                    using(var response=await photoSubjectWire.Send(photoRead,photoReadFields,tokens[2],browser:true))
                        Check(response.StatusCode==HttpStatusCode.Unauthorized&&string.IsNullOrEmpty(await response.Content.ReadAsStringAsync(ct)),"photo minimization HTTP resolver receipt denied");
                    using(var response=await photoSubjectWire.Send(photoRead,Change(photoReadFields,"publicationId",photoPublication.PublicationId.ToString("D")),tokens[3]))
                        Check(response.StatusCode==HttpStatusCode.BadRequest,"photo minimization HTTP receipt rejects extra selector");
                    var photoDiscovered=await Call(photoRead,photoReadFields,3);
                    Check(photoDiscovered.Allowed&&Equals(photoDiscovered.Value,photoPublication),"photo minimization subject discovers exact receipt");
                    var photoExact=Change(photoReadFields,"publicationId",photoPublication.PublicationId.ToString("D"));
                    var photoReceipt=await Call(photoRead,photoExact,3);
                    Check(photoReceipt.Allowed&&Equals(photoReceipt.Value,photoPublication),"photo minimization subject exact receipt");
                    await Deny(photoRead,photoReadFields,"photo minimization resolver receipt denied",2);
                    await Deny(photoRead,photoReadFields,"photo minimization reviewer receipt denied",0);
                    await Deny(photoRead,photoReadFields,"photo minimization receipt cross-tenant denied",3,"delegation-b.example.test");
                    await Deny(photoRead,Change(photoReadFields,"publicationId","invalid"),"photo minimization malformed explicit receipt denied",3);
                    await Deny(photoRead,Change(photoReadFields,"publicationId",Guid.NewGuid().ToString("D")),"photo minimization wrong explicit receipt denied",3);
                    await Deny("privacy/notice/read",photoReadFields,"ordinary notice cannot return minimization receipt",3);
                    await Deny("privacy/profile-access/read",photoReadFields,"profile access cannot return minimization receipt",3);
                    Check(await Exec("""
                        UPDATE c06_privacy_resolution_recipient SET withdrawn_at_utc=UTC_TIMESTAMP(6)
                        WHERE tenant_id=@t AND request_id=@q AND revision=1 AND withdrawn_at_utc IS NULL
                        """,("t",t),("q",q))==1,"photo minimization verified recipient withdrawn");
                    await Deny(photoRead,photoReadFields,"photo minimization withdrawn receipt denied",3);
                    await Deny(photoRead,photoExact,"photo minimization withdrawn explicit receipt denied",3);
                    Check(await PhotoEvents()==1&&await PhotoExecutions()==1&&await PhotoConsumed()==1&&await PhotoEffects()==1&&
                        Equals(photoAfter,await PhotoHash())&&Equals(photoCommittedCounter,await PhotoCounter()),
                        "photo minimization replay and reads preserve committed state");
                    Check(Convert.ToInt64(await Scalar("""
                        SELECT COUNT(*) FROM c06_privacy_request WHERE tenant_id=@t AND request_id=@q AND disposition_state='pending'
                        """,("t",t),("q",q)))==1,"photo minimization not final legal disposition");
                    using(var response=await photoSubjectWire.Send(photoRead,photoReadFields,tokens[3],browser:true))
                        Check(response.StatusCode==HttpStatusCode.Unauthorized&&string.IsNullOrEmpty(await response.Content.ReadAsStringAsync(ct)),"photo minimization HTTP withdrawn receipt denied");
                    Environment.SetEnvironmentVariable(receiptHttp,null);
                    using(var response=await photoSubjectWire.Send(photoRead,photoReadFields,tokens[3]))
                        Check(response.StatusCode==HttpStatusCode.NotFound,"photo minimization HTTP receipt deactivated after mapping");
                    Console.WriteLine($"PASS C06-11 PHOTO MINIMIZATION FLOW MYSQL checks={checks}; genuine isolated MFA and photo-only effect");
                }
                finally
                {
                    foreach(var photoSensitive in new[]{previousCipher,previousPhoto,photoMac})CryptographicOperations.ZeroMemory(photoSensitive);
                }
                return;
            }
            var scope=new C06PrivacyReviewScope(TenantId.From(new Guid(t,true)),TenantActorId.From(new Guid(accounts[3],true)),request,"rectify","profile");
            var binding=new C06ProfileRectificationBinding(scope,new(plan,1),new(targetId,1),handler,approved,verified,replacement,
                new DateTimeOffset(DateTime.SpecifyKind(previousTime,DateTimeKind.Utc)),previousState);
            const string corrected="Synthetic Corrected";
            var preferenceMode=Environment.GetEnvironmentVariable("C06_RECT_PREFERENCE")??"name";
            C06ProfileRectificationPreferencePatch? preferencePatch=preferenceMode switch
            {
                "name"=>null,
                "language"=>new(C06ProfileRectificationPreference.Language,"en"),
                "timezone"=>new(C06ProfileRectificationPreference.TimeZone,"UTC"),
                _=>throw new InvalidOperationException("Unknown isolated rectification preference.")
            };
            var envelope=(preferencePatch is null?
                C06ProfileRectificationReplacementEnvelope.Seal(rectKeys[1],1,binding,corrected):
                C06ProfileRectificationReplacementEnvelope.SealPreference(rectKeys[1],1,binding,preferencePatch))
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
                Check(json.RootElement.GetProperty("displayName").GetString()==(preferenceMode=="name"?corrected:"Synthetic Original")&&
                    json.RootElement.GetProperty("language").GetString()==(preferenceMode=="language"?"en":"es-HN")&&
                    json.RootElement.GetProperty("timeZone").GetString()==(preferenceMode=="timezone"?"UTC":"America/Tegucigalpa")&&json.RootElement.GetProperty("hasPhoto").GetBoolean(),
                    preferenceMode=="name"?"rectification only approved name changes":"rectification only approved preference changes "+preferenceMode);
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
                if(preferenceMode=="name")Console.WriteLine($"PASS C06-11 RECTIFICATION FLOW MYSQL checks={checks}; actual isolated MFA and category effect");
                else Console.WriteLine($"PASS C06-11 RECTIFICATION PREFERENCE FLOW MYSQL field={preferenceMode} checks={checks}; actual isolated MFA and exact preference effect");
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
