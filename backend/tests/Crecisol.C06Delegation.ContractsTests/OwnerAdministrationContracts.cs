using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;

internal static class OwnerAdministrationContracts
{
    internal static void Run(Action<bool,string> check,C06OperationalMembershipContext identity,
        C06DelegationScope scope,C06CaseAbacEvidence own)
    {
        var now=identity.VerifiedAtUtc;var tenant=identity.TenantId;var actor=identity.ActorId;
        var otherTenant=TenantId.From(Guid.NewGuid());var admin=TenantActorId.From(Guid.NewGuid());
        var adminMembership=Guid.NewGuid();var roleId=Guid.NewGuid();var authorityId=Guid.NewGuid();
        var source=Guid.NewGuid();var session=Guid.NewGuid();var factor=Guid.NewGuid();
        var approval=Guid.NewGuid();var rootApproval=Guid.NewGuid();
        var binding=new C06OwnerAdminBinding(tenant,authorityId,2,approval,3);
        var roleAuthority=new C06OwnerAdminAuthority(tenant,actor,identity.MembershipId,identity.AccountRevision,
            identity.MembershipRevision,authorityId,2,approval,
            C06OwnerAdminActions.CreateRole|C06OwnerAdminActions.RetireRole,null,false,false,
            now.AddHours(-1),now.AddHours(2),null);
        var ceilingAuthority=roleAuthority with
        {
            Actions=C06OwnerAdminActions.IssueCeiling|C06OwnerAdminActions.RevokeCeiling,
            Scope=scope,MayAssign=true,MayRevoke=true
        };
        var entitlement=new C06OwnerAdminEntitlement(tenant,3,true,now.AddHours(-1),now.AddHours(3));
        C06OwnerAdminStepUp Proof(C06OwnerAdminIntent intent)=>new(intent,tenant,actor,identity.MembershipId,
            session,identity.SessionRevision,identity.AccountRevision,identity.MembershipRevision,
            factor,1,identity.HostRevision,identity.TenantCatalogRevision,now);
        C06OwnerAdminContext Context(C06OwnerAdminAuthority a,C06OwnerAdminIntent i)=>new(identity,"tenant-owner",
            now.AddDays(1),session,factor,1,a,entitlement,Proof(i),now);
        var create=new C06RoleAdminIntent(binding,0,C06RoleAdminCommand.Create,roleId,"tenant-staff");
        var role=new C06AdministeredRole(tenant,roleId,"tenant-staff",1,now.AddHours(-1),null);
        var retire=create with {Command=C06RoleAdminCommand.Retire,ExpectedRevision=1};
        var cr=new C06LockedRoleAdminEvidence(Context(roleAuthority,create),create,null,null);
        var rr=new C06LockedRoleAdminEvidence(Context(roleAuthority,retire),retire,role,role);
        var recipient=new C06CeilingRecipient(tenant,admin,adminMembership,4,5,"tenant-admin",true,true,true,
            now.AddDays(-1),now.AddHours(2));
        var parent=new C06DelegationCeiling(scope,actor,identity.MembershipId,1,true,true,now.AddHours(-1),now.AddHours(2),null);
        var issue=new C06CeilingAdminIntent(binding,0,C06CeilingAdminCommand.Issue,scope,admin,adminMembership,
            4,5,true,true,now.AddHours(1),1,rootApproval,source,own.GrantRevision);
        var revoke=issue with {Command=C06CeilingAdminCommand.Revoke,ExpectedRevision=1,MayAssign=false,MayRevoke=false,
            UntilUtc=null,ParentCeilingRevision=0,ParentRootApprovalReference=Guid.Empty,SourceGrantId=Guid.Empty,SourceGrantRevision=0};
        var existing=new C06DelegationCeiling(scope,admin,adminMembership,1,true,true,now.AddMinutes(-20),now.AddMinutes(40),null);
        var ic=new C06LockedCeilingAdminEvidence(Context(ceilingAuthority,issue),issue,scope,true,true,recipient,null,parent,own,rootApproval,source);
        var rc=new C06LockedCeilingAdminEvidence(Context(ceilingAuthority,revoke),revoke,scope,true,true,recipient,existing,null,null,Guid.Empty,Guid.Empty);
        C06LockedRoleAdminEvidence RoleIntent(C06LockedRoleAdminEvidence e,C06RoleAdminIntent i)=>
            e with {Intent=i,Context=e.Context with {Proof=Proof(i)}};
        C06LockedCeilingAdminEvidence CeilingIntent(C06LockedCeilingAdminEvidence e,C06CeilingAdminIntent i)=>
            e with {Intent=i,Context=e.Context with {Proof=Proof(i)}};
        void RejectRole(C06LockedRoleAdminEvidence? e,string label)=>
            check(!C06OwnerAdministrationPolicy.CanPrepareRole(e)&&C06OwnerAdministrationPolicy.DecideRole(e) is null,label);
        void RejectCeiling(C06LockedCeilingAdminEvidence? e,string label)=>
            check(!C06OwnerAdministrationPolicy.CanPrepareCeiling(e)&&C06OwnerAdministrationPolicy.DecideCeiling(e) is null,label);
        void AllowRole(C06LockedRoleAdminEvidence e,C06RoleAdminCommand command,long expected,string label)=>
            check(C06OwnerAdministrationPolicy.CanPrepareRole(e)&&C06OwnerAdministrationPolicy.DecideRole(e) is { } d&&
                d.Command==command&&d.ExpectedRevision==expected&&d.NextRevision==expected+1,label);
        void AllowCeiling(C06LockedCeilingAdminEvidence e,C06CeilingAdminCommand command,long expected,string label)=>
            check(C06OwnerAdministrationPolicy.CanPrepareCeiling(e)&&C06OwnerAdministrationPolicy.DecideCeiling(e) is { } d&&
                d.Command==command&&d.ExpectedRevision==expected&&d.NextRevision==expected+1,label);
        AllowRole(cr,C06RoleAdminCommand.Create,0,"owner admin creates only absent bounded role");
        AllowRole(rr,C06RoleAdminCommand.Retire,1,"owner admin retires exact current role");
        foreach(var code in new[]{"tenant-viewer","tenant-branch-manager","tenant-custom-operaciones","tenant-custom-ab"})
            AllowRole(RoleIntent(cr,create with {RoleCode=code}),C06RoleAdminCommand.Create,0,"allowed bounded code "+code);
        AllowCeiling(ic,C06CeilingAdminCommand.Issue,0,"owner admin issues exact subordinate ceiling");
        AllowCeiling(rc,C06CeilingAdminCommand.Revoke,1,"owner admin revokes exact current ceiling");
        AllowCeiling(rc with {Recipient=recipient with {MembershipActive=false,AccountActive=false,MailboxVerified=false,UntilUtc=now},
            BranchActive=false,ResourceActive=false,Existing=existing with {UntilUtc=now}},
            C06CeilingAdminCommand.Revoke,1,"owner admin terminal revocation needs no private read");
        AllowCeiling(CeilingIntent(ic,issue with {MayRevoke=false}),C06CeilingAdminCommand.Issue,0,"narrower assign-only ceiling");
        AllowCeiling(CeilingIntent(ic,issue with {MayAssign=false}),C06CeilingAdminCommand.Issue,0,"narrower revoke-only ceiling");
        RejectRole(null,"owner admin no role evidence");RejectCeiling(null,"owner admin no ceiling evidence");
        var common=new (Func<C06OwnerAdminContext,C06OwnerAdminContext> Edit,string Label)[]
        {
            (x=>x with {OwnerRole="tenant-admin"},"administrator cannot administer owner ceilings or catalogue"),
            (x=>x with {OwnerRole="platform-operator"},"platform cannot impersonate owner"),
            (x=>x with {OwnerRole="tenant-staff"},"employee cannot administer owner scope"),
            (x=>x with {NowUtc=now.AddSeconds(1)},"locked clock must match identity"),
            (x=>x with {OwnerMembershipUntilUtc=now},"owner membership expired"),
            (x=>x with {SessionId=Guid.Empty},"missing session identity"),
            (x=>x with {FactorId=Guid.Empty},"missing factor identity"),
            (x=>x with {FactorRevision=0},"missing factor revision"),
            (x=>x with {Authority=x.Authority with {Tenant=otherTenant}},"foreign management approval"),
            (x=>x with {Authority=x.Authority with {Owner=admin}},"borrowed owner approval"),
            (x=>x with {Authority=x.Authority with {OwnerMembershipId=adminMembership}},"foreign approval membership"),
            (x=>x with {Authority=x.Authority with {OwnerAccountRevision=identity.AccountRevision+1}},"stale approved owner account"),
            (x=>x with {Authority=x.Authority with {OwnerMembershipRevision=identity.MembershipRevision+1}},"stale approved owner membership"),
            (x=>x with {Authority=x.Authority with {AuthorityId=Guid.NewGuid()}},"wrong approval identifier"),
            (x=>x with {Authority=x.Authority with {Revision=3}},"stale management revision"),
            (x=>x with {Authority=x.Authority with {ApprovalReference=Guid.Empty}},"missing independent approval provenance"),
            (x=>x with {Authority=x.Authority with {ApprovalReference=Guid.NewGuid()}},"replaced independent approval provenance"),
            (x=>x with {Authority=x.Authority with {Actions=0}},"owner label is not authority"),
            (x=>x with {Authority=x.Authority with {Actions=x.Authority.Actions|(C06OwnerAdminActions)16}},"unknown management action"),
            (x=>x with {Authority=x.Authority with {RevokedAtUtc=now}},"withdrawn management approval"),
            (x=>x with {Authority=x.Authority with {FromUtc=now.AddSeconds(1)}},"future management approval"),
            (x=>x with {Authority=x.Authority with {UntilUtc=now}},"expired management approval"),
            (x=>x with {Entitlement=x.Entitlement with {Tenant=otherTenant}},"foreign entitlement"),
            (x=>x with {Entitlement=x.Entitlement with {Enabled=false}},"suspended entitlement"),
            (x=>x with {Entitlement=x.Entitlement with {Revision=4}},"entitlement changed"),
            (x=>x with {Entitlement=x.Entitlement with {UntilUtc=now}},"expired entitlement")
        };
        foreach(var (edit,label) in common)
        {
            RejectRole(cr with {Context=edit(cr.Context)},"role "+label);
            RejectCeiling(ic with {Context=edit(ic.Context)},"ceiling "+label);
        }
        var proofMutations=new (Func<C06OwnerAdminStepUp,C06OwnerAdminStepUp> Edit,string Label)[]
        {
            (p=>p with {Intent=retire},"intent"),
            (p=>p with {Tenant=otherTenant},"tenant"),
            (p=>p with {Actor=admin},"actor"),
            (p=>p with {MembershipId=adminMembership},"membership"),
            (p=>p with {SessionId=Guid.NewGuid()},"session identifier"),
            (p=>p with {SessionRevision=p.SessionRevision+1},"session revision"),
            (p=>p with {AccountRevision=p.AccountRevision+1},"account revision"),
            (p=>p with {MembershipRevision=p.MembershipRevision+1},"membership revision"),
            (p=>p with {FactorId=Guid.NewGuid()},"factor identifier"),
            (p=>p with {FactorRevision=p.FactorRevision+1},"factor revision"),
            (p=>p with {HostRevision=p.HostRevision+1},"host revision"),
            (p=>p with {CatalogRevision=p.CatalogRevision+1},"catalogue revision"),
            (p=>p with {ConsumedAtUtc=now.AddTicks(-10)},"consumed transaction time")
        };
        foreach(var (edit,label) in proofMutations)
        {
            var r=cr with {Context=cr.Context with {Proof=edit(cr.Context.Proof!)}};
            var c=ic with {Context=ic.Context with {Proof=edit(ic.Context.Proof!)}};
            check(C06OwnerAdministrationPolicy.CanPrepareRole(r)&&C06OwnerAdministrationPolicy.DecideRole(r) is null,
                "role proof bound to "+label);
            check(C06OwnerAdministrationPolicy.CanPrepareCeiling(c)&&C06OwnerAdministrationPolicy.DecideCeiling(c) is null,
                "ceiling proof bound to "+label);
        }
        var withoutRole=cr with {Context=cr.Context with {Proof=null}};
        var withoutCeiling=ic with {Context=ic.Context with {Proof=null}};
        check(C06OwnerAdministrationPolicy.CanPrepareRole(withoutRole)&&C06OwnerAdministrationPolicy.DecideRole(withoutRole) is null,
            "role preparation never authorizes mutation");
        check(C06OwnerAdministrationPolicy.CanPrepareCeiling(withoutCeiling)&&C06OwnerAdministrationPolicy.DecideCeiling(withoutCeiling) is null,
            "ceiling preparation never authorizes mutation");

        foreach(var code in new[]{"OWNER","tenant-owner","tenant-admin","platform-operator","tenant-custom","*","","tenant-custom-Aa","tenant-custom-1abc","tenant-custom-a","tenant-custom-a_b","tenant-custom-ab\n","tenant-custom-"+new string('a',25)})
            RejectRole(RoleIntent(cr,create with {RoleCode=code}),"role allowlist rejects "+code);
        RejectRole(RoleIntent(cr,create with {RoleId=Guid.Empty}),"missing role id");
        RejectRole(RoleIntent(cr,create with {ExpectedRevision=1}),"create requires absent revision");
        RejectRole(RoleIntent(cr,create with {Command=(C06RoleAdminCommand)99}),"unknown role command");
        RejectRole(cr with {ExistingById=role},"existing role ID cannot be reused");
        RejectRole(cr with {ExistingByCode=role},"existing code cannot be duplicated");
        RejectRole(cr with {ExistingByCode=role with {Revision=2,RetiredAtUtc=now}},"retired code never resurrects");
        RejectRole(rr with {ExistingByCode=null},"retirement requires both exact locked keys");
        var foreignRole=role with {Tenant=otherTenant};
        RejectRole(rr with {ExistingById=foreignRole,ExistingByCode=foreignRole},"role retirement is tenant-bound");
        RejectRole(rr with {ExistingByCode=role with {RoleId=Guid.NewGuid()}},"role code and id must match");
        var retired=role with {Revision=2,RetiredAtUtc=now};
        RejectRole(rr with {ExistingById=retired,ExistingByCode=retired},"role retirement cannot repeat");
        RejectRole(rr with {Context=rr.Context with {Authority=roleAuthority with {Actions=C06OwnerAdminActions.CreateRole}}},
            "create approval does not permit retirement");
        RejectRole(cr with {Context=cr.Context with {Authority=ceilingAuthority}},"scoped authority cannot administer role catalogue");
        RejectCeiling(ic with {Context=ic.Context with {Authority=roleAuthority}},"role catalogue authority cannot issue ceiling");
        RejectCeiling(ic with {Context=ic.Context with {Authority=ceilingAuthority with {Actions=C06OwnerAdminActions.RevokeCeiling}}},
            "revoke approval does not permit issuance");
        RejectCeiling(rc with {Context=rc.Context with {Authority=ceilingAuthority with {Actions=C06OwnerAdminActions.IssueCeiling}}},
            "issue approval does not permit revocation");
        RejectCeiling(ic with {VerifiedScope=scope with {Tenant=otherTenant}},"ceiling cross-tenant scope");
        RejectCeiling(ic with {VerifiedScope=scope with {Branch=TenantBranchId.From(Guid.NewGuid())}},"ceiling cross-branch scope");
        RejectCeiling(ic with {VerifiedScope=scope with {Resource=TenantResourceId.From(Guid.NewGuid())}},"ceiling foreign resource");
        RejectCeiling(ic with {VerifiedScope=scope with {Action=TenantRequiredAction.FromServerPolicy("cases.read")}},"ceiling unregistered action");
        RejectCeiling(ic with {BranchActive=false},"ceiling issue inactive branch");
        RejectCeiling(ic with {ResourceActive=false},"ceiling issue inactive resource");
        var self=issue with {Recipient=actor,RecipientMembershipId=identity.MembershipId};
        RejectCeiling(CeilingIntent(ic,self) with {Recipient=recipient with {Actor=actor,MembershipId=identity.MembershipId}},
            "owner cannot issue own ceiling");
        RejectCeiling(ic with {Recipient=recipient with {Tenant=otherTenant}},"foreign ceiling recipient");
        RejectCeiling(ic with {Recipient=recipient with {Actor=actor}},"wrong ceiling actor");
        RejectCeiling(ic with {Recipient=recipient with {MembershipId=Guid.NewGuid()}},"wrong ceiling recipient membership");
        RejectCeiling(ic with {Recipient=recipient with {MembershipRevision=5}},"stale ceiling recipient membership");
        RejectCeiling(ic with {Recipient=recipient with {AccountRevision=6}},"stale ceiling recipient account");
        foreach(var targetRole in new[]{"tenant-owner","tenant-staff","platform-operator"})
            RejectCeiling(ic with {Recipient=recipient with {RoleCode=targetRole}},"ceiling target is independent admin only "+targetRole);
        RejectCeiling(ic with {Recipient=recipient with {MembershipActive=false}},"inactive ceiling recipient membership");
        RejectCeiling(ic with {Recipient=recipient with {AccountActive=false}},"inactive ceiling recipient account");
        RejectCeiling(ic with {Recipient=recipient with {MailboxVerified=false}},"unverified ceiling recipient");
        RejectCeiling(ic with {Recipient=recipient with {UntilUtc=now}},"expired ceiling recipient");
        RejectCeiling(CeilingIntent(ic,issue with {MayAssign=false,MayRevoke=false}),"empty ceiling flags");
        RejectCeiling(ic with {Context=ic.Context with {Authority=ceilingAuthority with {MayAssign=false}}},"cannot amplify administrative assign flag");
        RejectCeiling(ic with {Context=ic.Context with {Authority=ceilingAuthority with {MayRevoke=false}}},"cannot amplify administrative revoke flag");
        RejectCeiling(ic with {ParentCeiling=null},"explicit parent ceiling required");
        RejectCeiling(ic with {ParentRootApprovalReference=Guid.Empty},"parent must have trusted root approval");
        RejectCeiling(ic with {ParentRootApprovalReference=Guid.NewGuid()},"parent approval changed after preparation");
        RejectCeiling(CeilingIntent(ic,issue with {ParentRootApprovalReference=Guid.Empty}),"intent must bind root approval");
        RejectCeiling(CeilingIntent(ic,issue with {ParentCeilingRevision=2}) with {ParentCeiling=parent with {Revision=2}},"terminal parent generation cannot issue");
        RejectCeiling(ic with {ParentCeiling=parent with {MayAssign=false}},"cannot amplify parent assign flag");
        RejectCeiling(ic with {ParentCeiling=parent with {MayRevoke=false}},"cannot amplify parent revoke flag");
        RejectCeiling(ic with {ParentCeiling=parent with {Actor=admin}},"cannot borrow parent ceiling");
        RejectCeiling(ic with {ParentCeiling=parent with {Revision=2}},"stale parent revision");
        RejectCeiling(ic with {ParentCeiling=parent with {RevokedAtUtc=now}},"parent ceiling revoked");
        RejectCeiling(ic with {ParentCeiling=parent with {Scope=scope with {Resource=TenantResourceId.From(Guid.NewGuid())}}},"parent exact resource");
        RejectCeiling(ic with {OwnerRead=null},"ceiling cannot substitute actual owner ABAC");
        RejectCeiling(ic with {OwnerRead=own with {GrantRevokedAtUtc=now}},"revoked owner source grant");
        RejectCeiling(ic with {SourceGrantId=Guid.NewGuid()},"wrong owner source grant identifier");
        RejectCeiling(ic with {OwnerRead=own with {GrantRevision=own.GrantRevision+1}},"stale owner source grant revision");
        RejectCeiling(ic with {OwnerRead=own with {SelectorResource=TenantResourceId.From(Guid.NewGuid())}},"owner source ABAC IDOR");
        var limits=new (C06LockedCeilingAdminEvidence Evidence,string Label)[]
        {
            (ic with {ParentCeiling=parent with {UntilUtc=now.AddMinutes(5)}},"parent"),
            (ic with {Recipient=recipient with {UntilUtc=now.AddMinutes(5)}},"recipient membership"),
            (ic with {OwnerRead=own with {GrantExpiresAtUtc=now.AddMinutes(5)}},"owner effective read"),
            (ic with {Context=ic.Context with {OwnerMembershipUntilUtc=now.AddMinutes(5)}},"owner membership"),
            (ic with {Context=ic.Context with {Authority=ceilingAuthority with {UntilUtc=now.AddMinutes(5)}}},"administration approval"),
            (ic with {Context=ic.Context with {Entitlement=entitlement with {UntilUtc=now.AddMinutes(5)}}},"entitlement")
        };
        foreach(var (e,label) in limits)RejectCeiling(e,"ceiling cannot outlive "+label);
        RejectCeiling(CeilingIntent(ic,issue with {UntilUtc=now}),"ceiling cannot issue expired");
        RejectCeiling(CeilingIntent(ic,issue with {UntilUtc=now.AddHours(1).ToOffset(TimeSpan.FromHours(1))}),"ceiling must use UTC");
        RejectCeiling(ic with {Existing=existing},"cannot overwrite current ceiling");
        RejectCeiling(ic with {Existing=existing with {Revision=2,RevokedAtUtc=now}},"cannot reactivate revoked ceiling");
        RejectCeiling(rc with {Existing=null},"cannot revoke absent ceiling");
        RejectCeiling(rc with {Existing=existing with {RevokedAtUtc=now,Revision=2}},"cannot repeat ceiling revocation");
        RejectCeiling(rc with {Existing=existing with {Actor=actor}},"cannot revoke borrowed ceiling");
        RejectCeiling(CeilingIntent(rc,revoke with {ExpectedRevision=0}),"ceiling revocation CAS required");
        RejectCeiling(CeilingIntent(rc,revoke with {MayAssign=true}),"revocation cannot alter flags");
        RejectCeiling(CeilingIntent(rc,revoke with {UntilUtc=now.AddHours(1)}),"revocation cannot extend expiry");
        RejectCeiling(CeilingIntent(rc,revoke with {SourceGrantId=source}),"revocation cannot mint source authority");
        RejectCeiling(CeilingIntent(rc,revoke with {ParentRootApprovalReference=rootApproval}),"revocation cannot mint root authority");
        check(!ic.ToString().Contains(adminMembership.ToString(),StringComparison.OrdinalIgnoreCase)&&
            !ceilingAuthority.ToString().Contains(authorityId.ToString(),StringComparison.OrdinalIgnoreCase)&&
            !issue.ToString().Contains(source.ToString(),StringComparison.OrdinalIgnoreCase),"owner administration evidence redacted");
    }
}
