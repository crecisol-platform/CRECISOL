using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;

int count=0;
var now=new DateTimeOffset(2026,11,25,22,0,0,TimeSpan.Zero);
var tenant=TenantId.From(Guid.NewGuid());
var otherTenant=TenantId.From(Guid.NewGuid());
var actor=TenantActorId.From(Guid.NewGuid());
var subject=TenantActorId.From(Guid.NewGuid());
var otherSubject=TenantActorId.From(Guid.NewGuid());
var branch=TenantBranchId.From(Guid.NewGuid());
var otherBranch=TenantBranchId.From(Guid.NewGuid());
var resource=TenantResourceId.From(Guid.NewGuid());
var otherResource=TenantResourceId.From(Guid.NewGuid());
var actorMembership=Guid.NewGuid();
var subjectMembership=Guid.NewGuid();
var role=Guid.NewGuid();
var factor=Guid.NewGuid();

var identity=C06OperationalMembershipContext.VerifyLockedServerEvidence(new C06LockedIdentityEvidence
{
    VerifiedHostTenant=tenant,SessionTenant=tenant,MembershipTenant=tenant,
    SessionActor=actor,AccountActor=actor,MembershipActor=actor,FactorActor=actor,
    SessionMembershipId=actorMembership,MembershipId=actorMembership,
    SessionFactorId=factor,FactorId=factor,SessionRevision=2,
    AccountRevisionInSession=5,CurrentAccountRevision=5,MembershipRevisionInSession=8,
    CurrentMembershipRevision=8,FactorRevision=1,VerifiedHostRevision=3,TenantCatalogRevision=4,
    VerifiedHostAddressMode=TenantAddressMode.Subdomain,TenantCatalogAddressMode=TenantAddressMode.Subdomain,
    SessionNotRevoked=true,AccountActive=true,AccountMailboxVerified=true,MembershipActive=true,FactorActive=true,
    SessionIssuedAtUtc=now.AddMinutes(-12),SessionLastSeenAtUtc=now.AddMinutes(-2),
    SessionExpiresAtUtc=now.AddMinutes(28),MfaVerifiedAtUtc=now.AddMinutes(-12),
    MembershipGrantedAtUtc=now.AddDays(-1),MembershipExpiresAtUtc=now.AddDays(5),
    ServerNowUtc=now,ServerIdleMinutes=30
});
var scope=new C06DelegationScope(tenant,branch,resource,TenantRequiredAction.FromServerPolicy("identity.private.read"));
var assign=new C06DelegationIntent(C06DelegationCommand.Assign,scope,subject,subjectMembership,role,3,4,2,0,now.AddHours(1));
var ceiling=new C06DelegationCeiling(scope,actor,actorMembership,2,true,true,now.AddHours(-1),now.AddHours(2),null);
C06DelegationStepUp Proof(C06DelegationIntent i) => new(i,tenant,actor,actorMembership,
    identity.SessionRevision,identity.AccountRevision,identity.MembershipRevision,now);
C06CaseAbacEvidence OwnRead(string roleCode="tenant-owner") => new()
{
    Identity=identity,ResourceTenant=tenant,ResourceBranch=branch,ResourceId=resource,
    ResourceOwner=subject,SelectorBranch=branch,SelectorResource=resource,
    BranchActive=true,ResourceActive=true,RoleCode=roleCode,RequiredAction=scope.Action,
    GrantTenant=tenant,GrantActor=actor,GrantBranch=branch,GrantResource=null,
    GrantPermissionCode="RESOURCE_READ",GrantScope=2,GrantRevision=5,
    GrantIssuedAtUtc=now.AddHours(-1),GrantExpiresAtUtc=now.AddHours(2),
    GrantRevokedAtUtc=null,Assignment=null,CheckedAtUtc=now
};
C06LockedDelegationEvidence Valid(C06DelegationIntent i) => new()
{
    Identity=identity,Intent=i,VerifiedResourceScope=scope,BranchActive=true,ResourceActive=true,
    CommercialAccessVerified=true,ActorRoleCode="tenant-owner",SubjectTenant=tenant,
    SubjectActor=subject,SubjectMembershipId=subjectMembership,SubjectMembershipRevision=4,
    SubjectMembershipActive=true,SubjectMembershipUntilUtc=now.AddDays(1),
    VerifiedRoleId=role,RoleTenant=tenant,RoleRevision=3,TargetRoleCode="tenant-staff",
    RoleActive=true,Ceiling=ceiling,ActorEffectiveRead=OwnRead(),StepUp=Proof(i),Existing=null,NowUtc=now
};
var grant=new C06DelegationGrant(scope,subject,subjectMembership,role,1,now.AddMinutes(-1),now.AddHours(1),null);
var revoke=assign with { Command=C06DelegationCommand.Revoke,ExpectedGrantRevision=1,UntilUtc=null };
var a=Valid(assign);
var r=Valid(revoke) with { Existing=grant };
void Check(bool ok,string name)
{
    if(!ok) throw new Exception("C06-11 DELEGATION FAIL "+name);
    count++; Console.WriteLine("PASS C06-11 DELEGATION "+name);
}
void Deny(C06LockedDelegationEvidence? e,string name) => Check(C06ScopedRoleDelegationPolicy.Decide(e) is null,name);
void Allow(C06LockedDelegationEvidence e,C06DelegationCommand command,long expected,long next,string name) =>
    Check(C06ScopedRoleDelegationPolicy.Decide(e) is { } d && d.Command==command &&
        d.ExpectedRevision==expected && d.NextRevision==next,name);
Allow(a,C06DelegationCommand.Assign,0,1,"owner with explicit exact ceiling and bound proof");
Allow(a with { ActorRoleCode="tenant-admin",ActorEffectiveRead=OwnRead("tenant-admin") },C06DelegationCommand.Assign,0,1,"admin requires same explicit ceiling");
Allow(r,C06DelegationCommand.Revoke,1,2,"owner revokes exact current grant");
Allow(a with {TargetRoleCode="tenant-custom-operaciones"},C06DelegationCommand.Assign,0,1,"registered custom role receives exact bounded assignment");
Allow(r with {TargetRoleCode="tenant-custom-operaciones"},C06DelegationCommand.Revoke,1,2,"registered custom role receives exact bounded revocation");
Deny(a with {TargetRoleCode="tenant-custom-operaciones",RoleActive=false},"retired custom role cannot receive access");
Deny(a with {TargetRoleCode="tenant-custom-operaciones",CommercialAccessVerified=false},"custom role cannot bypass independent entitlement");
foreach(var invalidRole in new[]{"tenant-custom-","tenant-custom-a","tenant-custom-9abc","tenant-custom-Admin","tenant-custom-a_b","tenant-custom-ab\n","tenant-custom-"+new string('a',25),"tenant-custom-área"})
    Deny(a with {TargetRoleCode=invalidRole},"invalid custom registry code denied");
Allow(r with { SubjectMembershipActive=false },C06DelegationCommand.Revoke,1,2,"revocation can close inactive subject");
Allow(r with { Existing=grant with { UntilUtc=now } },C06DelegationCommand.Revoke,1,2,"revocation can close expired grant");
Deny(null,"missing evidence");
Deny(a with { ActorRoleCode="platform-operator" },"platform operator not tenant delegator");
Deny(a with { ActorRoleCode="superadmin" },"no superadmin bypass");
Deny(a with { ActorRoleCode="tenant-staff" },"staff cannot delegate");
Deny(a with { ActorRoleCode="tenant-branch-manager" },"branch manager cannot delegate");
Deny(a with { TargetRoleCode="tenant-owner" },"no owner promotion");
Deny(a with { TargetRoleCode="tenant-admin" },"no admin promotion");
Deny(a with { TargetRoleCode="platform-operator" },"no platform target");
Deny(a with { TargetRoleCode="tenant-custom" },"unreviewed role not enabled");
foreach(var membershipLabel in new[]{"MEMBER","STAFF","VIEWER","MANAGER"})
    Deny(a with { TargetRoleCode=membershipLabel },"raw membership label is not a registered delegated role: "+membershipLabel);
Deny(a with { CommercialAccessVerified=false },"unknown or suspended contract fails closed");
Deny(a with { BranchActive=false },"inactive branch");
Deny(a with { ResourceActive=false },"inactive resource");
Deny(a with { SubjectTenant=otherTenant },"foreign subject tenant");
Deny(a with { RoleTenant=otherTenant },"foreign role tenant");
Deny(a with { SubjectActor=otherSubject },"wrong actor selector");
Deny(a with { SubjectMembershipId=Guid.NewGuid() },"wrong subject membership");
Deny(a with { SubjectMembershipRevision=0 },"unversioned membership");
Deny(a with { SubjectMembershipRevision=5 },"changed subject membership revision");
Deny(a with { SubjectMembershipActive=false },"inactive member cannot receive grant");
Deny(a with { SubjectMembershipUntilUtc=now },"expired membership");
Deny(a with { SubjectMembershipUntilUtc=now.AddMinutes(1) },"grant cannot outlive membership");
Deny(a with { VerifiedRoleId=Guid.NewGuid() },"foreign role selector");
Deny(a with { RoleRevision=4 },"stale role revision");
Deny(a with { RoleActive=false },"inactive role");
Deny(a with { VerifiedResourceScope=scope with { Tenant=otherTenant } },"cross tenant resource");
Deny(a with { VerifiedResourceScope=scope with { Branch=otherBranch } },"cross branch resource");
Deny(a with { VerifiedResourceScope=scope with { Resource=otherResource } },"IDOR resource");
Deny(a with { NowUtc=now.AddSeconds(1) },"identity not from same locked clock");
Deny(a with { Ceiling=ceiling with { Actor=otherSubject } },"borrowed ceiling");
Deny(a with { Ceiling=ceiling with { ActorMembershipId=subjectMembership } },"foreign ceiling membership");
Deny(a with { Ceiling=ceiling with { Scope=scope with { Tenant=otherTenant } } },"foreign ceiling tenant");
Deny(a with { Ceiling=ceiling with { Scope=scope with { Branch=otherBranch } } },"foreign ceiling branch");
Deny(a with { Ceiling=ceiling with { Scope=scope with { Resource=otherResource } } },"foreign ceiling resource");
Deny(a with { Ceiling=ceiling with { MayAssign=false } },"role label alone cannot grant");
Deny(r with { Ceiling=ceiling with { MayRevoke=false } },"revoke outside ceiling");
Deny(a with { Ceiling=ceiling with { Revision=0 } },"unversioned ceiling");
Deny(a with { Ceiling=ceiling with { Revision=3 } },"changed ceiling revision");
Deny(a with { ActorEffectiveRead=null },"ceiling does not substitute own read");
Deny(a with { ActorEffectiveRead=OwnRead() with { GrantRevokedAtUtc=now } },"revoked own permission");
Deny(a with { ActorEffectiveRead=OwnRead() with { GrantExpiresAtUtc=now.AddMinutes(1) } },"cannot grant longer than own authority");
Deny(a with { ActorEffectiveRead=OwnRead() with { GrantActor=otherSubject } },"cannot borrow effective permission");
Deny(a with { ActorEffectiveRead=OwnRead() with { SelectorResource=otherResource } },"own ABAC selector mismatch");
Deny(a with { ActorEffectiveRead=OwnRead() with { RoleCode="tenant-admin" } },"inconsistent actor role evidence");
Deny(a with { Ceiling=ceiling with { FromUtc=now.AddMinutes(1) } },"future ceiling");
Deny(a with { Ceiling=ceiling with { UntilUtc=now } },"expired ceiling");
Deny(a with { Ceiling=ceiling with { RevokedAtUtc=now } },"revoked ceiling");
Deny(a with { Ceiling=ceiling with { UntilUtc=now.AddMinutes(1) } },"grant outlives ceiling");
Deny(a with { StepUp=null! },"missing consumed step-up");
Deny(a with { StepUp=Proof(revoke) },"proof for other operation");
Deny(a with { StepUp=Proof(assign with { Subject=otherSubject }) },"proof for other subject");
Deny(a with { StepUp=Proof(assign with { RoleId=Guid.NewGuid() }) },"proof for other role");
Deny(a with { StepUp=Proof(assign with { ExpectedRoleRevision=4 }) },"proof for other role revision");
Deny(a with { StepUp=Proof(assign with { ExpectedSubjectMembershipRevision=5 }) },"proof for other membership revision");
Deny(a with { StepUp=Proof(assign with { ExpectedCeilingRevision=3 }) },"proof for other ceiling revision");
Deny(a with { StepUp=Proof(assign with { UntilUtc=now.AddMinutes(30) }) },"proof for other expiry");
Deny(a with { StepUp=a.StepUp with { Actor=otherSubject } },"proof actor mismatch");
Deny(a with { StepUp=a.StepUp with { Tenant=otherTenant } },"proof tenant mismatch");
Deny(a with { StepUp=a.StepUp with { SessionRevision=3 } },"proof from rotated session");
Deny(a with { StepUp=a.StepUp with { AccountRevision=6 } },"proof from stale account");
Deny(a with { StepUp=a.StepUp with { MembershipRevision=7 } },"proof from stale membership");
Deny(a with { StepUp=a.StepUp with { ConsumedAtUtc=now.AddSeconds(-1) } },"proof not from same transaction clock");
var self=assign with { Subject=actor,SubjectMembershipId=actorMembership };
Deny(Valid(self) with { SubjectActor=actor,SubjectMembershipId=actorMembership },"self-grant with otherwise matching evidence");
foreach(var code in new[]{"cases.read","authorization.role.assign","authorization.role.delegate","finance.report.export","platform.breakglass.read"})
{
    var s=scope with { Action=TenantRequiredAction.FromServerPolicy(code) };
    var i=assign with { Scope=s };
    Deny(Valid(i) with { VerifiedResourceScope=s,Ceiling=ceiling with { Scope=s } },"no activation "+code);
}
Deny(Valid(assign with { UntilUtc=null }),"assignment requires expiry");
Deny(Valid(assign with { UntilUtc=now }),"expiry must be future");
Deny(Valid(assign with { UntilUtc=now.AddHours(1).ToOffset(TimeSpan.FromHours(1)) }),"expiry UTC required");
Deny(Valid(assign with { ExpectedGrantRevision=1 }),"missing expected existing grant");
Deny(Valid(assign with { ExpectedGrantRevision=1 }) with { Existing=grant },"no implicit overwrite");
Deny(Valid(assign with { ExpectedGrantRevision=1 }) with { Existing=grant with { RevokedAtUtc=now } },"no reactivation");
Deny(r with { Existing=null },"revoke cannot create");
Deny(r with { Existing=grant with { Revision=2 } },"stale concurrent revision");
Deny(r with { Existing=grant with { RevokedAtUtc=now } },"already revoked");
Deny(r with { Existing=grant with { Scope=scope with { Resource=otherResource } } },"cross resource grant");
Deny(r with { Existing=grant with { Subject=otherSubject } },"cross actor grant");
Deny(r with { Existing=grant with { RoleId=Guid.NewGuid() } },"cross role grant");
Deny(Valid(revoke with { ExpectedGrantRevision=long.MaxValue }) with { Existing=grant with { Revision=long.MaxValue } },"version overflow");
Deny(Valid(revoke with { UntilUtc=now.AddHours(1) }) with { Existing=grant },"revoke cannot extend expiry");
Check(!a.ToString().Contains(actor.Value.ToString(),StringComparison.OrdinalIgnoreCase) &&
      !assign.ToString().Contains(subject.Value.ToString(),StringComparison.OrdinalIgnoreCase),"redacted evidence representations");

// Future cycle-aware contract: independent locked head + immutable terminal
// row. This suite exercises domain decisions, not storage, MFA or SQL CAS.
var previousId=Guid.NewGuid();
var nextId=Guid.NewGuid();
var terminal=grant with { GrantId=previousId, Revision=2, RevokedAtUtc=now };
var head=new C06DelegationCycleHead(scope,subject,subjectMembership,previousId,2);
var reissue=assign with { ExpectedGrantRevision=2 };
var candidate=Valid(reissue) with { Existing=terminal };
void DenyReissue(C06LockedDelegationEvidence? evidence,C06DelegationCycleHead? current,Guid id,string name) =>
    Check(C06ScopedRoleDelegationPolicy.DecideReissue(evidence,current,id) is null,name);
Check(C06ScopedRoleDelegationPolicy.CanPrepareReissue(candidate with { StepUp=null! },head),
      "terminal generation eligible for preparation without consumed proof");
Check(C06ScopedRoleDelegationPolicy.DecideReissue(candidate,head,nextId) is { } next &&
      next.PreviousGrantId==previousId && next.NewGrantId==nextId &&
      next.ExpectedRevision==2 && next.NextRevision==3,
      "new grant ID and monotonic issuance after revocation");
Check(!C06ScopedRoleDelegationPolicy.CanPrepare(candidate) &&
      C06ScopedRoleDelegationPolicy.Decide(candidate) is null,
      "legacy entry points remain closed to terminal grants");
DenyReissue(null,head,nextId,"missing reissue evidence");
DenyReissue(candidate,null,nextId,"missing independently loaded cycle head");
DenyReissue(candidate with { Existing=null },head,nextId,"no terminal grant row");
DenyReissue(candidate with { Existing=terminal with { GrantId=Guid.Empty } },head,nextId,"legacy grant lacks immutable row identity");
DenyReissue(candidate with { Existing=terminal with { RevokedAtUtc=null } },head,nextId,"active predecessor cannot be overwritten");
DenyReissue(candidate with { Existing=terminal with { RevokedAtUtc=null,UntilUtc=now } },head,nextId,"expiry alone does not establish immutable revocation");
DenyReissue(candidate,head,previousId,"cannot reuse revoked grant identity");
DenyReissue(candidate,head,Guid.Empty,"new grant identity mandatory");
DenyReissue(candidate,head with { GrantId=Guid.NewGuid() },nextId,"head points to another grant");
DenyReissue(candidate,head with { Revision=4 },nextId,"stale independently locked head");
DenyReissue(candidate,head with { Scope=scope with { Tenant=otherTenant } },nextId,"foreign tenant cycle head");
DenyReissue(candidate,head with { Scope=scope with { Branch=otherBranch } },nextId,"foreign branch cycle head");
DenyReissue(candidate,head with { Scope=scope with { Resource=otherResource } },nextId,"foreign resource cycle head");
DenyReissue(candidate,head with { Subject=otherSubject },nextId,"foreign cycle subject");
DenyReissue(candidate,head with { SubjectMembershipId=Guid.NewGuid() },nextId,"foreign cycle membership");
DenyReissue(candidate with { StepUp=Proof(assign) },head,nextId,"old generation MFA intent cannot reissue");
DenyReissue(candidate with { StepUp=null! },head,nextId,"reissue requires consumed step-up");
DenyReissue(candidate with { StepUp=candidate.StepUp with { ConsumedAtUtc=now.AddSeconds(-1) } },head,nextId,"reissue requires same transaction clock");
DenyReissue(candidate with { CommercialAccessVerified=false },head,nextId,"commercial suspension blocks reissue");
DenyReissue(candidate with { ActorEffectiveRead=null },head,nextId,"old grant cannot substitute current issuer ABAC");
DenyReissue(candidate with { Ceiling=ceiling with { RevokedAtUtc=now } },head,nextId,"retired ceiling blocks reissue");
DenyReissue(candidate with { SubjectMembershipActive=false },head,nextId,"inactive target cannot receive new grant");
DenyReissue(candidate with { RoleActive=false },head,nextId,"retired role cannot be reissued");
DenyReissue(candidate with { Existing=terminal with { RoleId=Guid.NewGuid() } },head,nextId,"initial reissue supports same exact role only");
DenyReissue(candidate with { Existing=terminal with { RevokedAtUtc=now.AddSeconds(1) } },head,nextId,"future revocation rejected");
var oddIntent=reissue with { ExpectedGrantRevision=3 };
DenyReissue(Valid(oddIntent) with { Existing=terminal with { Revision=3 } },
    head with { Revision=3 },nextId,"odd revision is not terminal");
var exhausted=reissue with { ExpectedGrantRevision=long.MaxValue-1 };
DenyReissue(Valid(exhausted) with { Existing=terminal with { Revision=long.MaxValue-1 } },
    head with { Revision=long.MaxValue-1 },nextId,"reserve revision for eventual revocation");
var revokeNext=revoke with { ExpectedGrantRevision=3 };
var issuedNext=grant with { GrantId=nextId, Revision=3 };
Allow(Valid(revokeNext) with { Existing=issuedNext },C06DelegationCommand.Revoke,3,4,
      "later generation revocable without revision reset");
Deny(Valid(revoke) with { Existing=issuedNext },"old revoke revision cannot close later generation");
var thirdId=Guid.NewGuid();
var terminalNext=issuedNext with { Revision=4,RevokedAtUtc=now };
var reissueAgain=reissue with { ExpectedGrantRevision=4 };
Check(C06ScopedRoleDelegationPolicy.DecideReissue(Valid(reissueAgain) with { Existing=terminalNext },
    head with { GrantId=nextId,Revision=4 },thirdId) is { ExpectedRevision:4,NextRevision:5 },
    "second reissue continues monotonic revisions");
Check(!head.ToString().Contains(previousId.ToString(),StringComparison.OrdinalIgnoreCase),
      "cycle head representation redacted");

Console.WriteLine($"PASS C06-11 DELEGATION DOMAIN contracts={count}; no HTTP, DB or replay runtime claim");

// Separate privacy assessment decisions. Evidence and authority here are
// synthetic; no legal policy, storage, MFA verification or fulfilment claim.
var privacyStart=count;
var reviewScope=new C06PrivacyReviewScope(tenant,subject,Guid.NewGuid(),"erase","profile");
var intake=new C06PrivacyReviewRequest(reviewScope,true,now.AddDays(-1));
var approvedPolicy=new C06PrivacyPolicyVersion(tenant,"erase","profile",Guid.NewGuid(),3,
    Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),now.AddDays(-2),now.AddDays(7),true);
var basis=new C06PrivacyAssessmentBasis(reviewScope,Guid.NewGuid(),1,approvedPolicy.PolicyId,approvedPolicy.Revision,
    Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),C06PrivacyApplicability.Applicable,
    C06PrivacyRetention.NoMandatoryRetention,null,C06PrivacyHold.Clear,now.AddMinutes(-1),true);
var reviewerAuthority=new C06PrivacyReviewerAuthority(reviewScope,actor,actorMembership,Guid.NewGuid(),5,
    identity.AccountRevision,identity.MembershipRevision,Guid.NewGuid(),true,true,true,now.AddHours(-1),now.AddHours(1),null);
var reviewSession=Guid.NewGuid();
var assessIntent=new C06PrivacyReviewIntent(reviewScope,C06PrivacyReviewCommand.Assess,approvedPolicy.PolicyId,
    approvedPolicy.Revision,basis.BasisId,basis.Revision,reviewerAuthority.AuthorityId,reviewerAuthority.Revision,
    Guid.Empty,0,C06PrivacyReviewOutcome.FurtherReview);
C06PrivacyReviewProof ReviewProof(C06PrivacyReviewIntent i,C06OperationalMembershipContext ctx,Guid sid)=>
    new(i,ctx.TenantId,ctx.ActorId,ctx.MembershipId,sid,ctx.SessionRevision,ctx.AccountRevision,ctx.MembershipRevision,now);
var review=new C06LockedPrivacyReviewEvidence
{
    Identity=identity,SessionId=reviewSession,Intent=assessIntent,Request=intake,Policy=approvedPolicy,
    Basis=basis,Authority=reviewerAuthority,Previous=null,PreviousReviewerAuthority=null,
    Proof=ReviewProof(assessIntent,identity,reviewSession),NowUtc=now
};
var assessmentId=Guid.NewGuid();
void RejectReview(C06LockedPrivacyReviewEvidence? e,string label)=>
    Check(C06PrivacyAssessmentPolicy.Decide(e,Guid.NewGuid()) is null,"privacy "+label);
Check(C06PrivacyAssessmentPolicy.CanPrepare(review with {Proof=null}),"privacy preparation has no consumed proof");
Check(!C06PrivacyAssessmentPolicy.CanPrepare(review with {Authority=reviewerAuthority with {Active=false}}),
    "privacy preparation requires live explicit authority");
var proposed=C06PrivacyAssessmentPolicy.Decide(review,assessmentId);
Check(proposed is {Revision:1,Command:C06PrivacyReviewCommand.Assess,Outcome:C06PrivacyReviewOutcome.FurtherReview} &&
    proposed.EventId==assessmentId&&proposed.PreviousEventId==Guid.Empty,"privacy valid assessment records only review eligibility");
var priorReview=proposed!;
RejectReview(null,"missing trusted evidence");
RejectReview(review with {Proof=null},"missing consumed MFA");
RejectReview(review with {SessionId=Guid.Empty},"missing session");
RejectReview(review with {SessionId=Guid.NewGuid()},"session substitution");
RejectReview(review with {NowUtc=now.AddSeconds(1)},"identity not verified in current transaction");
RejectReview(review with {Request=intake with {IntakeIdentityVerified=false}},"unverified intake");
RejectReview(review with {Request=intake with {SubmittedAtUtc=now.AddSeconds(1)}},"future request");
RejectReview(review with {Request=intake with {Scope=reviewScope with {RequestId=Guid.NewGuid()}}},"other request");
RejectReview(review with {Authority=reviewerAuthority with {Scope=reviewScope with {Tenant=otherTenant}}},"foreign tenant reviewer");
RejectReview(review with {Authority=reviewerAuthority with {Reviewer=subject}},"reviewer cannot be subject");
RejectReview(review with {Authority=reviewerAuthority with {Active=false}},"inactive authority");
RejectReview(review with {Authority=reviewerAuthority with {AuthorityEvidenceId=Guid.Empty}},"missing explicit authority evidence");
RejectReview(review with {Authority=reviewerAuthority with {MayAssess=false}},"no review authority");
RejectReview(review with {Authority=reviewerAuthority with {RevokedAtUtc=now}},"revoked authority");
RejectReview(review with {Authority=reviewerAuthority with {UntilUtc=now}},"expired authority");
RejectReview(review with {Authority=reviewerAuthority with {Revision=6}},"stale reviewer authority");
RejectReview(review with {Authority=reviewerAuthority with {AccountRevision=1}},"stale reviewer account");
RejectReview(review with {Policy=approvedPolicy with {Tenant=otherTenant}},"foreign policy");
RejectReview(review with {Policy=approvedPolicy with {Category="security"}},"wrong category policy");
RejectReview(review with {Policy=approvedPolicy with {Right="access"}},"wrong right policy");
RejectReview(review with {Policy=approvedPolicy with {CurrentApproved=false}},"unapproved policy");
RejectReview(review with {Policy=approvedPolicy with {ApprovalEvidenceId=Guid.Empty}},"missing policy approval reference");
RejectReview(review with {Policy=approvedPolicy with {LegalBasisRuleId=Guid.Empty}},"missing legal basis rule");
RejectReview(review with {Policy=approvedPolicy with {RetentionRuleId=Guid.Empty}},"missing retention rule");
RejectReview(review with {Policy=approvedPolicy with {Revision=4}},"stale policy revision");
RejectReview(review with {Policy=approvedPolicy with {UntilUtc=now}},"expired policy");
RejectReview(review with {Basis=basis with {Scope=reviewScope with {Subject=otherSubject}}},"cross subject evidence");
RejectReview(review with {Basis=basis with {CurrentVerified=false}},"unverified assessment evidence");
RejectReview(review with {Basis=basis with {VerificationEvidenceId=Guid.Empty}},"missing verification reference");
RejectReview(review with {Basis=basis with {Revision=2}},"stale evidence revision");
RejectReview(review with {Basis=basis with {PolicyRevision=2}},"basis from prior policy");
RejectReview(review with {Basis=basis with {EvaluatedAtUtc=now.AddSeconds(1)}},"future assessment evidence");
RejectReview(review with {Basis=basis with {EvaluatedAtUtc=intake.SubmittedAtUtc.AddSeconds(-1)}},"evidence predates request");
RejectReview(review with {Basis=basis with {Hold=C06PrivacyHold.Unknown}},"unknown hold never permits positive finding");
RejectReview(review with {Basis=basis with {Hold=C06PrivacyHold.Active}},"active hold defers erase");
RejectReview(review with {Basis=basis with {Retention=C06PrivacyRetention.Indefinite}},"indefinite retention defers erase");
RejectReview(review with {Basis=basis with {Retention=C06PrivacyRetention.RetainUntil,RetainUntilUtc=now.AddDays(1)}},"unelapsed retention defers erase");
RejectReview(review with {Basis=basis with {Retention=C06PrivacyRetention.RetainUntil}},"missing retention date");
RejectReview(review with {Basis=basis with {RetainUntilUtc=now.AddDays(1)}},"unexpected retention date");
RejectReview(review with {Basis=basis with {Hold=(C06PrivacyHold)99}},"unknown enum");
RejectReview(review with {Basis=basis with {LegalEvidenceId=Guid.Empty}},"missing legal evidence cannot imply eligibility");
RejectReview(review with {Proof=review.Proof! with {ConsumedAtUtc=now.AddSeconds(-1)}},"proof not consumed in same transaction");
RejectReview(review with {Proof=review.Proof! with {SessionRevision=1}},"stale session proof");
RejectReview(review with {Proof=review.Proof! with {Actor=otherSubject}},"foreign reviewer proof");
RejectReview(review with {Proof=review.Proof! with {Intent=assessIntent with {Outcome=C06PrivacyReviewOutcome.NotApplicable}}},"proof for another outcome");
Check(C06PrivacyAssessmentPolicy.Decide(review,Guid.Empty) is null,"privacy event identity required");
void OutcomeReview(C06PrivacyAssessmentBasis b,C06PrivacyReviewOutcome outcome,string label)
{
    var i=assessIntent with {Outcome=outcome};
    Check(C06PrivacyAssessmentPolicy.Decide(review with {Basis=b,Intent=i,Proof=ReviewProof(i,identity,reviewSession)},Guid.NewGuid())
        is { } d&&d.Outcome==outcome,"privacy "+label);
}
OutcomeReview(basis with {LegalEvidenceId=Guid.Empty},C06PrivacyReviewOutcome.NeedsEvidence,"incomplete evidence remains pending");
OutcomeReview(basis with {Hold=C06PrivacyHold.Unknown},C06PrivacyReviewOutcome.NeedsEvidence,"unknown hold remains pending");
OutcomeReview(basis with {Hold=C06PrivacyHold.Active},C06PrivacyReviewOutcome.Deferred,"active hold records deferral");
OutcomeReview(basis with {Retention=C06PrivacyRetention.Indefinite},C06PrivacyReviewOutcome.Deferred,"mandatory indefinite retention records deferral");
OutcomeReview(basis with {Retention=C06PrivacyRetention.RetainUntil,RetainUntilUtc=now.AddDays(2)},C06PrivacyReviewOutcome.Deferred,"unelapsed documented retention records deferral");
OutcomeReview(basis with {Retention=C06PrivacyRetention.RetainUntil,RetainUntilUtc=now.AddDays(-2)},C06PrivacyReviewOutcome.FurtherReview,"elapsed documented retention allows further review only");
OutcomeReview(basis with {Applicability=C06PrivacyApplicability.NotApplicable},C06PrivacyReviewOutcome.NotApplicable,"documented non-applicability is review outcome only");
foreach(var right in new[]{"access","rectify","object"})
{
    var rightScope=reviewScope with {Right=right};
    var rightIntent=assessIntent with {Scope=rightScope};
    var rightBasis=basis with {Scope=rightScope,Hold=C06PrivacyHold.Active,Retention=C06PrivacyRetention.Indefinite};
    Check(C06PrivacyAssessmentPolicy.Decide(review with {Intent=rightIntent,Request=intake with {Scope=rightScope},
        Policy=approvedPolicy with {Right=right},Basis=rightBasis,Authority=reviewerAuthority with {Scope=rightScope},
        Proof=ReviewProof(rightIntent,identity,reviewSession)},Guid.NewGuid()) is {Outcome:C06PrivacyReviewOutcome.FurtherReview},
        "privacy hold does not automatically refuse non-erasure right "+right);
}
var secondMembership=Guid.NewGuid();var secondFactor=Guid.NewGuid();
var secondIdentity=C06OperationalMembershipContext.VerifyLockedServerEvidence(new C06LockedIdentityEvidence
{
    VerifiedHostTenant=tenant,SessionTenant=tenant,MembershipTenant=tenant,
    SessionActor=otherSubject,AccountActor=otherSubject,MembershipActor=otherSubject,FactorActor=otherSubject,
    SessionMembershipId=secondMembership,MembershipId=secondMembership,
    SessionFactorId=secondFactor,FactorId=secondFactor,SessionRevision=2,
    AccountRevisionInSession=5,CurrentAccountRevision=5,MembershipRevisionInSession=8,
    CurrentMembershipRevision=8,FactorRevision=1,VerifiedHostRevision=3,TenantCatalogRevision=4,
    VerifiedHostAddressMode=TenantAddressMode.Subdomain,TenantCatalogAddressMode=TenantAddressMode.Subdomain,
    SessionNotRevoked=true,AccountActive=true,AccountMailboxVerified=true,MembershipActive=true,FactorActive=true,
    SessionIssuedAtUtc=now.AddMinutes(-12),SessionLastSeenAtUtc=now.AddMinutes(-2),
    SessionExpiresAtUtc=now.AddMinutes(28),MfaVerifiedAtUtc=now.AddMinutes(-12),
    MembershipGrantedAtUtc=now.AddDays(-1),MembershipExpiresAtUtc=now.AddDays(5),
    ServerNowUtc=now,ServerIdleMinutes=30
});
var secondAuthority=reviewerAuthority with {Reviewer=otherSubject,MembershipId=secondMembership,AuthorityId=Guid.NewGuid()};
var secondSession=Guid.NewGuid();
var attestIntent=assessIntent with {Command=C06PrivacyReviewCommand.Attest,PreviousEventId=assessmentId,ExpectedRevision=1,
    AuthorityId=secondAuthority.AuthorityId};
var attesting=review with {Identity=secondIdentity,SessionId=secondSession,Intent=attestIntent,
    Authority=secondAuthority,Previous=priorReview,PreviousReviewerAuthority=reviewerAuthority,
    Proof=ReviewProof(attestIntent,secondIdentity,secondSession)};
var attested=C06PrivacyAssessmentPolicy.Decide(attesting,Guid.NewGuid());
Check(attested is {Revision:2,Command:C06PrivacyReviewCommand.Attest}&&attested.Reviewer==otherSubject&&
    attested.PreviousEventId==assessmentId&&attested.Outcome==priorReview.Outcome,"privacy independent attestation preserves exact assessment");
RejectReview(attesting with {Previous=null},"attest cannot create initial decision");
RejectReview(attesting with {PreviousReviewerAuthority=null},"missing current original reviewer authority");
RejectReview(attesting with {PreviousReviewerAuthority=reviewerAuthority with {Active=false}},"original reviewer no longer active");
RejectReview(attesting with {PreviousReviewerAuthority=reviewerAuthority with {Revision=6}},"original review authority revised");
RejectReview(attesting with {PreviousReviewerAuthority=reviewerAuthority with {AccountRevision=1}},"original reviewer account changed");
RejectReview(attesting with {Previous=priorReview with {ReviewerMembershipId=secondAuthority.MembershipId},
    PreviousReviewerAuthority=reviewerAuthority with {MembershipId=secondAuthority.MembershipId}},
    "independent attestation cannot reuse assessment membership");
RejectReview(attesting with {Previous=priorReview with {AuthorityId=secondAuthority.AuthorityId},
    PreviousReviewerAuthority=reviewerAuthority with {AuthorityId=secondAuthority.AuthorityId}},
    "independent attestation cannot reuse assessment authority");
RejectReview(attesting with {PreviousReviewerAuthority=reviewerAuthority with {FromUtc=now},Previous=priorReview with {RecordedAtUtc=now.AddSeconds(-1)}},
    "assessment must have occurred inside original authority window");
RejectReview(attesting with {Authority=secondAuthority with {MayAttest=false}},"independent reviewer lacks attestation permission");
RejectReview(attesting with {Previous=priorReview with {Outcome=C06PrivacyReviewOutcome.Deferred}},"cannot attest changed outcome");
RejectReview(attesting with {Previous=priorReview with {Revision=2}},"stale head revision");
RejectReview(attesting with {Previous=priorReview with {BasisRevision=2}},"stale basis attestation");
RejectReview(attesting with {Previous=priorReview with {PolicyRevision=2}},"stale policy attestation");
RejectReview(attesting with {Previous=priorReview with {Command=C06PrivacyReviewCommand.Attest}},"cannot attest an attestation");
var selfAttest=attestIntent with {AuthorityId=reviewerAuthority.AuthorityId};
RejectReview(attesting with {Identity=identity,SessionId=reviewSession,Authority=reviewerAuthority,Intent=selfAttest,
    Proof=ReviewProof(selfAttest,identity,reviewSession)},"same reviewer cannot attest own assessment");
Check(C06PrivacyAssessmentPolicy.Decide(attesting,assessmentId) is null,"privacy event ID cannot be reused");
var attestedEvent=attested!;
var revisedBasis=basis with {BasisId=Guid.NewGuid(),Revision=2,EvaluatedAtUtc=now};
var reconsider=assessIntent with {BasisId=revisedBasis.BasisId,BasisRevision=2,PreviousEventId=attestedEvent.EventId,ExpectedRevision=2};
var reconsiderEvidence=review with {Basis=revisedBasis,Previous=attestedEvent,Intent=reconsider,Proof=ReviewProof(reconsider,identity,reviewSession)};
Check(C06PrivacyAssessmentPolicy.Decide(reconsiderEvidence,Guid.NewGuid()) is {Revision:3,Command:C06PrivacyReviewCommand.Assess},
    "privacy newer evidence starts a new assessment without overwriting prior events");
RejectReview(reconsiderEvidence with {Basis=basis},"old evidence cannot restart review");
var repeated=assessIntent with {PreviousEventId=attestedEvent.EventId,ExpectedRevision=2};
RejectReview(review with {Previous=attestedEvent,Intent=repeated,Proof=ReviewProof(repeated,identity,reviewSession)},
    "same evidence cannot reopen attested assessment");
var exhaustedReview=reconsider with {ExpectedRevision=long.MaxValue-1};
RejectReview(reconsiderEvidence with {Previous=attestedEvent with {Revision=long.MaxValue-1},Intent=exhaustedReview,
    Proof=ReviewProof(exhaustedReview,identity,reviewSession)},"reserve revision for independent attestation");
Check(!priorReview.ToString().Contains(reviewScope.RequestId.ToString(),StringComparison.OrdinalIgnoreCase)&&
    !basis.ToString().Contains(basis.LegalEvidenceId.ToString(),StringComparison.OrdinalIgnoreCase),
    "privacy evidence representation redacts request and legal references");
Console.WriteLine($"PASS C06-11 PRIVACY ASSESSMENT DOMAIN contracts={count-privacyStart}; no fulfilment, legal finding or runtime MFA claim");

var resolutionStart=count;
PrivacyResolutionContracts.Run(Check,review,attesting);
Console.WriteLine($"PASS C06-11 PRIVACY RESOLUTION DOMAIN contracts={count-resolutionStart}; no category execution, delivery or legal compliance claimed");

var ownerAdminStart=count;
OwnerAdministrationContracts.Run(Check,identity,scope,OwnRead());
Console.WriteLine($"PASS C06-11 OWNER ADMINISTRATION DOMAIN contracts={count-ownerAdminStart}; bounded decisions only, no persisted administrative authority");

var childUseStart=count;
SubordinateCeilingUseContracts.Run(Check);
Console.WriteLine($"PASS C06-11 SUBORDINATE CEILING USE DOMAIN contracts={count-childUseStart}; live provenance contracts only, no runtime activation");

var rootGovernanceStart=count;
RootGovernanceContracts.Run(Check,identity,scope);
Console.WriteLine($"PASS C06-11 ROOT GOVERNANCE DOMAIN contracts={count-rootGovernanceStart}; independent decision only, no grant or runtime MFA activation");
var rootIntentCommitmentStart=count;
RootIntentCommitmentContracts.Run(Check);
Console.WriteLine($"PASS C06-11 ROOT INTENT HMAC contracts={count-rootIntentCommitmentStart}; synthetic canonical binding only");
