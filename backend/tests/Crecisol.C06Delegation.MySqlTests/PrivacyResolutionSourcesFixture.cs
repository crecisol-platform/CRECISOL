using System.Data;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using MySqlConnector;

internal static class PrivacyResolutionSourcesFixture
{
    // Actual MySQL metadata comparison only. The fixture has no TOTP,
    // execution proof, source verification or ability to publish/mutate data.
    internal static async Task Run()
    {
        var dsn=Environment.GetEnvironmentVariable("C06_PRIVACY_RESOLUTION_SOURCE_DSN")??
            throw new InvalidOperationException("Disposable resolution source DSN required.");
        var cfg=new MySqlConnectionStringBuilder(dsn);
        if(cfg.Server!="127.0.0.1"||cfg.Port==3306||cfg.Database!="crecisol_c05"||
           cfg.UserID!="c06_privacy_resolution_source_test")
            throw new InvalidOperationException("Only isolated resolution sources fixture allowed.");
        var phase=Environment.GetEnvironmentVariable("C06_PRIVACY_RESOLUTION_SOURCE_TESTS");
        if(phase is not ("current" or "withdrawn"))
            throw new InvalidOperationException("Unknown resolution sources fixture phase.");
        await using var db=new MySqlConnection(cfg.ConnectionString);
        await db.OpenAsync();
        var ct=CancellationToken.None;
        var checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 RESOLUTION SOURCES FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 RESOLUTION SOURCES "+label);
        }
        async Task NoPrivilege(string sql,string label)
        {
            await using var cmd=new MySqlCommand(sql,db);
            try
            {
                await cmd.ExecuteNonQueryAsync(ct);
                throw new InvalidOperationException("Unexpected source principal privilege.");
            }
            catch(MySqlException ex) when(ex.Number is 1142 or 1143){Check(true,label);}
        }
        await NoPrivilege("SELECT protected_detail FROM c06_privacy_request LIMIT 1","no private request payload");
        await NoPrivilege("UPDATE c06_privacy_resolution_plan SET revision=revision WHERE 1=0","no mutation privilege");
        await NoPrivilege("SELECT mailbox_ciphertext FROM c05_identity_account LIMIT 1","no recipient address disclosure");
        await using(var weak=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct))
        {
            try
            {
                await new MySqlC06PrivacyResolutionSources(db,weak).MatchesCurrentAsync(null!,null!,null!,null!,null,default,ct);
                throw new InvalidOperationException("Weak source isolation allowed.");
            }
            catch(InvalidOperationException ex) when(ex.Message=="Serializable resolution sources transaction required.")
            {Check(true,"weak isolation denied");}
            await weak.RollbackAsync(ct);
        }
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        var now=Utc((DateTime)(await clock.ExecuteScalarAsync(ct))!);
        Guid Id(string hex)=>new(Convert.FromHexString(string.Concat(Enumerable.Repeat(hex,16))),bigEndian:true);
        byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
        var tenant=TenantId.From(Id("11"));var subject=TenantActorId.From(Id("31"));
        var resolver=TenantActorId.From(Id("37"));
        async Task<Dictionary<string,object>> Row(string sql,params (string,object)[] parameters)
        {
            await using var cmd=new MySqlCommand(sql,db,tx);
            foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue("@"+name,value);
            await using var rows=await cmd.ExecuteReaderAsync(ct);
            if(!await rows.ReadAsync(ct))throw new InvalidOperationException("Missing resolution source fixture row.");
            var result=Enumerable.Range(0,rows.FieldCount).ToDictionary(rows.GetName,rows.GetValue,StringComparer.Ordinal);
            if(await rows.ReadAsync(ct))throw new InvalidOperationException("Ambiguous resolution source fixture row.");
            return result;
        }
        var q=await Row("""
            SELECT request_id FROM c06_privacy_request WHERE tenant_id=@t AND account_id=@a
               AND right_code='rectify' AND category_code='profile'
            """,("t",Key(tenant.Value)),("a",Key(subject.Value)));
        var scope=new C06PrivacyReviewScope(tenant,subject,GuidValue(q,"request_id"),"rectify","profile");
        var t=Key(scope.Tenant.Value);var request=Key(scope.RequestId);
        async Task<C06PrivacyResolutionPlan> Plan(long revision)
        {
            var r=await Row("""
                SELECT plan_id,revision,attestation_id,attestation_revision,policy_id,policy_revision,
                  basis_id,basis_revision,response_template_id,response_template_revision,handler_id,handler_revision,
                  target_id,target_revision,effect_code,approval_ref,valid_from_utc,valid_until_utc,
                  protected_records_excluded,withdrawn_at_utc
                FROM c06_privacy_resolution_plan WHERE tenant_id=@t AND request_id=@q AND revision=@r
                """,("t",t),("q",request),("r",revision));
            return new(scope,Ref(r,"plan_id","revision"),Ref(r,"attestation_id","attestation_revision"),
                Ref(r,"policy_id","policy_revision"),Ref(r,"basis_id","basis_revision"),
                Ref(r,"response_template_id","response_template_revision"),
                Ref(r,"handler_id","handler_revision"),Ref(r,"target_id","target_revision"),
                (C06PrivacyResolutionEffect)Long(r,"effect_code"),GuidValue(r,"approval_ref"),
                Time(r,"valid_from_utc"),Time(r,"valid_until_utc"),true,Long(r,"protected_records_excluded")==1);
        }
        async Task<C06PrivacyResolutionRecipient> Recipient(long revision)
        {
            var r=await Row("""
                SELECT recipient_id,revision,verification_ref,valid_from_utc,valid_until_utc,withdrawn_at_utc
                FROM c06_privacy_resolution_recipient WHERE tenant_id=@t AND request_id=@q AND revision=@r
                """,("t",t),("q",request),("r",revision));
            return new(scope,Ref(r,"recipient_id","revision"),GuidValue(r,"verification_ref"),
                Time(r,"valid_from_utc"),Time(r,"valid_until_utc"),true);
        }
        async Task<C06PrivacyResolutionTarget> Target(long revision)
        {
            var r=await Row("""
                SELECT target_id,revision,handler_id,handler_revision,verification_ref,protected_records_excluded
                FROM c06_privacy_resolution_target WHERE tenant_id=@t AND request_id=@q AND revision=@r
                """,("t",t),("q",request),("r",revision));
            // Synthetic external verification for comparison test only; no
            // real category access or claim that the evidence was approved.
            return new(scope,Ref(r,"target_id","revision"),Ref(r,"handler_id","handler_revision"),
                GuidValue(r,"verification_ref"),now,true,Long(r,"protected_records_excluded")==1);
        }
        var ar=await Row("""
            SELECT authority_id,revision,resolver_membership_id,account_revision,membership_revision,
              approval_ref,effect_code,valid_from_utc,valid_until_utc,revoked_at_utc
            FROM c06_privacy_resolution_authority
            WHERE tenant_id=@t AND request_id=@q AND resolver_account_id=@a AND revision=1
            """,("t",t),("q",request),("a",Key(resolver.Value)));
        // Intentionally supply asserted metadata even after revocation: SQL
        // must independently reject the stale "approved" assertion.
        var authority=new C06PrivacyResolutionAuthority(scope,Ref(ar,"authority_id","revision"),resolver,
            GuidValue(ar,"resolver_membership_id"),Long(ar,"account_revision"),Long(ar,"membership_revision"),
            GuidValue(ar,"approval_ref"),(C06PrivacyResolutionEffect)Long(ar,"effect_code"),
            Time(ar,"valid_from_utc"),Time(ar,"valid_until_utc"),null,true);
        var plan=await Plan(1);var recipient=await Recipient(1);var target=await Target(1);
        var store=new MySqlC06PrivacyResolutionSources(db,tx);
        Task<bool> Match(C06PrivacyReviewScope s,C06PrivacyResolutionPlan p,C06PrivacyResolutionAuthority a,
            C06PrivacyResolutionRecipient r,C06PrivacyResolutionTarget? x)=>
            store.MatchesCurrentAsync(s,p,a,r,x,now,ct);
        if(phase=="current")
        {
            Check(await Match(scope,plan,authority,recipient,target),"current exact metadata matches");
            Check(!await Match(scope,plan with {ApprovalEvidenceId=Guid.NewGuid()},authority,recipient,target),"forged plan approval reference");
            Check(!await Match(scope,plan with {ResponseTemplate=plan.ResponseTemplate with {Revision=2}},authority,recipient,target),"forged response template");
            Check(!await Match(scope,plan with {Attestation=plan.Attestation with {Revision=3}},authority,recipient,target),"forged attestation version");
            Check(!await Match(scope,plan with {Policy=plan.Policy with {Id=Guid.NewGuid()}},authority,recipient,target),"forged policy ID");
            Check(!await Match(scope,plan with {Basis=plan.Basis with {Revision=2}},authority,recipient,target),"forged basis version");
            Check(!await Match(scope,plan,authority with {ApprovalEvidenceId=Guid.NewGuid()},recipient,target),"forged resolver approval reference");
            Check(!await Match(scope,plan,authority with {AccountRevision=authority.AccountRevision+1},recipient,target),"stale account revision");
            Check(!await Match(scope,plan,authority with {MembershipRevision=authority.MembershipRevision+1},recipient,target),"stale membership revision");
            Check(!await Match(scope,plan,authority,recipient with {VerificationEvidenceId=Guid.NewGuid()},target),"forged recipient verification");
            Check(!await Match(scope,plan,authority,recipient with {Version=recipient.Version with {Revision=2}},target),"invented recipient revision");
            Check(!await Match(scope,plan,authority,recipient,target with {VerificationEvidenceId=Guid.NewGuid()}),"forged target verification");
            Check(!await Match(scope,plan,authority,recipient,target with {VerifiedAtUtc=now.AddSeconds(-1)}),"stale target check");
            Check(!await Match(scope,plan,authority,recipient,target with {ProtectedRecordsExcluded=false}),"target contains protected records");
            var foreign=scope with {Tenant=TenantId.From(Id("22"))};
            Check(!await Match(foreign,plan with {Scope=foreign},authority with {Scope=foreign},
                recipient with {Scope=foreign},target with {Scope=foreign}),"foreign tenant exact IDs denied");
            var wrong=scope with {Subject=TenantActorId.From(Id("32"))};
            Check(!await Match(wrong,plan with {Scope=wrong},authority with {Scope=wrong},
                recipient with {Scope=wrong},target with {Scope=wrong}),"other subject denied");
            Check(!await Match(scope,plan,authority,recipient,null),"target cannot be omitted");
            Check(!await Match(scope,plan with {CurrentApproved=false},authority,recipient,target),"external approval required");
            Check(!await Match(scope,plan,authority,recipient with {CurrentVerified=false},target),"external recipient verification required");
            Check(!await Match(scope,plan,authority,recipient,target with {CurrentVerified=false}),"external target verification required");
        }
        else
        {
            Check(!await Match(scope,plan,authority,recipient,target),"old source versions cannot revive");
            var p2=await Plan(2);var r2=await Recipient(2);var x2=await Target(2);
            Check(!await Match(scope,p2,authority,r2,x2),"withdrawn latest plan and revoked authority deny");
        }
        await tx.RollbackAsync(ct);
        Console.WriteLine($"PASS C06-11 PRIVACY RESOLUTION SOURCES MYSQL phase={phase} checks={checks}; metadata only, no execution or MFA");
    }
    private static Guid GuidValue(Dictionary<string,object> row,string name)=>new((byte[])row[name],bigEndian:true);
    private static long Long(Dictionary<string,object> row,string name)=>Convert.ToInt64(row[name]);
    private static DateTimeOffset Time(Dictionary<string,object> row,string name)=>Utc((DateTime)row[name]);
    private static DateTimeOffset Utc(DateTime value)=>new(DateTime.SpecifyKind(value,DateTimeKind.Utc));
    private static C06PrivacyVersionRef Ref(Dictionary<string,object> row,string id,string revision)=>
        new(GuidValue(row,id),Long(row,revision));
}
