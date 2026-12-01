using System.Diagnostics;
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

internal static class OwnerCeilingFlowFixture
{
    internal static async Task Run()
    {
        static MySqlConnectionStringBuilder Isolated(string variable,string principal)
        {
            var cfg=new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable(variable)
                ??throw new InvalidOperationException("Disposable owner ceiling fixture DSN required."));
            if(cfg.Server!="127.0.0.1"||cfg.Database!="crecisol_c05"||cfg.UserID!=principal||cfg.Port is 0 or 3306)
                throw new InvalidOperationException("Only isolated owner ceiling fixture allowed.");
            return cfg;
        }
        var fixture=Isolated("C06_OWNER_CEILING_FIXTURE_DSN","c06_owner_ceiling_fixture");
        var runtime=Isolated("C06_OWNER_CEILING_FLOW_DSN","c06_owner_ceiling_flow");
        var rollback=Isolated("C06_OWNER_CEILING_ROLLBACK_DSN","c06_owner_ceiling_rollback");
        if(fixture.Port!=runtime.Port||fixture.Port!=rollback.Port)throw new InvalidOperationException("Owner ceiling fixture port mismatch.");
        await using var db=new MySqlConnection(fixture.ConnectionString);await db.OpenAsync();
        static Guid Id(string hex)=>new(Convert.FromHexString(string.Concat(Enumerable.Repeat(hex,16))),true);
        static byte[] Key(Guid id)=>id.ToByteArray(true);
        static string Hex(byte[] bytes)=>Convert.ToHexString(bytes);
        var t=Key(Id("11"));var foreign=Key(Id("22"));
        var owner=Key(Id("31"));var member=Key(Id("41"));var employee=Key(Id("34"));var employeeMember=Key(Id("44"));
        var administrator=Key(Id("e1"));var administratorMember=Key(Id("e3"));
        var factor=Key(Guid.NewGuid());var employeeFactor=Key(Guid.NewGuid());
        var seed=TotpSha1Verifier.GenerateSeed();var employeeSeed=TotpSha1Verifier.GenerateSeed();
        var adminFactor=Key(Guid.NewGuid());var adminSeed=TotpSha1Verifier.GenerateSeed();
        var tokens=Enumerable.Range(0,4).Select(_=>Hex(RandomNumberGenerator.GetBytes(32))).ToArray();
        var tokenKey=RandomNumberGenerator.GetBytes(32);var encryption=RandomNumberGenerator.GetBytes(32);
        var login=RandomNumberGenerator.GetBytes(32);var mailbox=RandomNumberGenerator.GetBytes(32);
        var ct=CancellationToken.None;int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 OWNER CEILING FLOW FAIL "+label);
            Interlocked.Increment(ref checks);Console.WriteLine("PASS C06-11 OWNER CEILING FLOW "+label);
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

        const string prepare="owner/ceilings/prepare",confirm="owner/ceilings/confirm",ownerCatalog="owner/ceilings/catalog";
        var jsonOptions=new JsonSerializerOptions(JsonSerializerDefaults.Web);
        static string Expiry(int minutes)
        {
            var now=DateTimeOffset.UtcNow.AddMinutes(minutes);
            return new DateTimeOffset(now.UtcTicks-now.UtcTicks%10,TimeSpan.Zero).ToString("O",CultureInfo.InvariantCulture);
        }
        static Dictionary<string,string> Change(Dictionary<string,string> src,string key,string value)=>
            new(src,StringComparer.Ordinal){[key]=value};
        static Dictionary<string,string> Confirm(Dictionary<string,string> src,string challenge,string code)=>
            new(src,StringComparer.Ordinal){["challenge"]=challenge,["code"]=code};
        string Code()=>TotpSha1Verifier.ComputeCode(seed,TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow));
        async Task<long> Count(string sql,params (string,object)[] ps)=>Convert.ToInt64(await Scalar(sql,ps),CultureInfo.InvariantCulture);
        async Task<object?> Accepted()=>await Scalar("SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f",("a",owner),("f",factor));
        async Task<long> Events()=>await Count("SELECT COUNT(*) FROM c06_owner_ceiling_event");
        async Task<long> Consumed()=>await Count("SELECT COUNT(*) FROM c06_owner_ceiling_confirmation WHERE consumed_at_utc IS NOT NULL");
        async Task<long> Audits()=>await Count("SELECT COUNT(*) FROM c05_identity_audit WHERE tenant_id=@t AND actor_account_id=@a AND action_code='owner/ceilings/confirm' AND outcome_code=1",("t",t),("a",owner));
        async Task<long> Children()=>await Count("SELECT COUNT(*) FROM c06_delegation_ceiling WHERE actor_membership_id=@m",("m",administratorMember));
        async Task Verify(Guid ev,long revision,long step,long expected)
        {
            Check(await Events()==expected&&await Consumed()==expected&&await Audits()==expected,"one durable event, proof and success audit per transition");
            Check(Convert.ToInt64(await Accepted(),CultureInfo.InvariantCulture)==step,"committed exact fresh TOTP step");
            Check(await Count("""
                SELECT COUNT(*) FROM c06_owner_ceiling_event e
                JOIN c06_owner_ceiling_confirmation p ON p.tenant_id=e.tenant_id AND p.challenge_hmac=e.challenge_hmac
                JOIN c06_delegation_ceiling c ON c.tenant_id=e.tenant_id AND c.actor_membership_id=e.recipient_membership_id
                    AND c.branch_id=e.branch_id AND c.resource_id=e.resource_id AND c.action_id=e.action_id
                WHERE e.tenant_id=@t AND e.event_id=@e AND e.recipient_membership_id=@m
                    AND p.owner_account_id=@a AND p.owner_membership_id=@om AND p.factor_id=@f
                    AND p.consumed_at_utc=e.recorded_at_utc AND p.accepted_step=@step
                    AND e.revision=@rev AND c.revision=e.revision AND c.may_assign=1 AND c.may_revoke=0
                    AND ((e.revision=1 AND c.valid_from_utc=e.recorded_at_utc AND c.valid_until_utc=p.ceiling_until_utc AND c.revoked_at_utc IS NULL)
                        OR (e.revision=2 AND c.revoked_at_utc=e.recorded_at_utc AND p.prior_issue_event_id IS NOT NULL))
                """,("t",t),("e",Key(ev)),("m",administratorMember),("a",owner),("om",member),("f",factor),("step",step),("rev",revision))==1,
                "event proof exact child and factor provenance committed");
        }
        async Task<(long Step,string Value)> FreshCode(byte[] factorSeed,long previous)
        {
            // Leave enough time for real rollback/retry and avoid the rare
            // adjacent-step six-digit collision in synthetic fixture seeds.
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(95));
            while(true)
            {
                var utc=DateTimeOffset.UtcNow;var step=TotpSha1Verifier.StepAt(utc);
                var value=TotpSha1Verifier.ComputeCode(factorSeed,step);
                if(step>previous&&utc.ToUnixTimeSeconds()%TotpSha1Verifier.IntervalSeconds<20&&
                   value!=TotpSha1Verifier.ComputeCode(factorSeed,step+1)&&
                   (previous<0||value!=TotpSha1Verifier.ComputeCode(factorSeed,previous)))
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
            await Factor(administrator,adminFactor,adminSeed);await Session(administrator,administratorMember,adminFactor,tokens[3]);
            var termsHash=SHA256.HashData(Encoding.UTF8.GetBytes("Synthetic owner ceiling terms"));
            await Exec("""
                INSERT INTO c05_identity_terms(tenant_id,terms_version,content_text,content_hash,published_at_utc,active)
                VALUES(@t,'owner-ceiling-v1','Synthetic owner ceiling terms',@h,UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,1)
                """,("t",t),("h",termsHash));
            foreach(var actor in new[]{owner,employee,administrator})
                await Exec("INSERT INTO c05_identity_terms_acceptance VALUES(@t,@a,'owner-ceiling-v1',@h,UTC_TIMESTAMP(6))",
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
                Check(result.Allowed&&result.Value is not null,"actual owner ceiling preparation");
                var json=JsonSerializer.SerializeToElement(result.Value,jsonOptions);
                Check(json.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal)
                    .SetEquals(new[]{"challenge","expiresAtUtc"}),"exact opaque preparation receipt");
                var challenge=json.GetProperty("challenge").GetString();
                Check(challenge is {Length:64}&&challenge.All(Uri.IsHexDigit),"one-use challenge");
                return challenge!;
            }
            Guid Receipt(OperationalIdentityResult result,string revision,string status)
            {
                Check(result.Allowed&&result.Value is not null,"actual committed ceiling "+status);
                var json=JsonSerializer.SerializeToElement(result.Value,jsonOptions);
                var ev=json.GetProperty("eventId").GetGuid();
                Check(ev!=Guid.Empty&&json.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal)
                    .SetEquals(new[]{"eventId","revision","status"})&&json.GetProperty("revision").GetString()==revision&&
                    json.GetProperty("status").GetString()==status,"exact ceiling event receipt "+status);
                return ev;
            }
            var issue=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["authorityId"]=Id("91").ToString("D"),["approvalReference"]=Id("96").ToString("D"),
                ["authorityRevision"]="1",["entitlementRevision"]="1",["command"]="issue",["expectedRevision"]="0",
                ["branchId"]=Id("71").ToString("D"),["resourceId"]=Id("73").ToString("D"),
                ["membershipId"]=Id("e3").ToString("D"),["membershipRevision"]="1",["accountRevision"]="1",
                ["mayAssign"]="true",["mayRevoke"]="false",["expiresAtUtc"]=Expiry(15),
                ["rootApprovalReference"]=Id("9a").ToString("D"),["sourceGrantId"]=Id("9c").ToString("D"),
                ["sourceRevision"]="1",["priorIssueEventId"]="none"
            };
            var read=new Dictionary<string,string>{{"branchId",issue["branchId"]},{"resourceId",issue["resourceId"]}};
            var inspect=new Dictionary<string,string>(read){{"membershipId",Id("44").ToString("D")},{"roleId",Id("61").ToString("D")}};
            var assign=new Dictionary<string,string>(inspect)
            {
                ["command"]="assign",["roleRevision"]="1",["membershipRevision"]="1",["ceilingRevision"]="1",
                ["grantRevision"]="0",["expiresAtUtc"]=Expiry(5),["reason"]="Synthetic bounded subordinate grant"
            };
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_DELEGATION_LAB_ENABLED","true");
            await Deny(prepare,issue,"writer disabled by default");
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED","true");
            await Deny(prepare,issue,"administrator cannot borrow owner approval",who:3);
            await Deny(prepare,issue,"ordinary employee cannot issue",who:2);
            await Deny(prepare,issue,"foreign host cannot use owner session",host:"owner-b.example.test");
            await Deny(prepare,Change(issue,"membershipId",Id("44").ToString("D")),"ordinary recipient cannot acquire ceiling");
            await Deny(prepare,Change(issue,"mayRevoke","true"),"child cannot amplify root revocation authority");
            await Deny(prepare,Change(issue,"expiresAtUtc",Expiry(45)),"child cannot exceed root window");
            await Deny(prepare,Change(issue,"rootApprovalReference",Guid.NewGuid().ToString("D")),"invented root denied");
            await Deny(prepare,Change(issue,"sourceGrantId",Guid.NewGuid().ToString("D")),"substituted source denied");
            await Deny("delegation/inspect",inspect,"administrator own grant without child approval cannot delegate",who:3);
            await Deny("delegation/read",read,"recipient has no delegated access",who:2);
            await using(var disabledWire=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
            {
                using var response=await disabledWire.Send(prepare,issue,tokens[0],host:"owner-a.example.test");
                Check(response.StatusCode==HttpStatusCode.NotFound,"owner writer not registered in HTTP");
                using var catalogResponse=await disabledWire.Send(ownerCatalog,new Dictionary<string,string>{{"cursor","start"}},tokens[0],host:"owner-a.example.test");
                Check(catalogResponse.StatusCode==HttpStatusCode.NotFound,"owner ceiling catalog disabled by default");
            }
            // Explicit transport opt-in is independent of writer authority.
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED","true");
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED",null);
            await using(var writerDisabled=await DelegationWireFixture.Start(runtime.ConnectionString,flow,tokenKey,encryption,login,mailbox))
            {
                using var response=await writerDisabled.Send(prepare,issue,tokens[0],host:"owner-a.example.test");
                Check(response.StatusCode==HttpStatusCode.NotFound,"HTTP opt-in alone cannot enable owner writer");
                using var catalogResponse=await writerDisabled.Send(ownerCatalog,new Dictionary<string,string>{{"cursor","start"}},tokens[0],host:"owner-a.example.test");
                Check(catalogResponse.StatusCode==HttpStatusCode.NotFound,"owner ceiling catalog requires writer opt-in");
            }
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED","true");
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
            await OwnerReject(issue,HttpStatusCode.NotFound);
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED","true");
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED",null);
            await OwnerReject(issue,HttpStatusCode.NotFound);
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED","true");
            await OwnerReject(issue,HttpStatusCode.BadRequest,csrf:false);
            await OwnerReject(issue,HttpStatusCode.BadRequest,origin:"https://untrusted.example.test");
            await OwnerReject(issue,HttpStatusCode.BadRequest,extraHeader:"X-Tenant-Id");
            await OwnerReject(Change(issue,"tenantId",Id("22").ToString("D")),HttpStatusCode.BadRequest);
            await OwnerReject(issue,HttpStatusCode.BadRequest,raw:"{\"command\":\"create\",\"command\":\"retire\"}");
            await OwnerReject(issue,HttpStatusCode.Unauthorized,who:2);
            await OwnerReject(issue,HttpStatusCode.Unauthorized,host:"owner-b.example.test");
            var ceilingFields=new Dictionary<string,string>{{"cursor","start"}};
            await OwnerReject(ceilingFields,HttpStatusCode.Unauthorized,who:2,operation:ownerCatalog);
            await OwnerReject(ceilingFields,HttpStatusCode.Unauthorized,who:3,operation:ownerCatalog);
            await OwnerReject(ceilingFields,HttpStatusCode.Unauthorized,host:"owner-b.example.test",operation:ownerCatalog);
            await OwnerReject(ceilingFields,HttpStatusCode.BadRequest,csrf:false,operation:ownerCatalog);
            await OwnerReject(Change(ceilingFields,"tenantId",Id("22").ToString("D")),HttpStatusCode.BadRequest,operation:ownerCatalog);
            var catalogTimings=new List<double>();
            async Task<(Dictionary<string,string>[] Items,string? Cursor)> CeilingChoices(string cursor="start")
            {
                var timer=Stopwatch.StartNew();
                var result=await OwnerHttp(ownerCatalog,Change(ceilingFields,"cursor",cursor));
                catalogTimings.Add(timer.Elapsed.TotalMilliseconds);
                Check(result.Allowed&&result.Value is JsonElement,"authorized owner ceiling catalog receipt");
                var page=(JsonElement)result.Value!;
                Check(page.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{"items","nextCursor"}),
                    "owner ceiling page has only exact items and continuation");
                var items=page.GetProperty("items").EnumerateArray().Select(row=>row.EnumerateObject()
                    .ToDictionary(p=>p.Name,p=>p.Value.GetString()!,StringComparer.Ordinal)).ToArray();
                var next=page.GetProperty("nextCursor").GetString();
                Check(items.Length<=8&&items.All(x=>x.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(issue.Keys))&&
                    items.Select(x=>x["branchId"]+x["resourceId"]+x["membershipId"]).Distinct().Count()==items.Length&&
                    (next is null||(items.Length==8&&next.Length==112)),"bounded owner ceiling exact distinct choices");
                return (items,next);
            }
            var initial=await CeilingChoices();
            Check(initial.Items.Length==8&&initial.Cursor is {Length:112},"owner ceiling ninth authorized choice proves continuation");
            var initialCursor=initial.Cursor!;
            await OwnerReject(Change(ceilingFields,"cursor",initialCursor),HttpStatusCode.Unauthorized,who:1,operation:ownerCatalog);
            await OwnerReject(Change(ceilingFields,"cursor",initialCursor),HttpStatusCode.Unauthorized,host:"owner-b.example.test",operation:ownerCatalog);
            var tampered=(initialCursor[0]=='A'?"B":"A")+initialCursor[1..];
            await OwnerReject(Change(ceilingFields,"cursor",tampered),HttpStatusCode.Unauthorized,operation:ownerCatalog);
            var allChoices=initial.Items.ToList();
            var seenCursors=new HashSet<string>(StringComparer.Ordinal){initialCursor};
            var tailChoices=initial;
            for(int pageNumber=2;pageNumber<=11;pageNumber++)
            {
                Check(tailChoices.Cursor is not null,"authorized continuation until the last page");
                tailChoices=await CeilingChoices(tailChoices.Cursor!);
                Check(tailChoices.Items.Length==(pageNumber==11?2:8),"exact eight-plus-two final pagination");
                allChoices.AddRange(tailChoices.Items);
                if(tailChoices.Cursor is not null)Check(seenCursors.Add(tailChoices.Cursor),"no repeated continuation");
            }
            Check(tailChoices.Items.Length==2&&tailChoices.Cursor is null&&allChoices.Count==82&&
                allChoices.Select(x=>x["membershipId"]).Distinct().Count()==82&&
                allChoices.All(x=>x["command"]=="issue"&&x["mayAssign"]=="true"&&x["mayRevoke"]=="false"&&
                    x["branchId"]==issue["branchId"]&&x["resourceId"]==issue["resourceId"]&&x["sourceGrantId"]==issue["sourceGrantId"]&&
                    x["authorityId"]==issue["authorityId"]&&x["membershipId"]!=Id("44").ToString("D")),
                "owner ceiling pagination returns eighty-two unique ADMIN choices with narrower root flags");
            Check(await Count("SELECT COUNT(*) FROM c05_identity_membership WHERE tenant_id=@t AND role_code='ADMIN'",("t",t))==82,
                "every eligible synthetic ADMIN represented exactly once");
            var selectedChoice=allChoices.Single(x=>x["membershipId"]==issue["membershipId"]);
            Check(DateTimeOffset.Parse(selectedChoice["expiresAtUtc"],CultureInfo.InvariantCulture)>DateTimeOffset.Parse(issue["expiresAtUtc"],CultureInfo.InvariantCulture),
                "catalog expiry is a bounded maximum and writer accepts a shorter requested duration");
            issue=Change(selectedChoice,"expiresAtUtc",issue["expiresAtUtc"]);
            Check(await Events()==0&&await Consumed()==0&&await Accepted() is DBNull&&await Children()==0&&
                await Count("SELECT COUNT(*) FROM c06_owner_ceiling_confirmation")==0,
                "owner ceiling discovery creates no proof event authority or MFA effect");
            // A second matching OWNER source invalidates the unique-source
            // rule for every raw candidate without withdrawing the root.
            // 82 candidates exceed the eight-by-nine scan budget; neither
            // an empty success nor a continuation is an honest result.
            var ownerAmbiguity=Key(Guid.NewGuid());
            Check(await Exec("""
                INSERT INTO c05_identity_resource_grant VALUES(@t,@g,@a,@b,@r,1,'RESOURCE_READ',@owner,
                    UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,NULL,1)
                """,("t",t),("g",ownerAmbiguity),("a",owner),("b",Key(Id("71"))),
                ("r",Key(Id("73"))),("owner",owner))==1,"fixture creates second matching owner source");
            Check(await Count("SELECT COUNT(*) FROM c06_owner_root_ceiling WHERE tenant_id=@t AND revision=1 AND revoked_at_utc IS NULL",("t",t))==1,
                "owner root remains current during ambiguity scan");
            var deniedTimer=Stopwatch.StartNew();
            await OwnerReject(ceilingFields,HttpStatusCode.Unauthorized,operation:ownerCatalog);
            deniedTimer.Stop();
            // The old authorized cursor may not expose a raw continuation.
            // Its 74 remaining raw rows still exceed the scan budget.
            await OwnerReject(Change(ceilingFields,"cursor",initialCursor),HttpStatusCode.Unauthorized,operation:ownerCatalog);
            await Deny(prepare,issue,"ambiguous owner source cannot prepare");
            Check(await Events()==0&&await Consumed()==0&&await Accepted() is DBNull&&await Children()==0&&
                await Count("SELECT COUNT(*) FROM c06_owner_ceiling_confirmation")==0,
                "exhausted scan is neutral and consumes no proof or MFA");
            Check(await Exec("UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=@t AND grant_id=@g AND revoked_at_utc IS NULL",
                ("t",t),("g",ownerAmbiguity))==1,"synthetic owner ambiguity witness terminally withdrawn");
            var recovered=await CeilingChoices();
            Check(recovered.Items.Length==8&&recovered.Cursor is not null,
                "catalogue recovers only after independently resolving ambiguous source");
            var orderedTimings=catalogTimings.OrderBy(x=>x).ToArray();
            double P(double fraction)=>orderedTimings[Math.Clamp((int)Math.Ceiling(orderedTimings.Length*fraction)-1,0,orderedTimings.Length-1)];
            Console.WriteLine(FormattableString.Invariant($"MEASURE C06-11 OWNER CEILING CATALOG synthetic_admins=82 successful_pages={orderedTimings.Length} p50_ms={P(.5):F2} p95_ms={P(.95):F2} max_ms={orderedTimings[^1]:F2} exhausted_scan_ms={deniedTimer.Elapsed.TotalMilliseconds:F2}"));
            // Test closed projection separately from the real SQL writer.
            // A valid session envelope cannot launder an unexpected payload.
            var shapeNow=DateTimeOffset.UtcNow;
            var envelope=new OperationalIdentityResult(true,new C06OwnerAdminPreparation(new string('A',64),shapeNow.AddMinutes(1)))
                {SessionExpiresAtUtc=shapeNow.AddMinutes(2),SessionIdleMinutes=30};
            Check(C06OwnerAdminHttpContract.TryApply(prepare,issue,envelope,out var safeProof)&&safeProof.Allowed,
                "owner projection accepts bounded typed proof");
            foreach(var value in new object[]{new {challenge=new string('A',64),expiresAtUtc=shapeNow.AddMinutes(1),secret="not-public"},
                new C06OwnerAdminPreparation("short",shapeNow.AddMinutes(1)),
                new C06OwnerAdminPreparation(new string('A',64),shapeNow.AddSeconds(-1)),
                new C06OwnerAdminPreparation(new string('A',64),shapeNow.AddMinutes(3))})
                Check(!C06OwnerAdminHttpContract.TryApply(prepare,issue,envelope with {Value=value},out _),
                    "owner projection rejects untyped, malformed or out-of-window preparation");
            var choice=new C06OwnerCeilingChoice(Id("91"),Id("96"),"1","1","issue","0",Id("71"),Id("73"),Id("e3"),
                "1","1","true","false",Expiry(10),Id("9a").ToString("D"),Id("9c").ToString("D"),"1","none");
            Check(C06OwnerAdminHttpContract.TryApply(ownerCatalog,ceilingFields,envelope with {Value=new C06OwnerCeilingCatalog([choice],null)},out var safePage)&&safePage.Allowed,
                "ceiling catalog projection accepts exact typed choice");
            foreach(var invalid in new object[]{new {items=new[]{new {secret="not-public"}},nextCursor=(string?)null},
                new C06OwnerCeilingCatalog([choice,choice],null),new C06OwnerCeilingCatalog([choice],initialCursor),
                new C06OwnerCeilingCatalog([choice with {MayAssign="false"}],null),
                new C06OwnerCeilingCatalog([choice with {SourceRevision="01"}],null),
                new C06OwnerCeilingCatalog([choice with {RootApprovalReference="none"}],null),
                new C06OwnerCeilingCatalog([choice with {ExpectedRevision="1"}],null),
                new C06OwnerCeilingCatalog([choice with {ExpiresAtUtc=Expiry(-1)}],null),
                new C06OwnerCeilingCatalog([choice with {Command="revoke"}],null)})
                Check(!C06OwnerAdminHttpContract.TryApply(ownerCatalog,ceilingFields,envelope with {Value=invalid},out _),
                    "ceiling catalog projection rejects malformed scope flags lifecycle and continuation");
            var projectedIntent=Confirm(issue,new string('A',64),"123456");
            Check(C06OwnerAdminHttpContract.TryApply(confirm,projectedIntent,envelope with {Value=new C06OwnerCeilingReceipt(Guid.NewGuid(),"1","issued")},out var safeCommit)&&safeCommit.Allowed,
                "owner projection accepts exact typed committed receipt");
            foreach(var value in new object[]{new C06OwnerCeilingReceipt(Guid.Empty,"1","issued"),new C06OwnerCeilingReceipt(Guid.NewGuid(),"2","revoked"),new C06OwnerRoleReceipt(Guid.NewGuid(),"1","created"),new {accepted=true,privateDetail="not-public"}})
                Check(!C06OwnerAdminHttpContract.TryApply(confirm,projectedIntent,envelope with {Value=value},out _),
                    "owner projection rejects wrong identity, command or receipt type");
            Check(C06OwnerAdminHttpContract.TryApply(confirm,projectedIntent,new(false,new {privateDetail="not-public"}),out var denied)&&
                !denied.Allowed&&denied.Value is null,"owner projection strips denied payload");
            var httpProof=await OwnerHttp(prepare,issue);
            Check(httpProof.Allowed&&httpProof.Value is JsonElement,"owner browser prepare yields typed projected receipt");
            var proofJson=(JsonElement)httpProof.Value!;
            Check(proofJson.EnumerateObject().Select(x=>x.Name).ToHashSet(StringComparer.Ordinal)
                .SetEquals(new[]{"challenge","expiresAtUtc"})&&proofJson.GetProperty("expiresAtUtc").GetDateTimeOffset()>DateTimeOffset.UtcNow,
                "owner HTTP preparation exposes only exact challenge and expiry");
            var challenge=proofJson.GetProperty("challenge").GetString()!;
            Check(challenge.Length==64&&challenge.All(Uri.IsHexDigit),"owner HTTP challenge opaque");
            await OwnerReject(Confirm(issue,challenge,new string('A',32)),HttpStatusCode.BadRequest,operation:confirm);
            var competingChallenge=await Prepare(issue,1);
            Check(challenge!=competingChallenge&&await Count("SELECT COUNT(*) FROM c06_owner_ceiling_confirmation WHERE consumed_at_utc IS NULL")==2,
                "two independent owner sessions hold distinct pending issue proofs");
            Check(await Events()==0&&await Consumed()==0&&await Accepted() is DBNull&&await Children()==0,"prepare has no committed authority or factor step");
            await Deny(confirm,Confirm(issue,challenge,Code()),"proof bound to owner session",who:1);
            await Deny(confirm,Confirm(Change(issue,"expiresAtUtc",Expiry(10)),challenge,Code()),"proof bound to exact expiry");
            await Deny(confirm,Confirm(issue,Hex(RandomNumberGenerator.GetBytes(32)),Code()),"unregistered proof denied");
            var bad=Enumerable.Range(0,100).Select(n=>n.ToString("D6",CultureInfo.InvariantCulture))
                .First(code=>Enumerable.Range(-2,5).All(delta=>code!=TotpSha1Verifier.ComputeCode(seed,TotpSha1Verifier.StepAt(DateTimeOffset.UtcNow)+delta)));
            await Deny(confirm,Confirm(issue,challenge,bad),"wrong cryptographic TOTP denied");
            Check(await Events()==0&&await Consumed()==0&&await Accepted() is DBNull&&await Children()==0,"denials leave no authority");
            var first=await FreshCode(seed,-1);bool lateFailure=false;
            try{await Call(confirm,Confirm(issue,challenge,first.Value),target:rollbackFlow);}
            catch(MySqlException ex) when(ex.Number==1142&&ex.Message.Contains("c06_owner_ceiling_event",StringComparison.Ordinal))
            {lateFailure=true;}
            Check(lateFailure,"actual late event INSERT privilege failure");
            Check(await Events()==0&&await Consumed()==0&&await Accepted() is DBNull&&await Children()==0&&await Audits()==0,
                "late failure rolls back factor, proof, event, child and successful audit");
            // Race two independently authenticated owner sessions using
            // the same fresh real TOTP. Neither a lock victim nor a denied
            // competitor may consume a proof or persist a second event.
            async Task<Guid?> Attempt(string proof,int who)
            {
                try
                {
                    var result=await OwnerHttp(confirm,Confirm(issue,proof,first.Value),who,browser:false);
                    if(!result.Allowed)
                    {
                        Check(result.Value is null,"concurrent loser receives no ceiling receipt");
                        return null;
                    }
                    return Receipt(result,"1","issued");
                }
                catch(MySqlException ex) when(ex.Number is 1213 or 1205){return null;}
            }
            var outcomes=await Task.WhenAll(Attempt(challenge,0),Attempt(competingChallenge,1));
            Check(outcomes.Count(x=>x.HasValue)==1,"concurrent owner sessions commit exactly one ceiling");
            var eventId=outcomes.Single(x=>x.HasValue)!.Value;
            await Verify(eventId,1,first.Step,1);
            Check(await Count("SELECT COUNT(*) FROM c06_owner_ceiling_confirmation WHERE consumed_at_utc IS NULL AND accepted_step IS NULL")==1,
                "losing ceiling proof remains unconsumed");
            var winner=outcomes[0].HasValue?0:1;
            await Deny(confirm,Confirm(issue,winner==0?challenge:competingChallenge,first.Value),"one-use ceiling proof cannot replay",who:winner);
            await Deny(confirm,Confirm(issue,winner==0?competingChallenge:challenge,first.Value),"losing issue proof cannot mint another ceiling",who:1-winner);
            var wire=ownerWire;
            async Task<JsonElement> HttpOk(string op,Dictionary<string,string> fields,int who)
            {
                using var response=await wire.Send(op,fields,tokens[who],host:"owner-a.example.test");
                Check(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {NoStore:true,Private:true},"actual HTTP "+op);
                using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
                return json.RootElement.Clone();
            }
            async Task HttpDenied(string op,Dictionary<string,string> fields,int who)
            {
                using var response=await wire.Send(op,fields,tokens[who],host:"owner-a.example.test");
                Check(response.StatusCode==HttpStatusCode.Unauthorized&&
                    (await response.Content.ReadAsByteArrayAsync()).Length==0&&response.Headers.CacheControl is {NoStore:true,Private:true},
                    "neutral HTTP denial "+op);
            }
            var catalogFields=new Dictionary<string,string>{{"cursor","start"}};
            var page=await HttpOk("delegation/catalog",catalogFields,3);
            Check(page.GetProperty("items").GetArrayLength()==8&&
                page.GetProperty("nextCursor").ValueKind==JsonValueKind.String,
                "authorized ninth candidate proves continuation");
            var tail=await HttpOk("delegation/catalog",Change(catalogFields,"cursor",page.GetProperty("nextCursor").GetString()!),3);
            var firstIds=page.GetProperty("items").EnumerateArray().Select(x=>x.GetProperty("membershipId").GetGuid()).ToArray();
            var tailIds=tail.GetProperty("items").EnumerateArray().Select(x=>x.GetProperty("membershipId").GetGuid()).ToArray();
            Check(tailIds.Length==2&&tail.GetProperty("nextCursor").ValueKind==JsonValueKind.Null&&
                firstIds.Concat(tailIds).Distinct().Count()==10,"authorized ADMIN pagination returns ten unique recipients");
            // A second matching source is deliberately inconsistent with
            // the unique direct-read requirement. This is an isolated
            // negative fixture; the original grant is never modified.
            var ambiguity=Key(Guid.NewGuid());
            Check(await Exec("""
                INSERT INTO c05_identity_resource_grant VALUES(@t,@g,@a,@b,@r,1,'RESOURCE_READ',@owner,
                    UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 10 MINUTE,NULL,1)
                """,("t",t),("g",ambiguity),("a",administrator),("b",Key(Id("71"))),
                ("r",Key(Id("73"))),("owner",owner))==1,"fixture creates second matching direct source");
            var ambiguous=await HttpOk("delegation/catalog",catalogFields,3);
            Check(ambiguous.GetProperty("items").GetArrayLength()==0&&ambiguous.GetProperty("nextCursor").ValueKind==JsonValueKind.Null,
                "ten denied candidates expose neither selectors nor continuation");
            Check(await Exec("UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=@t AND grant_id=@g AND revoked_at_utc IS NULL",
                ("t",t),("g",ambiguity))==1,"synthetic ambiguity witness terminally withdrawn");
            var offer=await HttpOk("delegation/inspect",inspect,3);
            Check(offer.GetProperty("canAssign").GetBoolean(),"issued child permits exact subordinate assignment");
            var prepared=await HttpOk("delegation/prepare",assign,3);
            var adminProof=await FreshCode(adminSeed,-1);
            var granted=await HttpOk("delegation/confirm",Confirm(assign,prepared.GetProperty("challenge").GetString()!,adminProof.Value),3);
            Check(granted.GetProperty("accepted").GetBoolean(),"administrator confirmation commits with independent MFA");
            var access=await HttpOk("delegation/read",read,2);
            Check(access.GetProperty("reference").GetString()=="SYNTHETIC-A","employee exact scoped private read through real HTTP");
            await HttpDenied("delegation/read",Change(read,"resourceId",Id("74").ToString("D")),2);
            using(var response=await wire.Send("delegation/read",read,tokens[2],host:"owner-b.example.test"))
                Check(response.StatusCode==HttpStatusCode.Unauthorized&&
                    (await response.Content.ReadAsByteArrayAsync()).Length==0,"foreign host cannot reuse subordinate session");
            // Prepare a genuinely eligible second recipient before withdrawal.
            // Test the invalidated confirmation against a fresh, otherwise
            // acceptable admin code, not against an already used or bad code.
            var pendingIntent=Change(Change(assign,"membershipId",Id("42").ToString("D")),"expiresAtUtc",Expiry(5));
            var livePage=await HttpOk("delegation/catalog",catalogFields,3);
            Check(livePage.GetProperty("items").GetArrayLength()==8&&livePage.GetProperty("nextCursor").ValueKind==JsonValueKind.String,
                "fresh authorized continuation before root withdrawal");
            var liveCursor=livePage.GetProperty("nextCursor").GetString()!;
            var pending=await HttpOk("delegation/prepare",pendingIntent,3);
            var pendingChallenge=pending.GetProperty("challenge").GetString()!;
            var pendingCode=await FreshCode(adminSeed,adminProof.Step);
            Check(pending.GetProperty("expiresAtUtc").GetDateTimeOffset()>DateTimeOffset.UtcNow.AddSeconds(15),
                "root withdrawal tested against fresh pending subordinate proof");
            Check(await Exec("UPDATE c06_owner_root_ceiling SET revision=2,revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=@t AND root_approval_ref=@r AND revision=1",("t",t),("r",Key(Id("9a"))))==1,"fixture withdraws independent root");
            foreach(var selection in new[]{catalogFields,Change(catalogFields,"cursor",liveCursor)})
            {
                var withdrawn=await HttpOk("delegation/catalog",selection,3);
                Check(withdrawn.GetProperty("items").GetArrayLength()==0&&withdrawn.GetProperty("nextCursor").ValueKind==JsonValueKind.Null,
                    "withdrawn root exposes no selectors or continuation even with old cursor");
            }
            await HttpDenied("delegation/read",read,2);
            await HttpDenied("delegation/inspect",inspect,3);
            await HttpDenied("delegation/prepare",pendingIntent,3);
            await HttpDenied("delegation/confirm",Confirm(pendingIntent,pendingChallenge,pendingCode.Value),3);
            Check(await Count("SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f",("a",administrator),("f",adminFactor))==adminProof.Step&&
                await Count("SELECT COUNT(*) FROM c06_delegation_confirmation WHERE consumed_at_utc IS NOT NULL")==1&&
                await Count("SELECT COUNT(*) FROM c06_delegation_confirmation WHERE consumed_at_utc IS NULL")==1&&
                await Count("SELECT COUNT(*) FROM c06_delegation_grant")==1&&
                await Count("SELECT COUNT(*) FROM c05_identity_audit WHERE tenant_id=@t AND actor_account_id=@a AND action_code='delegation/confirm' AND outcome_code=1",("t",t),("a",administrator))==1,
                "withdrawn root consumes no pending admin proof, factor step, grant or success audit");
            // Separate owner withdrawal must remain possible even after
            // both the original approval and the original owner's read die.
            Check(await Exec("UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6) WHERE tenant_id=@t AND grant_id=@g AND revoked_at_utc IS NULL",
                ("t",t),("g",Key(Id("9c"))))==1,"fixture withdraws original owner source before terminal child revocation");
            var withdrawalChoices=await CeilingChoices();
            var revoke=withdrawalChoices.Items.Single();
            Check(withdrawalChoices.Cursor is null&&revoke["command"]=="revoke"&&revoke["expectedRevision"]=="1"&&
                revoke["membershipId"]==issue["membershipId"]&&revoke["authorityId"]==Id("92").ToString("D")&&
                revoke["priorIssueEventId"]==eventId.ToString("D")&&revoke["rootApprovalReference"]=="none"&&
                revoke["sourceGrantId"]=="none"&&revoke["sourceRevision"]=="0"&&revoke["mayAssign"]=="false"&&revoke["mayRevoke"]=="false",
                "withdrawn root and grant leave only exact terminal owner revocation choice");
            var stalePage=await CeilingChoices(initialCursor);
            Check(stalePage.Items.All(x=>x["command"]=="revoke")&&stalePage.Cursor is null,
                "old owner cursor cannot expose issuance after root withdrawal");
            await Deny(prepare,Change(revoke,"priorIssueEventId",Guid.NewGuid().ToString("D")),"revocation requires exact original event");
            var retirement=await Prepare(revoke);
            await Deny(confirm,Confirm(revoke,retirement,first.Value),"old successful step cannot revoke");
            var next=await FreshCode(seed,first.Step);
            var retirementId=Receipt(await OwnerHttp(confirm,Confirm(revoke,retirement,next.Value)),"2","revoked");
            await Verify(retirementId,2,next.Step,2);
            await Deny(prepare,revoke,"terminal revocation cannot repeat");
            await Deny(prepare,issue,"terminal child cannot be revived");
            var emptyPage=await CeilingChoices();
            Check(emptyPage.Items.Length==0&&emptyPage.Cursor is null&&await Events()==2&&await Consumed()==2&&await Children()==1,
                "terminal child is absent and catalog cannot revive withdrawn root or authority");
            await HttpDenied("delegation/read",read,2);
            Check(await Count("SELECT COUNT(*) FROM c06_delegation_grant")==1,"one immutable subordinate grant retained");
            Console.WriteLine($"PASS C06-11 OWNER CEILING FLOW checks={checks}; actual C05 MFA, child authority, HTTP, root withdrawal and independent revocation");
        }
        finally
        {
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED",null);
            Environment.SetEnvironmentVariable("CRECISOL_C06_DELEGATION_LAB_ENABLED",null);
            foreach(var bytes in new[]{seed,employeeSeed,adminSeed,tokenKey,encryption,login,mailbox})
                CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
