using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;

internal static class SubordinateCeilingUseContracts
{
    internal static void Run(Action<bool,string> check)
    {
        var now=new DateTimeOffset(2026,11,30,21,0,0,TimeSpan.Zero);
        var issued=now.AddMinutes(-10);var until=now.AddMinutes(20);
        var tenant=TenantId.From(Guid.NewGuid());var foreign=TenantId.From(Guid.NewGuid());
        var owner=TenantActorId.From(Guid.NewGuid());var admin=TenantActorId.From(Guid.NewGuid());
        var resourceOwner=TenantActorId.From(Guid.NewGuid());var stranger=TenantActorId.From(Guid.NewGuid());
        var ownerMember=Guid.NewGuid();var adminMember=Guid.NewGuid();var sourceId=Guid.NewGuid();
        var scope=new C06DelegationScope(tenant,TenantBranchId.From(Guid.NewGuid()),TenantResourceId.From(Guid.NewGuid()),
            TenantRequiredAction.FromServerPolicy("identity.private.read"));
        var binding=new C06OwnerAdminBinding(tenant,Guid.NewGuid(),1,Guid.NewGuid(),4);
        var intent=new C06CeilingAdminIntent(binding,0,C06CeilingAdminCommand.Issue,scope,admin,adminMember,
            3,5,true,false,until,1,Guid.NewGuid(),sourceId,7);
        var proof=new C06OwnerAdminStepUp(intent,tenant,owner,ownerMember,Guid.NewGuid(),2,8,6,
            Guid.NewGuid(),3,1,9,issued);
        var issue=new C06SubordinateCeilingIssuance(Guid.NewGuid(),intent,proof,resourceOwner,issued);
        var ownerRow=new C06CeilingRecipient(tenant,owner,ownerMember,6,8,"OWNER",true,true,true,now.AddDays(-1),now.AddDays(1));
        var adminRow=new C06CeilingRecipient(tenant,admin,adminMember,3,5,"ADMIN",true,true,true,now.AddDays(-1),now.AddDays(1));
        var authority=new C06OwnerAdminAuthority(tenant,owner,ownerMember,8,6,binding.AuthorityId,1,
            binding.ApprovalReference,C06OwnerAdminActions.IssueCeiling|C06OwnerAdminActions.RevokeCeiling,scope,
            true,true,now.AddHours(-1),now.AddHours(2),null);
        var entitlement=new C06OwnerAdminEntitlement(tenant,4,true,now.AddDays(-1),now.AddDays(1));
        var parent=new C06DelegationCeiling(scope,owner,ownerMember,1,true,true,now.AddHours(-2),now.AddHours(3),null);
        var approved=parent with {MayRevoke=false,FromUtc=now.AddHours(-1),UntilUtc=now.AddHours(1)};
        var root=new C06OwnerRootApproval(intent.ParentRootApprovalReference,1,approved,8,6,4,sourceId,7,
            resourceOwner,now.AddMinutes(-30),null);
        var source=new C06OwnerReadSource(tenant,owner,scope.Branch,null,sourceId,7,"RESOURCE_READ",2,1,
            now.AddHours(-2),now.AddHours(3),null);
        var child=new C06DelegationCeiling(scope,admin,adminMember,1,true,false,issued,until,null);
        var e=new C06LockedSubordinateCeilingEvidence(issue,scope,resourceOwner,true,9,true,true,ownerRow,adminRow,
            authority,entitlement,root,parent,source,child,now);
        C06LockedSubordinateCeilingEvidence ChangeIntent(C06CeilingAdminIntent i)=>
            e with {Issuance=issue with {Intent=i,Proof=proof with {Intent=i}}};
        void Reject(C06LockedSubordinateCeilingEvidence? v,string label)=>
            check(C06SubordinateCeilingUsePolicy.Resolve(v) is null,"subordinate deny "+label);
        void Allow(C06LockedSubordinateCeilingEvidence v,string label)=>
            check(C06SubordinateCeilingUsePolicy.Resolve(v)==v.RawChild,"subordinate allow "+label);
        Allow(e,"exact independently issued child");
        Allow(e with {NowUtc=issued},"inclusive start");
        Allow(e with {NowUtc=until.AddTicks(-1)},"last instant before exclusive expiry");
        // An owner-only direct source is a second legitimate ABAC path.
        Allow(e with {CurrentResourceOwner=owner,Issuance=issue with {ResourceOwner=owner},
            Root=root with {ResourceOwner=owner},OwnerRead=source with {ScopeKind=1,Resource=scope.Resource}},"owner exact resource source");
        var revokeIntent=intent with {MayAssign=false,MayRevoke=true};
        Allow(ChangeIntent(revokeIntent) with {Root=root with {ApprovedCeiling=approved with {MayAssign=false,MayRevoke=true}},
            RawChild=child with {MayAssign=false,MayRevoke=true}},"bounded revoke-only ceiling is not an assignment");
        Reject(null,"missing evidence");
        Reject(e with {Issuance=null!},"raw child without issuance");
        Reject(e with {Root=null!},"missing root");
        Reject(e with {Authority=null!},"missing approval");
        Reject(e with {OwnerRead=null!},"missing original grant");
        Reject(e with {RawChild=null!},"missing raw child");
        Reject(e with {RawParent=null!},"missing raw parent");
        Reject(e with {NowUtc=until},"exclusive expiry");
        Reject(e with {NowUtc=issued.AddTicks(-1)},"before issue");
        Reject(e with {NowUtc=now.ToOffset(TimeSpan.FromHours(1))},"non UTC clock");
        Reject(e with {TenantActive=false},"suspended tenant");
        Reject(e with {CurrentCatalogRevision=10},"catalogue revision drift");
        Reject(e with {BranchActive=false},"disabled branch");
        Reject(e with {ResourceActive=false},"disabled resource");
        Reject(e with {CurrentResourceOwner=stranger},"changed ownership");
        Reject(e with {VerifiedScope=scope with {Tenant=foreign}},"cross tenant scope");
        Reject(e with {VerifiedScope=scope with {Branch=TenantBranchId.From(Guid.NewGuid())}},"cross branch scope");
        Reject(e with {VerifiedScope=scope with {Resource=TenantResourceId.From(Guid.NewGuid())}},"cross resource scope");
        Reject(ChangeIntent(intent with {Scope=scope with {Action=TenantRequiredAction.FromServerPolicy("cases.read")}}),"unregistered action");
        Reject(e with {Issuance=issue with {EventId=Guid.Empty}},"missing event");
        Reject(ChangeIntent(intent with {Command=C06CeilingAdminCommand.Revoke}),"revocation not issuance");
        Reject(ChangeIntent(intent with {ExpectedRevision=1}),"wrong issuance CAS");
        Reject(ChangeIntent(intent with {Recipient=owner,RecipientMembershipId=ownerMember}),"self authority");
        Reject(ChangeIntent(intent with {Binding=binding with {Tenant=foreign}}),"foreign approval binding");
        Reject(ChangeIntent(intent with {Binding=binding with {AuthorityId=Guid.Empty}}),"missing authority reference");
        Reject(ChangeIntent(intent with {Binding=binding with {AuthorityRevision=2}}),"terminal authority revision");
        Reject(ChangeIntent(intent with {Binding=binding with {ApprovalReference=Guid.NewGuid()}}),"substituted approval");
        Reject(ChangeIntent(intent with {SourceGrantId=Guid.NewGuid()}),"substituted source");
        Reject(ChangeIntent(intent with {ParentRootApprovalReference=Guid.NewGuid()}),"substituted root");
        Reject(ChangeIntent(intent with {ParentCeilingRevision=2}),"terminal parent revision");
        Reject(ChangeIntent(intent with {MayAssign=false,MayRevoke=false}),"empty flags");
        Reject(ChangeIntent(intent with {UntilUtc=null}),"missing expiry");
        Reject(e with {Issuance=issue with {Proof=null!}},"no consumed proof");
        Reject(e with {Issuance=issue with {Proof=proof with {Intent=intent with {MayRevoke=true}}}},"proof intent changed");
        Reject(e with {Issuance=issue with {Proof=proof with {Tenant=foreign}}},"proof tenant changed");
        Reject(e with {Issuance=issue with {Proof=proof with {Actor=stranger}}},"proof actor changed");
        Reject(e with {Issuance=issue with {Proof=proof with {MembershipId=Guid.NewGuid()}}},"proof membership changed");
        Reject(e with {Issuance=issue with {Proof=proof with {ConsumedAtUtc=issued.AddTicks(1)}}},"proof not same issuance instant");
        Reject(e with {Issuance=issue with {Proof=proof with {SessionId=Guid.Empty}}},"missing session provenance");
        Reject(e with {Issuance=issue with {Proof=proof with {FactorId=Guid.Empty}}},"missing factor provenance");
        Reject(e with {Issuance=issue with {Proof=proof with {SessionRevision=0}}},"invalid session revision");
        Reject(e with {Issuance=issue with {Proof=proof with {FactorRevision=0}}},"invalid factor revision");
        Reject(e with {Issuance=issue with {Proof=proof with {HostRevision=0}}},"invalid host revision");

        var memberMutations=new (Func<C06CeilingRecipient,C06CeilingRecipient> Edit,string Label)[]
        {
            (x=>x with {Tenant=foreign},"tenant"),(x=>x with {Actor=stranger},"actor"),
            (x=>x with {MembershipId=Guid.NewGuid()},"membership id"),
            (x=>x with {AccountRevision=x.AccountRevision+1},"account revision"),
            (x=>x with {MembershipRevision=x.MembershipRevision+1},"membership revision"),
            (x=>x with {RoleCode="MEMBER"},"role"),
            (x=>x with {MembershipActive=false},"inactive membership"),
            (x=>x with {AccountActive=false},"inactive account"),
            (x=>x with {MailboxVerified=false},"unverified mailbox"),
            (x=>x with {FromUtc=issued.AddTicks(1)},"membership starts after issue"),
            (x=>x with {UntilUtc=now},"expired membership"),
            (x=>x with {UntilUtc=until.AddTicks(-1)},"shorter membership"),
            (x=>x with {UntilUtc=x.UntilUtc.ToOffset(TimeSpan.FromHours(1))},"non UTC membership expiry")
        };
        foreach(var (edit,label) in memberMutations)
        {
            Reject(e with {Owner=edit(ownerRow)},"owner "+label);
            Reject(e with {Administrator=edit(adminRow)},"administrator "+label);
        }
        Reject(e with {Owner=ownerRow with {RoleCode="ADMIN"}},"administrator cannot be root owner");
        Reject(e with {Administrator=adminRow with {RoleCode="OWNER"}},"recipient cannot become owner");
        var approvalMutations=new (Func<C06OwnerAdminAuthority,C06OwnerAdminAuthority> Edit,string Label)[]
        {
            (x=>x with {Tenant=foreign},"tenant"),(x=>x with {Owner=stranger},"owner"),
            (x=>x with {OwnerMembershipId=Guid.NewGuid()},"membership"),
            (x=>x with {OwnerAccountRevision=9},"account revision"),(x=>x with {OwnerMembershipRevision=7},"membership revision"),
            (x=>x with {AuthorityId=Guid.NewGuid()},"id"),(x=>x with {ApprovalReference=Guid.NewGuid()},"reference"),
            (x=>x with {Revision=2},"revision"),(x=>x with {RevokedAtUtc=now},"withdrawal"),
            (x=>x with {Scope=null},"catalogue-only"),(x=>x with {Scope=scope with {Tenant=foreign}},"scope"),
            (x=>x with {Actions=C06OwnerAdminActions.RevokeCeiling},"revoke only"),
            (x=>x with {Actions=x.Actions|C06OwnerAdminActions.CreateRole},"mixed actions"),
            (x=>x with {MayAssign=false},"missing flag"),
            (x=>x with {FromUtc=issued.AddTicks(1)},"starts late"),
            (x=>x with {UntilUtc=until.AddTicks(-1)},"shorter window")
        };
        foreach(var (edit,label) in approvalMutations)Reject(e with {Authority=edit(authority)},"approval "+label);
        Reject(e with {Entitlement=entitlement with {Tenant=foreign}},"entitlement tenant");
        Reject(e with {Entitlement=entitlement with {Enabled=false}},"entitlement disabled");
        Reject(e with {Entitlement=entitlement with {Revision=5}},"entitlement revision");
        Reject(e with {Entitlement=entitlement with {FromUtc=issued.AddTicks(1)}},"entitlement starts late");
        Reject(e with {Entitlement=entitlement with {UntilUtc=until.AddTicks(-1)}},"entitlement shorter");

        var rootMutations=new (Func<C06OwnerRootApproval,C06OwnerRootApproval> Edit,string Label)[]
        {
            (x=>x with {Reference=Guid.NewGuid()},"reference"),(x=>x with {Revision=2},"revision"),
            (x=>x with {WithdrawnAtUtc=now},"withdrawal"),(x=>x with {OwnerAccountRevision=9},"account revision"),
            (x=>x with {OwnerMembershipRevision=7},"membership revision"),(x=>x with {EntitlementRevision=5},"entitlement revision"),
            (x=>x with {SourceGrantId=Guid.NewGuid()},"source id"),(x=>x with {SourceGrantRevision=8},"source revision"),
            (x=>x with {ResourceOwner=stranger},"resource owner"),(x=>x with {RecordedAtUtc=issued.AddTicks(1)},"recorded after issuance"),
            (x=>x with {RecordedAtUtc=approved.FromUtc.AddTicks(-1)},"recorded before validity"),
            (x=>x with {ApprovedCeiling=null!},"missing approved ceiling"),
            (x=>x with {ApprovedCeiling=approved with {Actor=admin,ActorMembershipId=adminMember}},"third administration level"),
            (x=>x with {ApprovedCeiling=approved with {MayAssign=false,MayRevoke=true}},"flag amplification"),
            (x=>x with {ApprovedCeiling=approved with {UntilUtc=until.AddTicks(-1)}},"expiry amplification"),
            (x=>x with {ApprovedCeiling=approved with {UntilUtc=parent.UntilUtc.AddTicks(1)}},"root exceeds parent")
        };
        foreach(var (edit,label) in rootMutations)Reject(e with {Root=edit(root)},"root "+label);
        var parentMutations=new (Func<C06DelegationCeiling,C06DelegationCeiling> Edit,string Label)[]
        {
            (x=>x with {Scope=scope with {Tenant=foreign}},"tenant"),(x=>x with {Actor=stranger},"actor"),
            (x=>x with {ActorMembershipId=Guid.NewGuid()},"membership"),(x=>x with {Revision=2},"revision"),
            (x=>x with {RevokedAtUtc=now},"revoked"),(x=>x with {MayAssign=false},"flag"),
            (x=>x with {FromUtc=approved.FromUtc.AddTicks(1)},"starts late"),
            (x=>x with {UntilUtc=approved.UntilUtc.AddTicks(-1)},"shorter than approved")
        };
        foreach(var (edit,label) in parentMutations)Reject(e with {RawParent=edit(parent)},"parent "+label);
        var sourceMutations=new (Func<C06OwnerReadSource,C06OwnerReadSource> Edit,string Label)[]
        {
            (x=>x with {Tenant=foreign},"tenant"),(x=>x with {Actor=stranger},"actor"),
            (x=>x with {Branch=TenantBranchId.From(Guid.NewGuid())},"branch"),(x=>x with {GrantId=Guid.NewGuid()},"id"),
            (x=>x with {Revision=8},"revision"),(x=>x with {PermissionCode="RESOURCE_WRITE"},"permission"),
            (x=>x with {MatchingGrantCount=0},"missing"),(x=>x with {MatchingGrantCount=2},"ambiguous"),
            (x=>x with {RevokedAtUtc=now},"revoked"),(x=>x with {ScopeKind=0},"unknown scope"),
            (x=>x with {Resource=scope.Resource},"branch grant not branch wide"),
            (x=>x with {ScopeKind=1,Resource=scope.Resource},"exact grant not owned"),
            (x=>x with {FromUtc=approved.FromUtc.AddTicks(1)},"starts late"),
            (x=>x with {UntilUtc=approved.UntilUtc.AddTicks(-1)},"shorter than root")
        };
        foreach(var (edit,label) in sourceMutations)Reject(e with {OwnerRead=edit(source)},"source "+label);
        var childMutations=new (Func<C06DelegationCeiling,C06DelegationCeiling> Edit,string Label)[]
        {
            (x=>x with {Scope=scope with {Tenant=foreign}},"tenant"),(x=>x with {Actor=stranger},"actor"),
            (x=>x with {ActorMembershipId=Guid.NewGuid()},"membership"),(x=>x with {Revision=2},"revision"),
            (x=>x with {RevokedAtUtc=now},"revoked"),(x=>x with {MayRevoke=true},"wider flags"),
            (x=>x with {MayAssign=false,MayRevoke=true},"substitute flags"),
            (x=>x with {FromUtc=issued.AddTicks(-1)},"start changed"),
            (x=>x with {UntilUtc=until.AddTicks(1)},"extended expiry"),
            (x=>x with {UntilUtc=until.AddTicks(-1)},"substituted expiry")
        };
        foreach(var (edit,label) in childMutations)Reject(e with {RawChild=edit(child)},"child "+label);
        check(!e.ToString().Contains(intent.SourceGrantId.ToString(),StringComparison.OrdinalIgnoreCase)&&
            !issue.ToString().Contains(issue.EventId.ToString(),StringComparison.OrdinalIgnoreCase),"subordinate evidence redacted");
    }
}
