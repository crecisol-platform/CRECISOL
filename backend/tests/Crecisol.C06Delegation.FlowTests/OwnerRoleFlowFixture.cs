using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Crecisol.Api.Contracts;
using Crecisol.Application.Identity;
using Crecisol.CredentialSecurity;
using Crecisol.Infrastructure.Identity;
using MySqlConnector;

namespace Crecisol.C06Delegation.FlowTests;

internal static class OwnerRoleFlowFixture
{
    internal static async Task Run()
    {
        static MySqlConnectionStringBuilder Isolated(string variable,string principal)
        {
            var cfg=new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable(variable)
                ??throw new InvalidOperationException("Disposable owner role fixture DSN required."));
            if(cfg.Server!="127.0.0.1"||cfg.Database!="crecisol_c05"||cfg.UserID!=principal||cfg.Port is 0 or 3306)
                throw new InvalidOperationException("Only isolated owner role fixture allowed.");
            return cfg;
        }
        var fixture=Isolated("C06_OWNER_ROLE_FIXTURE_DSN","c06_owner_role_fixture");
        var runtime=Isolated("C06_OWNER_ROLE_FLOW_DSN","c06_owner_role_flow");
        var rollback=Isolated("C06_OWNER_ROLE_ROLLBACK_DSN","c06_owner_role_rollback");
        if(fixture.Port!=runtime.Port||fixture.Port!=rollback.Port)throw new InvalidOperationException("Owner role fixture port mismatch.");
        await using var db=new MySqlConnection(fixture.ConnectionString);await db.OpenAsync();
        static Guid Id(string hex)=>new(Convert.FromHexString(string.Concat(Enumerable.Repeat(hex,16))),true);
        static byte[] Key(Guid id)=>id.ToByteArray(true);
        static string Hex(byte[] bytes)=>Convert.ToHexString(bytes);
        var t=Key(Id("11"));var foreign=Key(Id("22"));
        var owner=Key(Id("31"));var member=Key(Id("41"));var employee=Key(Id("32"));var employeeMember=Key(Id("42"));
        var factor=Key(Guid.NewGuid());var employeeFactor=Key(Guid.NewGuid());
        var seed=TotpSha1Verifier.GenerateSeed();var employeeSeed=TotpSha1Verifier.GenerateSeed();
        var tokens=Enumerable.Range(0,3).Select(_=>Hex(RandomNumberGenerator.GetBytes(32))).ToArray();
        var tokenKey=RandomNumberGenerator.GetBytes(32);var encryption=RandomNumberGenerator.GetBytes(32);
        var login=RandomNumberGenerator.GetBytes(32);var mailbox=RandomNumberGenerator.GetBytes(32);
        var ct=CancellationToken.None;int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 OWNER ROLE FLOW FAIL "+label);
            Interlocked.Increment(ref checks);Console.WriteLine("PASS C06-11 OWNER ROLE FLOW "+label);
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
        async Task Factor(byte[] account,byte[] factorId,byte[] secret)
        {
            var nonce=RandomNumberGenerator.GetBytes(12);var cipher=new byte[secret.Length];var tag=new byte[16];
            try
            {
                using(var aes=new AesGcm(encryption,16))
                    aes.Encrypt(nonce,secret,cipher,tag,Encoding.UTF8.GetBytes("C05/operational/v1/factor:"+Hex(account)+Hex(factorId)));
                Check(await Exec("""
                    INSERT INTO c05_identity_mfa_factor
                    (account_id,factor_id,factor_kind,protected_secret,secret_nonce,secret_tag,key_version,factor_state,enrolled_at_utc)
                    VALUES(@a,@f,1,@cipher,@nonce,@tag,1,1,UTC_TIMESTAMP(6)-INTERVAL 2 MINUTE)
                    """,("a",account),("f",factorId),("cipher",cipher),("nonce",nonce),("tag",tag))==1,"isolated TOTP factor");
            }
            finally{CryptographicOperations.ZeroMemory(cipher);}
        }
        async Task Session(byte[] account,byte[] membership,byte[] factorId,string token)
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
                    """,("t",t),("s",session),("a",account),("m",membership),("h",hash),("f",factorId))==1,
                    "actual current isolated session");
            }
            finally{CryptographicOperations.ZeroMemory(hash);}
        }
        var authority=Id("91");var approval=Id("96");var staleAuthority=Id("92");var staleApproval=Id("97");
        var role=Id("66");var staleRole=Id("67");
        const string prepare="owner/roles/prepare",confirm="owner/roles/confirm",catalog="owner/roles/catalog";
        var jsonOptions=new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Dictionary<string,string> Intent(Guid id,string code,string command,string revision,Guid? au=null,Guid? ap=null)=>new(StringComparer.Ordinal)
        {
            ["authorityId"]=(au??authority).ToString("D"),["approvalReference"]=(ap??approval).ToString("D"),
            ["authorityRevision"]="1",["entitlementRevision"]="1",["roleId"]=id.ToString("D"),["roleCode"]=code,
            ["command"]=command,["expectedRevision"]=revision
        };
        static Dictionary<string,string> Change(Dictionary<string,string> input,string key,string value)=>
            new(input,StringComparer.Ordinal){[key]=value};
        static Dictionary<string,string> Confirm(Dictionary<string,string> input,string challenge,string code)=>
            new(input,StringComparer.Ordinal){["challenge"]=challenge,["code"]=code};
        string Code()=>TotpSha1Verifier.ComputeCode(seed,TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow));
        async Task<long> Events()=>Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_owner_role_event"));
        async Task<long> Consumed()=>Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_owner_role_confirmation WHERE consumed_at_utc IS NOT NULL"));
        async Task<long> SuccessAudits()=>Convert.ToInt64(await Scalar("""
            SELECT COUNT(*) FROM c05_identity_audit WHERE tenant_id=@t AND actor_account_id=@a
              AND action_code='owner/roles/confirm' AND outcome_code=1
            """,("t",t),("a",owner)));
        async Task<object?> Accepted()=>await Scalar("""
            SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f
            """,("a",owner),("f",factor));
        // Numeric providers can represent BIGINT as Int64 or UInt64. Never
        // infer persistence success from the CLR boxing type. Verify values
        // and exact durable relationships instead; fail on null or overflow.
        async Task<long> AcceptedStep()
        {
            var raw=await Accepted();
            if(raw is null or DBNull)throw new InvalidOperationException("Committed owner TOTP step missing.");
            var value=Convert.ToInt64(raw,CultureInfo.InvariantCulture);
            if(value<=0)throw new InvalidOperationException("Invalid committed owner TOTP step.");
            return value;
        }
        async Task VerifyCommit(Guid roleId,long revision,long expectedStep,long expectedEvents,long expectedAudits,string label)
        {
            var events=await Events();var consumed=await Consumed();var audits=await SuccessAudits();
            Check(events==expectedEvents,"exact committed role event count");
            Check(consumed==expectedEvents,"exact committed confirmation count");
            Check(audits==expectedAudits,"exact committed owner success audit count");
            Check(await AcceptedStep()==expectedStep,"exact numeric committed TOTP step");
            Check(Convert.ToInt64(await Scalar("""
                SELECT COUNT(*) FROM c06_owner_role_event e
                JOIN c06_owner_role_confirmation p ON p.tenant_id=e.tenant_id AND p.challenge_hmac=e.challenge_hmac
                JOIN c05_identity_mfa_factor f ON f.account_id=p.owner_account_id AND f.factor_id=p.factor_id
                JOIN c06_delegation_role r ON r.tenant_id=e.tenant_id AND r.role_id=e.role_id
                WHERE e.tenant_id=@t AND e.role_id=@r AND e.revision=@revision
                  AND p.owner_account_id=@a AND p.owner_membership_id=@m AND p.factor_id=@f
                  AND p.role_id=e.role_id AND p.role_code=r.role_code AND p.expected_revision+1=e.revision
                  AND p.consumed_at_utc=e.recorded_at_utc AND p.accepted_step=@step
                  AND f.last_accepted_step=p.accepted_step AND r.revision=e.revision
                  AND ((e.revision=1 AND r.created_at_utc=e.recorded_at_utc AND r.retired_at_utc IS NULL)
                    OR (e.revision=2 AND r.retired_at_utc=e.recorded_at_utc))
                """,("t",t),("r",Key(roleId)),("revision",revision),("a",owner),("m",member),
                ("f",factor),("step",expectedStep)))==1,label);
        }
        async Task<(long Step,string Value)> FreshCode(long previous)
        {
            // Leave enough time for real rollback/retry and avoid the rare
            // adjacent-step six-digit collision in synthetic fixture seeds.
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(95));
            while(true)
            {
                var utc=DateTimeOffset.UtcNow;var step=TotpSha1Verifier.StepAt(utc);
                var value=TotpSha1Verifier.ComputeCode(seed,step);
                if(step>previous&&utc.ToUnixTimeSeconds()%TotpSha1Verifier.IntervalSeconds<20&&
                   value!=TotpSha1Verifier.ComputeCode(seed,step+1)&&
                   (previous<0||value!=TotpSha1Verifier.ComputeCode(seed,previous)))
                    return (step,value);
                await Task.Delay(TimeSpan.FromMilliseconds(250),limit.Token);
            }
        }
        try
        {
            await Exec("""
                INSERT INTO c04_verified_tenant_host
                VALUES('owner-a.example.test',@t,2,2,1,UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,
                     UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 DAY),
                      ('owner-b.example.test',@u,2,2,1,UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,
                     UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 DAY)
                """,("t",t),("u",foreign));
            await Factor(owner,factor,seed);await Factor(employee,employeeFactor,employeeSeed);
            await Session(owner,member,factor,tokens[0]);await Session(owner,member,factor,tokens[1]);
            await Session(employee,employeeMember,employeeFactor,tokens[2]);
            var termsHash=SHA256.HashData(Encoding.UTF8.GetBytes("Synthetic owner role terms"));
            await Exec("""
                INSERT INTO c05_identity_terms(tenant_id,terms_version,content_text,content_hash,published_at_utc,active)
                VALUES(@t,'owner-role-v1','Synthetic owner role terms',@h,UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,1)
                """,("t",t),("h",termsHash));
            foreach(var actor in new[]{owner,employee})
                await Exec("INSERT INTO c05_identity_terms_acceptance VALUES(@t,@a,'owner-role-v1',@h,UTC_TIMESTAMP(6))",
                    ("t",t),("a",actor),("h",termsHash));
            var crypto=new OperationalIdentityCrypto(new Argon2idPasswordHasher(PasswordHashingPolicy.Default,new KnownCompromisedPasswordScreen()));
            using var flow=new MySqlOperationalIdentityFlow(runtime.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox);
            using var rollbackFlow=new MySqlOperationalIdentityFlow(rollback.ConnectionString,tokenKey,encryption,login,crypto,new OperationalPasskeyCrypto(),mailbox);
            Task<OperationalIdentityResult> Call(string operation,Dictionary<string,string> fields,int who=0,
                string host="owner-a.example.test",MySqlOperationalIdentityFlow? target=null)=>
                (target??flow).ExecuteAsync(new(host,"::ffff:127.0.0.6",operation,fields,tokens[who]),ct);
            async Task Deny(string operation,Dictionary<string,string> fields,string label,int who=0,string host="owner-a.example.test")
            {
                var result=await Call(operation,fields,who,host);
                Check(!result.Allowed&&result.Value is null,label);
            }
            async Task<string> Prepare(Dictionary<string,string> fields,int who=0)
            {
                var result=await Call(prepare,fields,who);
                Check(result.Allowed&&result.Value is not null,"actual locked role preparation");
                var json=JsonSerializer.SerializeToElement(result.Value,jsonOptions);
                Check(json.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal)
                    .SetEquals(new[]{"challenge","expiresAtUtc"}),"preparation exact minimal receipt");
                var challenge=json.GetProperty("challenge").GetString();
                Check(challenge is {Length:64}&&challenge.All(Uri.IsHexDigit),"one-use opaque challenge");
                return challenge!;
            }
            void Receipt(OperationalIdentityResult result,string revision,string status,Guid? expectedRole=null)
            {
                Check(result.Allowed&&result.Value is not null,"actual committed role receipt "+status);
                var json=JsonSerializer.SerializeToElement(result.Value,jsonOptions);
                Check(json.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal)
                    .SetEquals(new[]{"roleId","revision","status"})&&json.GetProperty("roleId").GetGuid()==(expectedRole??role)&&
                    json.GetProperty("revision").GetString()==revision&&json.GetProperty("status").GetString()==status,
                    "exact minimal role receipt "+status);
            }

            var create=Intent(role,"tenant-viewer","create","0");
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED",null);
            await Deny(prepare,create,"role composition disabled by default");
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED","true");
            await Deny(prepare,create,"employee cannot borrow owner authority",who:2);
            await Deny(prepare,create,"foreign host cannot use owner session",host:"owner-b.example.test");
            await Deny(prepare,Change(create,"tenantId",Id("22").ToString("D")),"tenant selector rejected");
            await Deny(prepare,Change(create,"roleCode","tenant-owner"),"owner role cannot be minted");
            await Deny(prepare,Change(create,"authorityRevision","01"),"noncanonical authority revision denied");
            await Deny(prepare,Change(create,"approvalReference",Guid.NewGuid().ToString("D")),"unregistered approval denied");
            await Deny(prepare,Intent(Id("68"),"tenant-staff","create","0"),"existing role code cannot be duplicated");
            await using(var wire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
            {
                using var response=await wire.Send(prepare,create,tokens[0],host:"owner-a.example.test");
                Check(response.StatusCode==HttpStatusCode.NotFound,"owner role preparation not registered in HTTP");
                using var catalogResponse=await wire.Send(catalog,new Dictionary<string,string>(),tokens[0],host:"owner-a.example.test");
                Check(catalogResponse.StatusCode==HttpStatusCode.NotFound,"owner role catalog HTTP disabled by default");
            }
            // Explicit transport opt-in is independent of writer authority.
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED","true");
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED",null);
            await using(var writerDisabled=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
            {
                using var response=await writerDisabled.Send(prepare,create,tokens[0],host:"owner-a.example.test");
                Check(response.StatusCode==HttpStatusCode.NotFound,"HTTP opt-in alone cannot enable owner writer");
                using var catalogResponse=await writerDisabled.Send(catalog,new Dictionary<string,string>(),tokens[0],host:"owner-a.example.test");
                Check(catalogResponse.StatusCode==HttpStatusCode.NotFound,"catalog requires owner writer flag too");
            }
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED","true");
            await using var ownerWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox);
            async Task<OperationalIdentityResult> OwnerHttp(string operation,Dictionary<string,string> fields,int who=0,bool browser=true)
            {
                using var response=await ownerWire.Send(operation,fields,tokens[who],host:"owner-a.example.test",browser:browser);
                Check(response.Headers.CacheControl is {NoStore:true,Private:true},"owner HTTP receipt never cacheable");
                if(response.StatusCode==HttpStatusCode.Unauthorized)
                {
                    Check((await response.Content.ReadAsByteArrayAsync()).Length==0,"owner HTTP denial is neutral");
                    return new(false);
                }
                Check(response.StatusCode==HttpStatusCode.OK,"actual owner HTTP "+operation);
                if(browser)Check(response.Headers.Contains("X-Crecisol-Session-Expires-At"),"owner HTTP preserves authenticated browser session");
                using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
                return new(true,json.RootElement.Clone());
            }
            async Task OwnerReject(Dictionary<string,string> fields,HttpStatusCode status,int who=0,
                string host="owner-a.example.test",bool csrf=true,string? origin=null,string? raw=null,string? extraHeader=null,string operation=prepare)
            {
                using var response=await ownerWire.Send(operation,fields,tokens[who],host:host,browser:true,csrf:csrf,
                    origin:origin,raw:raw,extraHeader:extraHeader);
                Check(response.StatusCode==status&&(await response.Content.ReadAsByteArrayAsync()).Length==0&&
                    response.Headers.CacheControl is {NoStore:true,Private:true},"closed owner HTTP rejection "+status);
            }
            // Registration is not enough: the per-operation gate is checked on
            // every request, including after a live writer/transport shutdown.
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED",null);
            await OwnerReject(create,HttpStatusCode.NotFound);
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED","true");
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED",null);
            await OwnerReject(create,HttpStatusCode.NotFound);
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED","true");
            await OwnerReject(create,HttpStatusCode.BadRequest,csrf:false);
            await OwnerReject(create,HttpStatusCode.BadRequest,origin:"https://untrusted.example.test");
            await OwnerReject(create,HttpStatusCode.BadRequest,extraHeader:"X-Tenant-Id");
            await OwnerReject(Change(create,"tenantId",Id("22").ToString("D")),HttpStatusCode.BadRequest);
            await OwnerReject(create,HttpStatusCode.BadRequest,raw:"{\"command\":\"create\",\"command\":\"retire\"}");
            await OwnerReject(create,HttpStatusCode.Unauthorized,who:2);
            await OwnerReject(create,HttpStatusCode.Unauthorized,host:"owner-b.example.test");
            var emptyFields=new Dictionary<string,string>(StringComparer.Ordinal);
            await OwnerReject(emptyFields,HttpStatusCode.Unauthorized,who:2,operation:catalog);
            await OwnerReject(emptyFields,HttpStatusCode.Unauthorized,host:"owner-b.example.test",operation:catalog);
            await OwnerReject(emptyFields,HttpStatusCode.BadRequest,csrf:false,operation:catalog);
            await OwnerReject(new Dictionary<string,string>{{"tenantId",Id("22").ToString("D")}},HttpStatusCode.BadRequest,operation:catalog);
            async Task<Dictionary<string,string>[]> RoleChoices(string? customCode=null)
            {
                var result=await OwnerHttp(catalog,customCode is null?emptyFields:new Dictionary<string,string>{{"roleCode",customCode}});
                Check(result.Allowed&&result.Value is JsonElement,"authorized owner role catalog receipt");
                var value=(JsonElement)result.Value!;
                Check(value.EnumerateObject().Select(p=>p.Name).SequenceEqual(new[]{"items"}),"catalog has only bounded choices");
                var choices=value.GetProperty("items").EnumerateArray().Select(row=>row.EnumerateObject()
                    .ToDictionary(p=>p.Name,p=>p.Value.GetString()!,StringComparer.Ordinal)).ToArray();
                Check(choices.Length<=(customCode is null?3:1)&&
                    (customCode is null||choices.All(x=>x["roleCode"]==customCode))&&
                    choices.Select(x=>x["roleCode"]).Distinct(StringComparer.Ordinal).Count()==choices.Length&&
                    choices.All(x=>x.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(create.Keys)),
                    "catalog exposes only exact distinct role intents");
                return choices;
            }
            var choicesBefore=await RoleChoices();
            Check(choicesBefore.Length==3&&
                choicesBefore.Single(x=>x["roleCode"]=="tenant-staff")["command"]=="retire"&&
                choicesBefore.Single(x=>x["roleCode"]=="tenant-viewer")["command"]=="create"&&
                choicesBefore.Single(x=>x["roleCode"]=="tenant-viewer")["roleId"]!=role.ToString("D")&&
                choicesBefore.Single(x=>x["roleCode"]=="tenant-branch-manager")["command"]=="create",
                "catalog offers authorized create and retire without foreign role selectors");
            Check(await Events()==0&&await Consumed()==0&&await Accepted() is DBNull&&
                Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_owner_role_confirmation"))==0,
                "catalog never prepares or consumes MFA or appends role event");
            // Test closed projection separately from the real SQL writer.
            // A valid session envelope cannot launder an unexpected payload.
            var shapeNow=DateTimeOffset.UtcNow;
            var envelope=new OperationalIdentityResult(true,new C06OwnerAdminPreparation(new string('A',64),shapeNow.AddMinutes(1)))
                {SessionExpiresAtUtc=shapeNow.AddMinutes(2),SessionIdleMinutes=30};
            Check(C06OwnerAdminHttpContract.TryApply(prepare,create,envelope,out var safeProof)&&safeProof.Allowed,
                "owner projection accepts bounded typed proof");
            foreach(var value in new object[]{new {challenge=new string('A',64),expiresAtUtc=shapeNow.AddMinutes(1),secret="not-public"},
                new C06OwnerAdminPreparation("short",shapeNow.AddMinutes(1)),
                new C06OwnerAdminPreparation(new string('A',64),shapeNow.AddSeconds(-1)),
                new C06OwnerAdminPreparation(new string('A',64),shapeNow.AddMinutes(3))})
                Check(!C06OwnerAdminHttpContract.TryApply(prepare,create,envelope with {Value=value},out _),
                    "owner projection rejects untyped, malformed or out-of-window preparation");
            var choice=new C06OwnerRoleChoice(authority,approval,"1","1",role,"tenant-viewer","create","0");
            Check(C06OwnerAdminHttpContract.TryApply(catalog,emptyFields,envelope with {Value=new C06OwnerRoleCatalog([choice])},out var safeCatalog)&&safeCatalog.Allowed,
                "catalog projection accepts a bounded typed intent");
            foreach(var invalid in new object[]{new {items=new[]{new {roleId=role,privateDetail="not-public"}}},
                new C06OwnerRoleCatalog([choice,choice]),new C06OwnerRoleCatalog([choice with {RoleCode="tenant-owner"}]),
                new C06OwnerRoleCatalog([choice with {ExpectedRevision="1"}]),new C06OwnerRoleCatalog([choice with {EntitlementRevision="01"}]),
                new C06OwnerRoleCatalog([choice with {AuthorityId=Guid.Empty}]),new C06OwnerRoleCatalog([choice with {ApprovalReference=authority}])})
                Check(!C06OwnerAdminHttpContract.TryApply(catalog,emptyFields,envelope with {Value=invalid},out _),
                    "catalog projection rejects duplicate privileged malformed and untyped intent");
            var projectedIntent=Confirm(create,new string('A',64),"123456");
            Check(C06OwnerAdminHttpContract.TryApply(confirm,projectedIntent,envelope with {Value=new C06OwnerRoleReceipt(role,"1","created")},out var safeCommit)&&safeCommit.Allowed,
                "owner projection accepts exact typed committed receipt");
            foreach(var value in new object[]{new C06OwnerRoleReceipt(Guid.NewGuid(),"1","created"),new C06OwnerRoleReceipt(role,"2","retired"),new C06OwnerCeilingReceipt(Guid.NewGuid(),"1","issued"),new {accepted=true,privateDetail="not-public"}})
                Check(!C06OwnerAdminHttpContract.TryApply(confirm,projectedIntent,envelope with {Value=value},out _),
                    "owner projection rejects wrong identity, command or receipt type");
            Check(C06OwnerAdminHttpContract.TryApply(confirm,projectedIntent,new(false,new {privateDetail="not-public"}),out var denied)&&
                !denied.Allowed&&denied.Value is null,"owner projection strips denied payload");
            var httpProof=await OwnerHttp(prepare,create);
            Check(httpProof.Allowed&&httpProof.Value is JsonElement,"owner browser prepare yields typed projected receipt");
            var proofJson=(JsonElement)httpProof.Value!;
            Check(proofJson.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal)
                .SetEquals(new[]{"challenge","expiresAtUtc"})&&proofJson.GetProperty("expiresAtUtc").GetDateTimeOffset()>DateTimeOffset.UtcNow,
                "owner HTTP preparation exposes only exact challenge and expiry");
            var challenge=proofJson.GetProperty("challenge").GetString()!;
            Check(challenge.Length==64&&challenge.All(Uri.IsHexDigit),"owner HTTP challenge opaque");
            await OwnerReject(Confirm(create,challenge,new string('A',32)),HttpStatusCode.BadRequest,operation:confirm);
            Check(await Events()==0&&await Consumed()==0&&await Accepted() is DBNull,"preparation creates no role or MFA effect");
            await Deny(confirm,Confirm(create,challenge,Code()),"another session cannot consume exact challenge",who:1);
            await Deny(confirm,Confirm(Change(create,"roleId",Guid.NewGuid().ToString("D")),challenge,Code()),"challenge cannot substitute role id");
            await Deny(confirm,Confirm(Change(create,"roleCode","tenant-branch-manager"),challenge,Code()),"challenge cannot substitute role code");
            await Deny(confirm,Confirm(create,Hex(RandomNumberGenerator.GetBytes(32)),Code()),"unregistered challenge denied");
            var badCode=Enumerable.Range(0,100).Select(n=>n.ToString("D6",CultureInfo.InvariantCulture))
                .First(code=>Enumerable.Range(-2,5).All(delta=>code!=TotpSha1Verifier.ComputeCode(seed,TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow)+delta)));
            await Deny(confirm,Confirm(create,challenge,badCode),"incorrect TOTP denied");
            Check(await Accepted() is DBNull&&await Consumed()==0&&await Events()==0,"denials preserve factor and role state");
            var first=await FreshCode(-1);var firstCode=first.Value;bool lateFailure=false;
            var beforeAudits=await SuccessAudits();
            try{await Call(confirm,Confirm(create,challenge,firstCode),target:rollbackFlow);}
            catch(MySqlException ex) when(ex.Number==1142&&ex.Message.Contains("c06_owner_role_event",StringComparison.Ordinal))
            {lateFailure=true;}
            Check(lateFailure,"real event insert privilege failure after MFA");
            Check(await Accepted() is DBNull&&await Consumed()==0&&await Events()==0&&await SuccessAudits()==beforeAudits,
                "late failure rolls back MFA, confirmation, role event and successful audit");
            Check(Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_delegation_role WHERE tenant_id=@t AND role_id=@r",("t",t),("r",Key(role))))==0,
                "failed event cannot leave partial role");
            Receipt(await OwnerHttp(confirm,Confirm(create,challenge,firstCode)),"1","created");
            await OwnerReject(Confirm(create,challenge,firstCode),HttpStatusCode.Unauthorized,operation:confirm);
            await VerifyCommit(role,1,first.Step,1,beforeAudits+1,"role, proof, fresh MFA and audit commit atomically");
            await Deny(confirm,Confirm(create,challenge,firstCode),"role creation replay denied");
            await Deny(prepare,create,"existing role cannot be recreated");
            var retire=(await RoleChoices()).Single(x=>x["roleCode"]=="tenant-viewer");
            Check(retire["roleId"]==role.ToString("D")&&retire["command"]=="retire"&&retire["expectedRevision"]=="1"&&
                retire["authorityId"]==authority.ToString("D")&&retire["approvalReference"]==approval.ToString("D"),
                "catalog now offers exact authorized retirement");
            var retirement=( (JsonElement)(await OwnerHttp(prepare,retire)).Value! ).GetProperty("challenge").GetString()!;
            await Deny(confirm,Confirm(retire,retirement,firstCode),"TOTP from previous successful operation cannot be reused");
            var second=await FreshCode(await AcceptedStep());
            Receipt(await OwnerHttp(confirm,Confirm(retire,retirement,second.Value),browser:false),"2","retired");
            Check(second.Step>first.Step,"retirement step strictly advances");
            await VerifyCommit(role,2,second.Step,2,beforeAudits+2,"retirement uses separate consumed MFA and immutable event");
            await Deny(prepare,retire,"retirement cannot repeat");
            await Deny(prepare,create,"retired role id cannot revive");
            await Deny(prepare,Intent(Guid.NewGuid(),"tenant-viewer","create","0"),"retired role code cannot recycle");
            Check((await RoleChoices()).All(x=>x["roleCode"]!="tenant-viewer"),"catalog omits terminal role permanently");
            var stale=Intent(staleRole,"tenant-branch-manager","create","0",staleAuthority,staleApproval);
            var staleChallenge=await Prepare(stale);
            Check(await Exec("""
                UPDATE c06_owner_admin_authority SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6)
                WHERE tenant_id=@t AND authority_id=@id AND revision=1
                """,("t",t),("id",Key(staleAuthority)))==1,"independent approval withdrawn after preparation");
            await Deny(confirm,Confirm(stale,staleChallenge,Code()),"withdrawn approval invalidates pending confirmation");
            Check(await Events()==2&&await Consumed()==2,"withdrawal cannot consume proof or create role");
            var branchChoice=(await RoleChoices()).Single(x=>x["roleCode"]=="tenant-branch-manager");
            Check(branchChoice["command"]=="create"&&branchChoice["authorityId"]==authority.ToString("D")&&
                branchChoice["approvalReference"]==approval.ToString("D"),
                "catalog excludes withdrawn authority and uses only live approval");

            // Two separately authenticated sessions prepare the same absent
            // key. The real C05 factor replay lock and role CAS must permit
            // at most one committed transition, never two success audits.
            var race=Intent(staleRole,"tenant-branch-manager","create","0");
            var raceA=await Prepare(race);
            var raceB=await Prepare(race,1);
            var latest=await AcceptedStep();
            var raceProof=await FreshCode(latest);
            var raceCode=raceProof.Value;
            async Task<bool> Attempt(string challengeValue,int who)
            {
                try
                {
                    var result=await Call(confirm,Confirm(race,challengeValue,raceCode),who);
                    if(!result.Allowed)
                    {
                        Check(result.Value is null,"concurrent loser receives no role receipt");
                        return false;
                    }
                    Receipt(result,"1","created",staleRole);
                    return true;
                }
                catch(MySqlException ex) when(ex.Number is 1213 or 1205)
                {
                    // A losing lock victim must roll back; verify durable
                    // state below instead of retrying a sensitive mutation.
                    return false;
                }
            }
            var outcomes=await Task.WhenAll(Attempt(raceA,0),Attempt(raceB,1));
            Check(outcomes.Count(x=>x)==1,"concurrent owner sessions have exactly one winner");
            Check(raceProof.Step>latest,"concurrent step strictly advances");
            await VerifyCommit(staleRole,1,raceProof.Step,3,beforeAudits+3,"concurrent role CAS commits exactly one proof event and audit");
            Check(Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_delegation_role WHERE tenant_id=@t AND role_id=@r AND revision=1",("t",t),("r",Key(staleRole))))==1,
                "concurrent role CAS creates exactly one active role");
            Check(Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_delegation_role WHERE tenant_id=@u AND role_id=@r AND revision=1",("u",foreign),("r",Key(role))))==1,
                "colliding foreign role unchanged");
            // Additional complete custom lifecycle; preserve the three legacy events.
            const string customCode="tenant-custom-operaciones";
            var customFields=new Dictionary<string,string>{{"roleCode",customCode}};
            await OwnerReject(customFields,HttpStatusCode.Unauthorized,who:2,operation:catalog);
            await OwnerReject(customFields,HttpStatusCode.Unauthorized,host:"owner-b.example.test",operation:catalog);
            await OwnerReject(new Dictionary<string,string>{{"roleCode","tenant-admin"}},HttpStatusCode.BadRequest,operation:catalog);
            await OwnerReject(new Dictionary<string,string>{{"roleCode","tenant-custom-Admin"}},HttpStatusCode.BadRequest,operation:catalog);
            var customChoice=(await RoleChoices(customCode)).Single();
            Check(customChoice["command"]=="create"&&customChoice["expectedRevision"]=="0"&&
                (await RoleChoices()).All(x=>x["roleCode"]!=customCode),"custom role discovery exact and not an unbounded directory");
            var customId=Guid.Parse(customChoice["roleId"]);
            var customChallenge=((JsonElement)(await OwnerHttp(prepare,customChoice)).Value!).GetProperty("challenge").GetString()!;
            await Deny(confirm,Confirm(Change(customChoice,"roleCode","tenant-custom-otro"),customChallenge,Code()),"custom code substitution cannot consume MFA");
            var customProof=await FreshCode(await AcceptedStep());
            Receipt(await OwnerHttp(confirm,Confirm(customChoice,customChallenge,customProof.Value)),"1","created",customId);
            await VerifyCommit(customId,1,customProof.Step,4,beforeAudits+4,"custom role created with independent approval and consumed MFA");
            var customRetire=(await RoleChoices(customCode)).Single();
            Check(customRetire["roleId"]==customId.ToString("D")&&customRetire["command"]=="retire","custom role retirement exact identity");
            var customRetireChallenge=((JsonElement)(await OwnerHttp(prepare,customRetire)).Value!).GetProperty("challenge").GetString()!;
            var customRetireProof=await FreshCode(await AcceptedStep());
            Receipt(await OwnerHttp(confirm,Confirm(customRetire,customRetireChallenge,customRetireProof.Value)),"2","retired",customId);
            await VerifyCommit(customId,2,customRetireProof.Step,5,beforeAudits+5,"custom role retirement commits separately and preserves history");
            Check((await RoleChoices(customCode)).Length==0,"retired custom role is terminal");
            await Deny(prepare,customChoice,"custom role cannot revive");
            Check(Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_delegation_grant"))==0,"role administration grants no private access");
            Check(await Exec("""
                UPDATE c06_owner_admin_authority SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6)
                WHERE tenant_id=@t AND authority_id=@id AND revision=1
                """,("t",t),("id",Key(authority)))==1,"fixture withdraws final independent role approval");
            Check((await RoleChoices()).Length==0&&(await RoleChoices(customCode)).Length==0&&await Events()==5&&await Consumed()==5&&await AcceptedStep()==customRetireProof.Step,
                "catalog without live approval returns no choices and changes no authority or MFA");
            await OwnerReject(retire,HttpStatusCode.Unauthorized,operation:prepare);
            Console.WriteLine($"PASS C06-11 OWNER ROLE FLOW MYSQL checks={checks}; real C05 MFA; isolated browser/bearer create/retire, rollback and audit; no normative route");
        }
        finally
        {
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED",null);
            foreach(var bytes in new[]{seed,employeeSeed,tokenKey,encryption,login,mailbox})
                CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
