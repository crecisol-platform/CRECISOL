using System.Data;
using System.Security.Cryptography;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using MySqlConnector;

internal static class RootGovernanceSourcesFixture
{
    internal static async Task Run()
    {
        var phase=Environment.GetEnvironmentVariable("C06_ROOT_GOVERNANCE_READER_PHASE");
        if(phase is not ("current" or "authority-withdrawn" or "stale" or "rebound" or "binding-withdrawn" or "retired" or "policy-bound-initial" or "policy-bound-late" or "policy-bound-superseded"))
            throw new InvalidOperationException("Unknown root governance fixture phase.");
        var dsn=Environment.GetEnvironmentVariable("C06_ROOT_GOVERNANCE_READER_DSN")??
            throw new InvalidOperationException("Disposable root source DSN required.");
        var cfg=new MySqlConnectionStringBuilder(dsn);
        if(cfg.Server!="127.0.0.1"||cfg.Database!="crecisol_c05"||cfg.Port==3306||
           cfg.UserID!="c06_root_reader_test")
            throw new InvalidOperationException("Only disposable root governance source fixture allowed.");
        await using var db=new MySqlConnection(cfg.ConnectionString);
        await db.OpenAsync();
        var ct=CancellationToken.None;
        int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 ROOT SOURCE READ FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 ROOT SOURCE READ "+label);
        }
        async Task NoPrivilege(string sql,string label)
        {
            await using var cmd=new MySqlCommand(sql,db);
            try { await cmd.ExecuteNonQueryAsync(ct);throw new InvalidOperationException("Unexpected root reader privilege."); }
            catch(MySqlException ex) when(ex.Number is 1142 or 1143){Check(true,label);}
        }
        await NoPrivilege("SELECT password_phc FROM c05_platform_operator LIMIT 1","root reader cannot inspect password");
        await NoPrivilege("SELECT mailbox_ciphertext FROM c05_identity_account LIMIT 1","root reader cannot inspect tenant mailbox");
        await NoPrivilege("SELECT display_reference FROM c05_identity_private_resource LIMIT 1","root reader cannot inspect private content");
        await NoPrivilege("UPDATE c06_root_governance_authority SET revision=revision WHERE 1=0","root reader cannot alter authority");
        await NoPrivilege("DELETE FROM c06_root_actor_binding WHERE 1=0","root reader cannot erase bindings");
        await NoPrivilege("INSERT INTO c06_root_factor_identity SELECT * FROM c06_root_factor_identity WHERE 1=0","root reader cannot mint factor");
        await using(var weak=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct))
        {
            try
            {
                await new MySqlC06RootGovernanceSources(db,weak).ReadAuthorityAsync(null,default,null,null,default,default,ct);
                throw new InvalidOperationException("Weak root source isolation allowed.");
            }
            catch(InvalidOperationException ex) when(ex.Message=="Serializable root governance sources transaction required.")
            {Check(true,"weak isolation rejected");}
            await weak.RollbackAsync(ct);
        }
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        var now=new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await clock.ExecuteScalarAsync(ct))!,DateTimeKind.Utc));
        Guid Id(string hex)=>new(Convert.FromHexString(string.Concat(Enumerable.Repeat(hex,16))),bigEndian:true);
        TenantActorId Actor(string hex)=>TenantActorId.From(Id(hex));
        var t=TenantId.From(Id("11"));var u=TenantId.From(Id("22"));
        var scope=new C06DelegationScope(t,TenantBranchId.From(Id("71")),TenantResourceId.From(Id("73")),
            TenantRequiredAction.FromServerPolicy("identity.private.read"));
        var issue=new C06RootGovernanceIntent(C06RootGovernanceCommand.Issue,Guid.NewGuid(),scope,Actor("31"),Id("41"),
            Guid.NewGuid(),0,1,now.AddMinutes(4),new(1,1,1,1,1,Guid.NewGuid(),1,Actor("32"),true,false,now.AddMinutes(5)),null);
        var foreign=issue with {Scope=scope with {Tenant=u},Owner=Actor("33"),OwnerMembershipId=Id("43"),
            Issue=issue.Issue! with {ResourceOwner=Actor("33")}};
        var first=new C06RootAuthorityReference(Id("e1"),Id("f1"),1,Id("b1"),1,1);
        var second=new C06RootAuthorityReference(Id("e2"),Id("f2"),1,Id("b2"),1,1);
        var withdrawFirst=new C06RootAuthorityReference(Id("e4"),Id("f4"),1,Id("b1"),1,1);
        var withdrawSecond=new C06RootAuthorityReference(Id("e5"),Id("f5"),1,Id("b2"),1,1);
        var rebound=new C06RootAuthorityReference(Id("e6"),Id("f6"),1,Id("b1"),2,2);
        // Synthetic historic root shape, not a persisted 034 approval. The
        // reader projects authority only, never validates or applies the root.
        var historic=new C06OwnerRootApproval(Guid.NewGuid(),1,
            new C06DelegationCeiling(scope,Actor("31"),Id("41"),1,true,false,
                now.AddHours(-2),now.AddHours(-1),null),1,1,1,Guid.NewGuid(),1,
            Actor("32"),now.AddHours(-2),null);
        var withdraw=issue with {Command=C06RootGovernanceCommand.Withdraw,
            RootReference=historic.Reference,ExpectedRevision=1,Issue=null,WithdrawalTarget=historic};
        var key=Enumerable.Repeat((byte)0x11,32).ToArray();
        var seedA=Enumerable.Repeat((byte)1,20).ToArray();
        var seedB=Enumerable.Repeat((byte)2,20).ToArray();
        var macA=C06RootFactorCommitment.Compute(key,seedA);
        var macB=C06RootFactorCommitment.Compute(key,seedB);
        try
        {
            Check(!CryptographicOperations.FixedTimeEquals(macA,macB),"different real synthetic seeds have different commitments");
            Check(macA.Length==32&&macB.Length==32,"commitments fixed length");
            try
            {
                C06RootFactorCommitment.Compute(key,new byte[20]);
                throw new InvalidOperationException("Zero seed accepted.");
            }
            catch(InvalidOperationException ex) when(ex.Message=="Protected root factor provenance required.")
            {Check(true,"zero seed denied");}
            var store=new MySqlC06RootGovernanceSources(db,tx);
            Task<C06RootAuthoritySource?> Read(C06RootGovernanceIntent i,C06RootGovernanceStage stage,
                TenantActorId actor,C06RootAuthorityReference reference,byte[] mac,DateTimeOffset? at=null)=>
                store.ReadAuthorityAsync(i,stage,actor,reference,at??now,mac,ct);
            if(phase.StartsWith("policy-bound-",StringComparison.Ordinal))
            {
                Task<C06PolicyBoundRootAuthority?> Bound(C06RootGovernanceIntent i,C06RootGovernanceStage stage,
                    TenantActorId actor,C06RootAuthorityReference reference,byte[] mac)=>
                    store.ReadPolicyBoundAuthorityAsync(i,stage,actor,reference,now,mac,ct);
                var raw=await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first,macA);
                var foreignRaw=await Read(foreign,C06RootGovernanceStage.Propose,Actor("a1"),first,macA);
                Check(raw is not null&&foreignRaw is not null,"raw sources still exist in both tenants");
                var bound=await Bound(issue,C06RootGovernanceStage.Propose,Actor("a1"),first,macA);
                var foreignBound=await Bound(foreign,C06RootGovernanceStage.Propose,Actor("a1"),first,macA);
                Check(foreignBound is null,phase=="policy-bound-initial"
                    ?"missing foreign policy denies otherwise valid authority"
                    :"later foreign policy cannot activate pre-recorded authority");
                if(phase!="policy-bound-superseded")
                {
                    Check(bound is not null&&bound.Policy.Tenant==t&&bound.Policy.Revision==1&&
                        bound.Policy.ApprovalReference==Id("90")&&bound.Source.Authority==raw!.Authority,
                        "current policy and exact proposer share transaction");
                    Check(await Bound(issue,C06RootGovernanceStage.Ratify,Actor("a2"),second,macB) is not null,
                        "current policy binds independent ratifier");
                    Check(await Bound(withdraw,C06RootGovernanceStage.Propose,Actor("a1"),withdrawFirst,macA) is not null,
                        "current policy binds terminal-only authority");
                    Check(await Bound(issue,C06RootGovernanceStage.Propose,Actor("a1"),first,macB) is null,
                        "policy cannot substitute actual factor");
                    Check(await Bound(issue with {DeadlineUtc=now},C06RootGovernanceStage.Propose,Actor("a1"),first,macA) is null,
                        "expired intent deadline denied");
                    Check(bound is not null&&await Bound(issue with {DeadlineUtc=bound.Policy.UntilUtc.AddTicks(10)},
                        C06RootGovernanceStage.Propose,Actor("a1"),first,macA) is null,
                        "deadline cannot outlive current policy epoch");
                    Check(bound is not null&&await Bound(issue with {DeadlineUtc=bound.Policy.UntilUtc},
                        C06RootGovernanceStage.Propose,Actor("a1"),first,macA) is not null,
                        "deadline at exclusive policy boundary allowed before expiry");
                }
                else
                {
                    Check(bound is null,"superseded policy denies existing proposer");
                    Check(await Bound(withdraw,C06RootGovernanceStage.Propose,Actor("a1"),withdrawFirst,macA) is null,
                        "superseded policy denies existing terminal authority");
                    var issue2=issue with {PolicyRevision=2};
                    var withdrawal2=withdraw with {PolicyRevision=2};
                    var newIssue=new C06RootAuthorityReference(Id("e7"),Id("f7"),1,Id("b1"),1,1);
                    var newWithdrawal=new C06RootAuthorityReference(Id("e8"),Id("f8"),1,Id("b1"),1,1);
                    Check(await Read(issue2,C06RootGovernanceStage.Propose,Actor("a1"),newIssue,macA) is not null,
                        "new raw issuance source exists");
                    Check(await Bound(issue2,C06RootGovernanceStage.Propose,Actor("a1"),newIssue,macA) is null,
                        "current policy disables even newly recorded issuance source");
                    var terminal=await Bound(withdrawal2,C06RootGovernanceStage.Propose,Actor("a1"),newWithdrawal,macA);
                    Check(terminal is not null&&terminal.Policy.Revision==2&&!terminal.Policy.IssueEnabled&&
                        terminal.Policy.WithdrawalEnabled&&!terminal.Source.Authority.MayAssign&&!terminal.Source.Authority.MayRevoke,
                        "explicit new terminal-only authority remains available");
                }
                await tx.RollbackAsync(ct);
                try
                {
                    await Bound(issue,C06RootGovernanceStage.Propose,Actor("a1"),first,macA);
                    throw new InvalidOperationException("Completed composed transaction reused.");
                }
                catch(InvalidOperationException ex) when(ex.Message=="Serializable root governance sources transaction required.")
                {Check(true,"completed composed transaction rejected");}
                Console.WriteLine($"PASS C06-11 ROOT POLICY BOUND MYSQL phase={phase} checks={checks}; metadata only, no MFA");
                return;
            }
            var a=await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first,macA);
            var b=await Read(issue,C06RootGovernanceStage.Ratify,Actor("a2"),second,macB);
            var c=await Read(foreign,C06RootGovernanceStage.Propose,Actor("a1"),first,macA);
            var w1=await Read(withdraw,C06RootGovernanceStage.Propose,Actor("a1"),withdrawFirst,macA);
            var w2=await Read(withdraw,C06RootGovernanceStage.Ratify,Actor("a2"),withdrawSecond,macB);
            var fresh=await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),rebound,macA);
            if(phase!="retired")
            {
                Check(b is not null&&b.Authority.Actor==Actor("a2")&&b.Authority.Stage==C06RootGovernanceStage.Ratify,
                    "unrelated ratifier remains available");
                Check(w2 is not null&&w2.Authority.Command==C06RootGovernanceCommand.Withdraw&&
                    !w2.Authority.MayAssign&&!w2.Authority.MayRevoke,"separate terminal-only ratifier source");
            }
            else
            {
                Check(b is null&&w2 is null,"retirement alone denies otherwise-current ratifier and binding");
            }
            if(phase=="current")
            {
                Check(a is not null&&a.Authority.Actor==Actor("a1")&&a.Authority.Scope==scope&&
                    a.Authority.FactorId==first.FactorId&&a.Authority.FactorRevision==1&&a.Authority.AccountRevision==1&&
                    a.Authority.MayAssign&&!a.Authority.MayRevoke&&a.RegistrationReference==Id("d1"),
                    "exact independent proposer and registered provenance");
                Check(c is not null&&c.Authority.Scope.Tenant==u&&c.Authority.Owner==Actor("33"),"colliding tenant reference resolves exact owner");
                Check(await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first,macB) is null,"wrong actual factor commitment denied");
                Check(await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first,new byte[32]) is null,"zero commitment denied");
                Check(await Read(issue,C06RootGovernanceStage.Ratify,Actor("a1"),first,macA) is null,"proposer cannot substitute ratifier");
                Check(await Read(issue,C06RootGovernanceStage.Propose,Actor("a2"),first,macA) is null,"another actor cannot borrow authority");
                Check(await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first with {FactorId=Id("b2")},macA) is null,"foreign factor denied");
                Check(await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first with {FactorRevision=2},macA) is null,"invented factor revision denied");
                Check(await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first with {AccountRevision=2},macA) is null,"invented account revision denied");
                Check(await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first with {ApprovalReference=Guid.NewGuid()},macA) is null,"invented approval denied");
                Check(await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first with {AuthorityRevision=2},macA) is null,"terminal authority selector denied");
                Check(await Read(issue with {PolicyRevision=2},C06RootGovernanceStage.Propose,Actor("a1"),first,macA) is null,"different policy revision denied");
                Check(await Read(issue with {Scope=scope with {Tenant=u}},C06RootGovernanceStage.Propose,Actor("a1"),first,macA) is null,"foreign tenant cannot borrow owner authority");
                Check(await Read(issue with {Scope=scope with {Branch=TenantBranchId.From(Id("72"))}},C06RootGovernanceStage.Propose,Actor("a1"),first,macA) is null,"foreign branch denied");
                Check(await Read(issue with {Scope=scope with {Resource=TenantResourceId.From(Id("74"))}},C06RootGovernanceStage.Propose,Actor("a1"),first,macA) is null,"foreign resource denied");
                Check(await Read(issue with {Scope=scope with {Action=TenantRequiredAction.FromServerPolicy("cases.read")}},C06RootGovernanceStage.Propose,Actor("a1"),first,macA) is null,"other action denied");
                Check(w1 is not null&&w1.Authority.Command==C06RootGovernanceCommand.Withdraw&&
                    !w1.Authority.MayAssign&&!w1.Authority.MayRevoke,"independent withdrawal source for expired historical root shape");
                Check(await Read(withdraw,C06RootGovernanceStage.Propose,Actor("a1"),first,macA) is null,"issuance source cannot withdraw");
                Check(await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),withdrawFirst,macA) is null,"withdrawal source cannot issue");
                Check(await Read(withdraw,C06RootGovernanceStage.Ratify,Actor("a1"),withdrawFirst,macA) is null,"withdrawal stage cannot be substituted");
                // D has the ratifier's conflict login HMAC but is not the
                // current resource owner. Verify historical conflict separately.
                var previous=withdraw with {WithdrawalTarget=historic with {ResourceOwner=Actor("34")}};
                Check(await Read(previous,C06RootGovernanceStage.Propose,Actor("a1"),withdrawFirst,macA) is not null,
                    "withdrawal source need not match the current resource owner");
                Check(await Read(previous,C06RootGovernanceStage.Ratify,Actor("a2"),withdrawSecond,macB) is null,
                    "historical owner login conflict denied independently of current owner");
                Check(fresh is null,"unregistered replacement authority denied");
                Check(await Read(issue with {Issue=issue.Issue! with {ResourceOwner=Actor("33")}},C06RootGovernanceStage.Propose,Actor("a1"),first,macA) is null,"resource owner substitution denied");
                Check(await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first,macA,now.AddHours(1)) is null,"future client clock denied");
                Check(a is not null&&!a.ToString().Contains(Id("d1").ToString(),StringComparison.OrdinalIgnoreCase),"source representation redacts provenance");
            }
            else if(phase=="authority-withdrawn")
            {
                Check(a is null&&c is not null&&w1 is not null,
                    "authority withdrawal alone denies only the exact tenant and command");
                Check(fresh is null,"no replacement source created by withdrawal");
            }
            else
            {
                Check(a is null&&c is null&&w1 is null,
                    "historical authority denied after account or factor changes");
                if(phase=="rebound")
                    Check(fresh is not null&&fresh.Authority.AccountRevision==2&&fresh.Authority.FactorRevision==2,
                        "new explicit authority can bind the current revision without reviving history");
                else
                    Check(fresh is null,phase=="binding-withdrawn"
                        ?"binding withdrawal alone denies current authority"
                        :"no current replacement source available");
            }
            await tx.RollbackAsync(ct);
            try
            {
                await Read(issue,C06RootGovernanceStage.Propose,Actor("a1"),first,macA);
                throw new InvalidOperationException("Completed root source transaction reused.");
            }
            catch(InvalidOperationException ex) when(ex.Message=="Serializable root governance sources transaction required.")
            {Check(true,"completed transaction rejected");}
        }
        finally
        {
            foreach(var data in new[]{key,seedA,seedB,macA,macB})CryptographicOperations.ZeroMemory(data);
        }
        Console.WriteLine($"PASS C06-11 ROOT SOURCE MYSQL phase={phase} checks={checks}; synthetic factor provenance and locked metadata, not MFA");
    }
}
