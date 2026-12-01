using System.Data;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using MySqlConnector;

internal static class OwnerAuthoritySourcesFixture
{
    internal static async Task Run()
    {
        var phase=Environment.GetEnvironmentVariable("C06_OWNER_AUTHORITY_READER_PHASE");
        if(phase is not ("current" or "withdrawn" or "stale"))
            throw new InvalidOperationException("Unknown owner source fixture phase.");
        var dsn=Environment.GetEnvironmentVariable("C06_OWNER_AUTHORITY_SOURCE_DSN")??
            throw new InvalidOperationException("Disposable owner authority source DSN required.");
        var cfg=new MySqlConnectionStringBuilder(dsn);
        if(cfg.Server!="127.0.0.1"||cfg.Port==3306||cfg.Database!="crecisol_c05"||
           cfg.UserID!="c06_owner_reader_test")
            throw new InvalidOperationException("Only disposable owner source fixture allowed.");
        await using var db=new MySqlConnection(cfg.ConnectionString);
        await db.OpenAsync();
        var ct=CancellationToken.None;
        int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 OWNER SOURCE READ FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 OWNER SOURCE READ "+label);
        }
        async Task NoPrivilege(string sql,string label)
        {
            await using var cmd=new MySqlCommand(sql,db);
            try
            {
                await cmd.ExecuteNonQueryAsync(ct);
                throw new InvalidOperationException("Unexpected source reader privilege.");
            }
            catch(MySqlException ex) when(ex.Number is 1142 or 1143){Check(true,label);}
        }
        await NoPrivilege("SELECT password_phc FROM c05_identity_account LIMIT 1","reader cannot inspect password");
        await NoPrivilege("SELECT mailbox_ciphertext FROM c05_identity_account LIMIT 1","reader cannot inspect address");
        await NoPrivilege("SELECT display_reference FROM c05_identity_private_resource LIMIT 1","reader cannot inspect private content");
        await NoPrivilege("UPDATE c06_owner_admin_authority SET revision=revision WHERE 1=0","reader cannot alter approval");
        await NoPrivilege("DELETE FROM c06_owner_root_ceiling WHERE 1=0","reader cannot erase root");
        await NoPrivilege("INSERT INTO c06_owner_root_ceiling SELECT * FROM c06_owner_root_ceiling WHERE 1=0","reader cannot mint root");
        await using(var weak=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct))
        {
            try
            {
                await new MySqlC06OwnerAuthoritySources(db,weak).ReadAuthorityAsync(null!,null!,null,ct);
                throw new InvalidOperationException("Weak owner source isolation allowed.");
            }
            catch(InvalidOperationException ex) when(ex.Message=="Serializable owner authority sources transaction required.")
            {Check(true,"weak isolation rejected");}
            await weak.RollbackAsync(ct);
        }
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        var now=new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await clock.ExecuteScalarAsync(ct))!,DateTimeKind.Utc));
        Guid Id(string hex)=>new(Convert.FromHexString(string.Concat(Enumerable.Repeat(hex,16))),bigEndian:true);
        var t=TenantId.From(Id("11"));var u=TenantId.From(Id("22"));
        C06OperationalMembershipContext Identity(TenantId tenant,Guid actorId,Guid memberId,
            long accountRevision=1,long membershipRevision=1,long catalogRevision=1)
        {
            var actor=TenantActorId.From(actorId);var factor=Guid.NewGuid();
            return C06OperationalMembershipContext.VerifyLockedServerEvidence(new C06LockedIdentityEvidence
            {
                VerifiedHostTenant=tenant,SessionTenant=tenant,MembershipTenant=tenant,
                SessionActor=actor,AccountActor=actor,MembershipActor=actor,FactorActor=actor,
                SessionMembershipId=memberId,MembershipId=memberId,SessionFactorId=factor,FactorId=factor,
                SessionRevision=1,AccountRevisionInSession=accountRevision,CurrentAccountRevision=accountRevision,
                MembershipRevisionInSession=membershipRevision,CurrentMembershipRevision=membershipRevision,
                FactorRevision=1,VerifiedHostRevision=1,TenantCatalogRevision=catalogRevision,
                VerifiedHostAddressMode=TenantAddressMode.Subdomain,TenantCatalogAddressMode=TenantAddressMode.Subdomain,
                SessionNotRevoked=true,AccountActive=true,AccountMailboxVerified=true,MembershipActive=true,FactorActive=true,
                SessionIssuedAtUtc=now.AddMinutes(-4),SessionLastSeenAtUtc=now.AddMinutes(-1),
                SessionExpiresAtUtc=now.AddMinutes(25),MfaVerifiedAtUtc=now.AddMinutes(-4),
                MembershipGrantedAtUtc=now.AddMinutes(-5),MembershipExpiresAtUtc=now.AddHours(20),
                ServerNowUtc=now,ServerIdleMinutes=30
            });
        }
        var a=Identity(t,Id("31"),Id("41"));var foreign=Identity(u,Id("33"),Id("43"));
        var other=Identity(t,Id("32"),Id("42"));
        var scope=new C06DelegationScope(t,TenantBranchId.From(Id("71")),TenantResourceId.From(Id("73")),
            TenantRequiredAction.FromServerPolicy("identity.private.read"));
        var scopeB=scope with {Tenant=u};
        var role=new C06OwnerAdminBinding(t,Id("91"),1,Id("96"),1);
        var scoped=new C06OwnerAdminBinding(t,Id("92"),1,Id("97"),1);
        var revoke=new C06OwnerAdminBinding(t,Id("93"),1,Id("98"),1);
        var roleB=role with {Tenant=u};
        var store=new MySqlC06OwnerAuthoritySources(db,tx);
        Task<C06OwnerRootSnapshot?> Root(C06OperationalMembershipContext identity,C06DelegationScope s,
            Guid? reference=null,long ceilingRevision=1,Guid? source=null,long sourceRevision=1,long entitlementRevision=1)=>
            store.ReadRootAsync(identity,s,reference??Id("9a"),ceilingRevision,source??Id("9c"),sourceRevision,entitlementRevision,ct);

        if(phase=="current")
        {
            var catalogue=await store.ReadAuthorityAsync(a,role,null,ct);
            Check(catalogue is not null&&catalogue.Authority.Scope is null&&
                catalogue.Authority.Actions==(C06OwnerAdminActions.CreateRole|C06OwnerAdminActions.RetireRole)&&
                catalogue.Authority.ApprovalReference==role.ApprovalReference&&
                catalogue.Authority.OwnerMembershipId==a.MembershipId&&catalogue.Entitlement.Revision==1,
                "exact owner catalogue approval");
            var ceilingAuthority=await store.ReadAuthorityAsync(a,scoped,scope,ct);
            Check(ceilingAuthority is not null&&ceilingAuthority.Authority.Scope==scope&&
                ceilingAuthority.Authority.Actions==(C06OwnerAdminActions.IssueCeiling|C06OwnerAdminActions.RevokeCeiling)&&
                ceilingAuthority.Authority.MayAssign&&ceilingAuthority.Authority.MayRevoke,"exact scoped authority");
            var revocation=await store.ReadAuthorityAsync(a,revoke,scope,ct);
            Check(revocation is not null&&revocation.Authority.Actions==C06OwnerAdminActions.RevokeCeiling&&
                !revocation.Authority.MayAssign&&!revocation.Authority.MayRevoke,"revoke-only authority remains narrow");
            var root=await Root(a,scope);
            Check(root is not null&&root.RootApprovalReference==Id("9a")&&root.SourceGrantId==Id("9c")&&root.SourceRevision==1&&
                root.EffectiveCeiling.Actor==a.ActorId&&root.EffectiveCeiling.Scope==scope&&
                root.EffectiveCeiling.MayAssign&&!root.EffectiveCeiling.MayRevoke&&
                root.EffectiveCeiling.UntilUtc>now&&root.EffectiveCeiling.UntilUtc<=now.AddMinutes(30),
                "root projection narrows raw ceiling flags and expiration");
            Check(await store.ReadAuthorityAsync(foreign,roleB,null,ct) is not null&&
                (await Root(foreign,scopeB)) is {EffectiveCeiling.MayRevoke:true},"colliding independent tenant root");
            Check(await store.ReadAuthorityAsync(a,role,scope,ct) is null,"catalogue approval cannot substitute scoped authority");
            Check(await store.ReadAuthorityAsync(a,scoped,null,ct) is null,"scope cannot substitute catalogue");
            Check(await store.ReadAuthorityAsync(a,role with {ApprovalReference=Guid.NewGuid()},null,ct) is null,"invented approval reference");
            Check(await store.ReadAuthorityAsync(a,role with {AuthorityRevision=2},null,ct) is null,"stale approval revision");
            Check(await store.ReadAuthorityAsync(a,role with {EntitlementRevision=2},null,ct) is null,"stale entitlement selector");
            Check(await store.ReadAuthorityAsync(other,role,null,ct) is null,"owner authority not transferable to employee");
            Check(await store.ReadAuthorityAsync(foreign,role,null,ct) is null,"tenant A binding rejected in tenant B");
            Check(await store.ReadAuthorityAsync(a,roleB,null,ct) is null,"tenant B binding rejected in tenant A");
            Check(await store.ReadAuthorityAsync(a,scoped,scope with {Branch=TenantBranchId.From(Id("72"))},ct) is null,"foreign branch approval");
            Check(await store.ReadAuthorityAsync(a,scoped,scope with {Resource=TenantResourceId.From(Id("74"))},ct) is null,"foreign resource approval");
            Check(await store.ReadAuthorityAsync(a,scoped,scope with {Action=TenantRequiredAction.FromServerPolicy("cases.read")},ct) is null,"unregistered action approval");
            var staleAccount=Identity(t,Id("31"),Id("41"),accountRevision:2);
            var staleMembership=Identity(t,Id("31"),Id("41"),membershipRevision:2);
            var staleCatalog=Identity(t,Id("31"),Id("41"),catalogRevision:2);
            foreach(var stale in new[]{staleAccount,staleMembership,staleCatalog})
            {
                Check(await store.ReadAuthorityAsync(stale,role,null,ct) is null,"stale identity cannot read approval");
                Check(await Root(stale,scope) is null,"stale identity cannot read root");
            }
            Check(await Root(a,scope,reference:Guid.NewGuid()) is null,"invented root reference denied");
            Check(await Root(a,scope,ceilingRevision:2) is null,"terminal ceiling revision denied");
            Check(await Root(a,scope,source:Guid.NewGuid()) is null,"invented source grant denied");
            Check(await Root(a,scope,sourceRevision:2) is null,"stale source revision denied");
            Check(await Root(a,scope,entitlementRevision:2) is null,"stale root entitlement denied");
            Check(await Root(other,scope) is null,"employee cannot borrow root");
            Check(await Root(a,scopeB) is null,"cross-tenant root denied");
            Check(await Root(a,scope with {Resource=TenantResourceId.From(Id("74"))}) is null,"root resource exact");
            Check(root is not null&&!root.ToString().Contains(Id("9c").ToString(),StringComparison.OrdinalIgnoreCase),
                "root snapshot representation redacted");
        }
        else if(phase=="withdrawn")
        {
            Check(await store.ReadAuthorityAsync(a,role,null,ct) is null,"withdrawn approval not returned");
            Check(await store.ReadAuthorityAsync(a,role with {AuthorityRevision=2},null,ct) is null,"terminal approval cannot authorize");
            Check(await Root(a,scope) is null,"withdrawn root not returned");
            Check(await store.ReadAuthorityAsync(a,scoped,scope,ct) is not null,"unrelated scoped approval unchanged");
            Check(await store.ReadAuthorityAsync(foreign,roleB,null,ct) is not null&&await Root(foreign,scopeB) is not null,
                "tenant B sources unaffected by A withdrawal");
        }
        else
        {
            Check(await store.ReadAuthorityAsync(a,scoped,scope,ct) is null,"real changed entitlement invalidates still-unwithdrawn approval");
            Check(await store.ReadAuthorityAsync(a,scoped with {EntitlementRevision=2},scope,ct) is null,
                "new entitlement cannot revive old approval");
            Check(await Root(foreign,scopeB) is null,"real source grant revocation invalidates unwithdrawn root");
            Check(await store.ReadAuthorityAsync(foreign,roleB,null,ct) is not null,"unrelated tenant catalogue authority remains independent");
        }
        await tx.RollbackAsync(ct);
        try
        {
            await store.ReadAuthorityAsync(a,role,null,ct);
            throw new InvalidOperationException("Completed source transaction reused.");
        }
        catch(InvalidOperationException ex) when(ex.Message=="Serializable owner authority sources transaction required.")
        {Check(true,"completed source transaction cannot be reused");}
        Console.WriteLine($"PASS C06-11 OWNER AUTHORITY SOURCES MYSQL phase={phase} checks={checks}; read-only metadata, no MFA or administration write");
    }
}
