using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;

internal static class RootGovernanceContracts
{
    internal static void Run(Action<bool,string> check,C06OperationalMembershipContext identity,C06DelegationScope scope)
    {
        var now=identity.VerifiedAtUtc;var earlier=now.AddMinutes(-1);
        var owner=identity.ActorId;var member=identity.MembershipId;var tenant=scope.Tenant;
        var proposer=TenantActorId.From(Guid.NewGuid());var ratifier=TenantActorId.From(Guid.NewGuid());
        var resourceOwner=TenantActorId.From(Guid.NewGuid());var sourceId=Guid.NewGuid();
        var from=now.AddHours(-2);var until=now.AddHours(2);
        var ownerRow=new C06CeilingRecipient(tenant,owner,member,identity.MembershipRevision,identity.AccountRevision,
            "OWNER",true,true,true,from,until);
        var raw=new C06DelegationCeiling(scope,owner,member,1,true,true,from,until,null);
        var source=new C06OwnerReadSource(tenant,owner,scope.Branch,null,sourceId,2,"RESOURCE_READ",2,1,from,until,null);
        var entitlement=new C06OwnerAdminEntitlement(tenant,3,true,from,until);
        var terms=new C06RootIssueTerms(identity.AccountRevision,identity.MembershipRevision,3,4,1,sourceId,2,
            resourceOwner,true,false,now.AddHours(1));
        var issue=new C06RootGovernanceIntent(C06RootGovernanceCommand.Issue,Guid.NewGuid(),scope,owner,member,
            Guid.NewGuid(),0,7,earlier.AddMinutes(5),terms,null);
        var live=new C06LockedRootIssueEvidence(ownerRow,raw,source,entitlement,resourceOwner,true,4,true,true);
        C06RootGovernanceAuthority Authority(C06RootGovernanceIntent i,TenantActorId actor,C06RootGovernanceStage stage)=>
            new(Guid.NewGuid(),1,actor,2,Guid.NewGuid(),3,true,true,i.Scope,i.Owner,i.OwnerMembershipId,
                i.Command,stage,i.PolicyRevision,i.Command==C06RootGovernanceCommand.Issue,
                i.Command==C06RootGovernanceCommand.Issue,from,until,null);
        C06RootGovernanceProof Proof(C06RootGovernanceIntent i,C06RootGovernanceAuthority a,DateTimeOffset time)=>
            new(Guid.NewGuid(),i,a.Stage,a.AuthorityId,a.Revision,a.AccountRevision,Guid.NewGuid(),
                TrustedActorSessionSnapshot.RestoreFromTrustedIdentityProvider(a.Actor,ActorSessionState.Active,3,
                    from,time,time.AddMinutes(10)),a.FactorId,a.FactorRevision,time.AddSeconds(-10),time);
        C06LockedRootGovernanceEvidence Evidence(C06RootGovernanceIntent i,C06LockedRootIssueEvidence? l,
            C06OwnerRootApproval? existing=null)
        {
            var a=Authority(i,proposer,C06RootGovernanceStage.Propose);
            var b=Authority(i,ratifier,C06RootGovernanceStage.Ratify);
            return new(i,scope,i.PolicyRevision,a,b,Proof(i,a,earlier),Proof(i,b,now),existing,existing,false,l,now);
        }
        C06LockedRootGovernanceEvidence Rebind(C06LockedRootGovernanceEvidence e,C06RootGovernanceIntent i)=>
            e with {Intent=i,ProposalProof=e.ProposalProof with {Intent=i},RatificationProof=e.RatificationProof with {Intent=i}};
        void Deny(C06LockedRootGovernanceEvidence? e,string label)=>
            check(C06RootGovernancePolicy.Decide(e) is null,"root governance "+label);
        var valid=Evidence(issue,live);
        var root=C06RootGovernancePolicy.Decide(valid);
        check(root is {Revision:1,WithdrawnAtUtc:null}&&root.Reference==issue.RootReference&&
            root.RecordedAtUtc==now&&root.ApprovedCeiling.FromUtc==now&&root.ApprovedCeiling.UntilUtc==terms.UntilUtc&&
            root.ApprovedCeiling.MayAssign&&!root.ApprovedCeiling.MayRevoke&&root.SourceGrantId==sourceId,
            "root governance independent exact issue without backdating");
        Deny(null,"missing evidence");
        Deny(valid with {ProposalProof=null!},"missing first consumed proof");
        Deny(valid with {RatificationProof=null!},"missing independent ratification");
        Deny(valid with {RequestAlreadyFinalized=true},"terminal request cannot replay");
        Deny(valid with {CurrentPolicyRevision=8},"changed governance policy");
        Deny(valid with {VerifiedScope=scope with {Tenant=TenantId.From(Guid.NewGuid())}},"foreign tenant");
        Deny(valid with {VerifiedScope=scope with {Branch=TenantBranchId.From(Guid.NewGuid())}},"foreign branch");
        Deny(valid with {VerifiedScope=scope with {Resource=TenantResourceId.From(Guid.NewGuid())}},"foreign resource");
        Deny(valid with {Proposer=valid.Proposer with {WithdrawnAtUtc=now}},"withdrawn original approval authority");
        Deny(valid with {Ratifier=valid.Ratifier with {ActorActive=false}},"inactive ratifier");
        Deny(valid with {Proposer=valid.Proposer with {MailboxVerified=false}},"unverified proposer");
        Deny(valid with {Ratifier=valid.Ratifier with {Revision=2}},"changed authority revision");
        Deny(valid with {Proposer=valid.Proposer with {AccountRevision=3}},"changed proposer account");
        Deny(valid with {Ratifier=valid.Ratifier with {FactorRevision=4}},"changed ratifier factor");
        Deny(valid with {Proposer=valid.Proposer with {UntilUtc=now}},"expired first authority");
        Deny(valid with {Ratifier=valid.Ratifier with {MayAssign=false}},"ratifier cannot amplify scope");
        Deny(valid with {Ratifier=valid.Ratifier with {Stage=C06RootGovernanceStage.Propose}},"stage separation");
        var sameActor=valid.Ratifier with {Actor=proposer};
        Deny(valid with {Ratifier=sameActor,RatificationProof=Proof(issue,sameActor,now)},"same actor cannot ratify own proposal");
        var ownerAuthority=valid.Proposer with {Actor=owner};
        Deny(valid with {Proposer=ownerAuthority,ProposalProof=Proof(issue,ownerAuthority,earlier)},"owner cannot approve own root");
        var conflict=valid.Ratifier with {Actor=resourceOwner};
        Deny(valid with {Ratifier=conflict,RatificationProof=Proof(issue,conflict,now)},"resource owner cannot ratify own scope");
        var sharedAuthority=valid.Ratifier with {AuthorityId=valid.Proposer.AuthorityId};
        Deny(valid with {Ratifier=sharedAuthority,RatificationProof=Proof(issue,sharedAuthority,now)},"separate authorities required");
        Deny(valid with {RatificationProof=valid.RatificationProof with {ProofId=valid.ProposalProof.ProofId}},"proof cannot be consumed twice");
        Deny(valid with {RatificationProof=valid.RatificationProof with {SessionId=valid.ProposalProof.SessionId}},"independent sessions required");
        var sharedFactor=valid.Ratifier with {FactorId=valid.Proposer.FactorId};
        Deny(valid with {Ratifier=sharedFactor,RatificationProof=Proof(issue,sharedFactor,now)},"independent factors required");
        Deny(valid with {RatificationProof=valid.RatificationProof with {IssuedAtUtc=earlier.AddSeconds(-1)}},"ratification proof not issued before proposal");
        Deny(valid with {ProposalProof=valid.ProposalProof with {IssuedAtUtc=earlier.AddMinutes(-6)}},"expired proposal MFA proof");
        Deny(valid with {RatificationProof=Proof(issue,valid.Ratifier,earlier)},"ratification not consumed at server clock");
        Deny(valid with {ProposalProof=Proof(issue,valid.Proposer,now)},"proposal must precede ratification");
        Deny(valid with {RatificationProof=valid.RatificationProof with {Intent=issue with {RequestId=Guid.NewGuid()}}},"different operation intent");
        // Both issuance and withdrawal have the same independent proposal lifetime.
        var boundaryIssue=issue with {DeadlineUtc=now.AddTicks(1)};
        var boundary=Rebind(valid,boundaryIssue) with
        {ProposalProof=Proof(boundaryIssue,valid.Proposer,now.AddMinutes(-5).AddTicks(1))};
        check(C06RootGovernancePolicy.Decide(boundary) is {Revision:1},
            "root governance issue accepts exact maximum proposal window before deadline");
        Deny(Rebind(valid,issue with {DeadlineUtc=earlier.AddMinutes(5).AddTicks(1)}),
            "issue rejects overlong deadline even with prompt ratification");
        Deny(boundary with {ProposalProof=Proof(boundaryIssue,valid.Proposer,now.AddMinutes(-5))},
            "stale proposal cannot be ratified with freshly consumed second proof");
        Deny(Rebind(boundary,boundaryIssue with {DeadlineUtc=now}),
            "proposal window is exclusive at the deadline");
        Deny(Rebind(valid,issue with {DeadlineUtc=now}),"proposal deadline expired");
        Deny(Rebind(valid,issue with {DeadlineUtc=until.AddSeconds(1)}),"deadline exceeds originating authority");
        Deny(Rebind(valid,issue with {ExpectedRevision=1}),"issue is absent-to-one only");
        Deny(valid with {ExistingByReference=root},"reference already exists");
        Deny(valid with {ExistingByScope=root},"scope cannot be reused");
        Deny(valid with {Issuance=live with {CatalogRevision=5}},"catalogue revision changed");
        Deny(valid with {Issuance=live with {TenantActive=false}},"inactive tenant");
        Deny(valid with {Issuance=live with {BranchActive=false}},"inactive branch");
        Deny(valid with {Issuance=live with {ResourceActive=false}},"inactive resource");
        Deny(valid with {Issuance=live with {ResourceOwner=proposer}},"resource ownership changed");
        Deny(valid with {Issuance=live with {Owner=ownerRow with {RoleCode="ADMIN"}}},"recipient must be owner");
        Deny(valid with {Issuance=live with {Owner=ownerRow with {MembershipActive=false}}},"owner membership inactive");
        Deny(valid with {Issuance=live with {Owner=ownerRow with {AccountRevision=ownerRow.AccountRevision+1}}},"owner security revision changed");
        Deny(valid with {Issuance=live with {Entitlement=entitlement with {Enabled=false}}},"commercial suspension");
        Deny(valid with {Issuance=live with {Entitlement=entitlement with {Revision=4}}},"commercial revision changed");
        Deny(valid with {Issuance=live with {RawCeiling=raw with {MayAssign=false}}},"raw ceiling cannot be amplified");
        Deny(valid with {Issuance=live with {RawCeiling=raw with {RevokedAtUtc=now}}},"revoked raw ceiling");
        Deny(valid with {Issuance=live with {Source=source with {MatchingGrantCount=2}}},"ambiguous direct sources");
        Deny(valid with {Issuance=live with {Source=source with {GrantId=Guid.NewGuid()}}},"substituted direct grant");
        Deny(valid with {Issuance=live with {Source=source with {Revision=3}}},"stale direct grant revision");
        Deny(valid with {Issuance=live with {Source=source with {RevokedAtUtc=now}}},"withdrawn direct grant");
        Deny(valid with {Issuance=live with {Source=source with {ScopeKind=1,Resource=scope.Resource}}},"foreign owned resource not covered by exact grant");
        Deny(Rebind(valid,issue with {Issue=terms with {MayAssign=false,MayRevoke=false}}),"empty issue faculties");
        Deny(Rebind(valid,issue with {Issue=terms with {UntilUtc=until.AddTicks(1)}}),"issue cannot outlive any source");
        // A previously issued root is an exact historical target, not a live
        // source to be re-used for withdrawal. It predates the new proposal.
        var old=(root!) with {RecordedAtUtc=now.AddMinutes(-20),
            ApprovedCeiling=root!.ApprovedCeiling with {FromUtc=now.AddMinutes(-20),UntilUtc=now.AddMinutes(-5)}};
        var withdraw=issue with {Command=C06RootGovernanceCommand.Withdraw,RequestId=Guid.NewGuid(),
            ExpectedRevision=1,Issue=null,WithdrawalTarget=old};
        var terminal=Evidence(withdraw,null,old);
        var revoked=C06RootGovernancePolicy.Decide(terminal);
        check(revoked==(old with {Revision=2,WithdrawnAtUtc=now}),
            "root governance independent terminal withdrawal of expired root without live source");
        var boundaryWithdraw=withdraw with {DeadlineUtc=now.AddTicks(1)};
        var terminalBoundary=Rebind(terminal,boundaryWithdraw) with
        {ProposalProof=Proof(boundaryWithdraw,terminal.Proposer,now.AddMinutes(-5).AddTicks(1))};
        check(C06RootGovernancePolicy.Decide(terminalBoundary)==revoked,
            "root governance withdrawal accepts exact maximum proposal window before deadline");
        Deny(Rebind(terminal,withdraw with {DeadlineUtc=earlier.AddMinutes(5).AddTicks(1)}),
            "withdrawal rejects overlong deadline even with prompt ratification");
        Deny(terminal with {ExistingByScope=null},"missing exact historic scope");
        Deny(terminal with {ExistingByReference=old with {SourceGrantRevision=old.SourceGrantRevision+1}},"substituted withdrawal target");
        Deny(terminal with {ExistingByScope=old with {Revision=2,WithdrawnAtUtc=now}},"terminal cannot replay");
        Deny(terminal with {Issuance=live},"withdrawal never uses live private-read source");
        Deny(terminal with {Ratifier=terminal.Ratifier with {MayRevoke=true}},"withdraw authority cannot carry issuance faculties");
        Deny(Rebind(terminal,withdraw with {Issue=terms}),"withdraw cannot introduce issuance terms");
        Deny(Rebind(terminal,withdraw with {RootReference=Guid.NewGuid()}),"withdraw cannot replace exact root reference");
        Deny(Rebind(terminal,withdraw with {ExpectedRevision=0}),"withdraw requires exact revision");
        check(!valid.ToString().Contains(issue.RequestId.ToString(),StringComparison.OrdinalIgnoreCase)&&
            !valid.ProposalProof.ToString().Contains(valid.ProposalProof.ProofId.ToString(),StringComparison.OrdinalIgnoreCase),
            "root governance evidence representations redact identifiers");
    }
}
