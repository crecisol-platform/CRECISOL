using System.Data;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using MySqlConnector;

internal static class SubordinateCeilingSourcesFixture
{
    internal static async Task Run()
    {
        var phase=Environment.GetEnvironmentVariable("C06_SUBORDINATE_READER_PHASE");
        if(phase is not ("missing" or "current" or "withdrawn" or "terminal" or "ambiguous" or "stale"))
            throw new InvalidOperationException("Unknown subordinate reader phase.");
        var config=new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("C06_SUBORDINATE_READER_DSN")
            ??throw new InvalidOperationException("Disposable subordinate reader DSN required."));
        if(config.Server!="127.0.0.1"||config.Database!="crecisol_c05"||
           config.UserID!="c06_child_reader_test"||config.Port is 0 or 3306)
            throw new InvalidOperationException("Only disposable subordinate reader allowed.");
        await using var db=new MySqlConnection(config.ConnectionString);
        await db.OpenAsync();
        var ct=CancellationToken.None;int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 CHILD SOURCE FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 CHILD SOURCE "+label);
        }
        async Task DeniedSql(string sql,string label)
        {
            await using var cmd=new MySqlCommand(sql,db);
            try
            {
                await cmd.ExecuteNonQueryAsync(ct);
                throw new InvalidOperationException("Unexpected child reader privilege.");
            }
            catch(MySqlException ex) when(ex.Number is 1142 or 1143){Check(true,label);}
        }
        await DeniedSql("SELECT password_phc FROM c05_identity_account LIMIT 1","no password access");
        await DeniedSql("SELECT mailbox_ciphertext FROM c05_identity_account LIMIT 1","no mailbox access");
        await DeniedSql("SELECT display_reference FROM c05_identity_private_resource LIMIT 1","no private content access");
        await DeniedSql("SELECT binding_hmac FROM c06_owner_ceiling_confirmation LIMIT 1","no binding HMAC access");
        await DeniedSql("UPDATE c06_delegation_ceiling SET revision=2 WHERE 1=0","no raw ceiling mutation");
        await DeniedSql("UPDATE c06_owner_admin_authority SET revision=2 WHERE 1=0","no approval mutation");
        await DeniedSql("INSERT INTO c06_owner_ceiling_event SELECT * FROM c06_owner_ceiling_event WHERE 1=0","no event minting");
        await DeniedSql("DELETE FROM c06_owner_ceiling_confirmation WHERE 1=0","no proof deletion");
        Guid Id(string hex)=>new(Convert.FromHexString(string.Concat(Enumerable.Repeat(hex,16))),bigEndian:true);
        var t=TenantId.From(Id("11"));var u=TenantId.From(Id("22"));
        var adminA=TenantActorId.From(Id("e1"));var adminB=TenantActorId.From(Id("e2"));
        var member=Id("e3");
        var scope=new C06DelegationScope(t,TenantBranchId.From(Id("71")),TenantResourceId.From(Id("73")),
            TenantRequiredAction.FromServerPolicy("identity.private.read"));
        var foreign=scope with {Tenant=u};
        await using(var weak=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct))
        {
            try
            {
                await new MySqlC06SubordinateCeilingSources(db,weak).ReadAsync(scope,adminA,member,1,DateTimeOffset.UtcNow,ct);
                throw new InvalidOperationException("Weak subordinate isolation allowed.");
            }
            catch(InvalidOperationException ex) when(ex.Message=="Serializable subordinate provenance transaction required.")
            {Check(true,"weak isolation denied");}
            await weak.RollbackAsync(ct);
        }
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        var now=new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await clock.ExecuteScalarAsync(ct))!,DateTimeKind.Utc));
        var store=new MySqlC06SubordinateCeilingSources(db,tx);
        Task<C06DelegationCeiling?> Read(C06DelegationScope s,TenantActorId actor,Guid? m=null,long revision=1,DateTimeOffset? at=null)=>
            store.ReadAsync(s,actor,m??member,revision,at??now,ct);
        var a=await Read(scope,adminA);var b=await Read(foreign,adminB);
        if(phase=="current")
        {
            Check(a is not null&&a.Scope==scope&&a.Actor==adminA&&a.ActorMembershipId==member&&a.Revision==1&&
                a.MayAssign&&!a.MayRevoke&&a.RevokedAtUtc is null&&a.FromUtc<=now&&a.UntilUtc>now&&a.UntilUtc<=now.AddMinutes(15),
                "exact bounded child reconstructed from durable issuance");
            Check(b is not null&&b.Scope==foreign&&b.Actor==adminB&&b.ActorMembershipId==member&&b.MayAssign&&!b.MayRevoke,
                "colliding independent foreign event and membership isolated");
            Check(await Read(scope,adminB) is null&&await Read(foreign,adminA) is null,"tenant and recipient cannot be substituted");
            Check(await Read(scope,adminA,Id("42")) is null,"foreign membership denied");
            Check(await Read(scope,adminA,Guid.Empty) is null,"empty membership denied");
            Check(await Read(scope,adminA,revision:2) is null,"terminal revision denied");
            Check(await Read(scope,adminA,revision:0) is null,"non-issued revision denied");
            Check(await Read(scope with {Branch=TenantBranchId.From(Id("72"))},adminA) is null,"foreign branch denied");
            Check(await Read(scope with {Resource=TenantResourceId.From(Id("74"))},adminA) is null,"foreign resource denied");
            Check(await Read(scope with {Action=TenantRequiredAction.FromServerPolicy("cases.read")},adminA) is null,"unregistered action denied");
            Check(await Read(scope,adminA,at:now.ToOffset(TimeSpan.FromHours(1))) is null,"non UTC clock denied");
            Check(a is not null&&await Read(scope,adminA,at:a.UntilUtc) is null,"exact exclusive child expiration");
            Check(a is not null&&await Read(scope,adminA,at:a.FromUtc.AddTicks(-1)) is null,"preissuance time denied");
            Check(await Read(scope,TenantActorId.From(Id("31")),Id("41")) is null,"raw owner ceiling is not a subordinate issuance");
        }
        else if(phase=="missing")
        {
            Check(a is null&&b is null,"no issuance means no subordinate ceiling");
            Check(await Read(scope,TenantActorId.From(Id("31")),Id("41")) is null,"raw ceiling cannot substitute provenance");
        }
        else if(phase=="withdrawn")
        {
            Check(a is null,"root and original grant withdrawal invalidate still-active raw child");
            Check(b is not null,"foreign child survives independent root withdrawal");
        }
        else if(phase=="terminal")
        {
            Check(a is null&&await Read(scope,adminA,revision:2) is null,"terminal child cannot authorize");
            Check(b is not null,"foreign child survives terminal revocation");
        }
        else if(phase=="ambiguous")
        {
            Check(a is null&&b is null,"real matching source ambiguity invalidates active foreign child");
        }
        else
        {
            Check(a is null&&b is null,"entitlement revision drift invalidates still-active foreign child");
            var rawScope=scope with {Branch=TenantBranchId.From(Id("72")),Resource=TenantResourceId.From(Id("74"))};
            await using var raw=new MySqlCommand("""
                SELECT COUNT(*) FROM c06_delegation_ceiling
                WHERE tenant_id=@t AND actor_membership_id=@m AND branch_id=@b AND resource_id=@r
                  AND revision=1 AND revoked_at_utc IS NULL AND may_assign=1
                  AND valid_from_utc<=UTC_TIMESTAMP(6) AND valid_until_utc>UTC_TIMESTAMP(6)
                """,db,tx);
            raw.Parameters.AddWithValue("@t",t.Value.ToByteArray(true));
            raw.Parameters.AddWithValue("@m",member.ToByteArray(true));
            raw.Parameters.AddWithValue("@b",rawScope.Branch.Value.ToByteArray(true));
            raw.Parameters.AddWithValue("@r",rawScope.Resource.Value.ToByteArray(true));
            Check(Convert.ToInt64(await raw.ExecuteScalarAsync(ct))==1,"raw administrator ceiling exists without issuance");
            Check(await Read(rawScope,adminA) is null,"raw administrator ceiling cannot bypass provenance");
        }
        await tx.RollbackAsync(ct);
        try
        {
            await Read(scope,adminA);
            throw new InvalidOperationException("Completed transaction reused.");
        }
        catch(InvalidOperationException ex) when(ex.Message=="Serializable subordinate provenance transaction required.")
        {Check(true,"completed transaction cannot be reused");}
        Console.WriteLine($"PASS C06-11 CHILD SOURCE MYSQL phase={phase} checks={checks}; metadata only, synthetic historical proof, no private read");
    }
}
