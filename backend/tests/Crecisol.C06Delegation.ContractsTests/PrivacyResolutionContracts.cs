using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using System.Security.Cryptography;

internal static class PrivacyResolutionContracts
{
    private static void TestRectificationKeyConfiguration(Action<bool,string> check)
    {
        var keys=Enumerable.Range(0,8).Select(_=>RandomNumberGenerator.GetBytes(32)).ToArray();
        void Denied(Action action,string label)
        {
            try{action();}
            catch(InvalidOperationException){check(true,label);return;}
            check(false,label);
        }
        try
        {
            using var config=new C06ProfileRectificationKeys(3,keys[0],7,keys[1],keys[2],keys[3]);
            using var copy=config.CloneFor(keys[4],keys[5],keys[6],keys[7]);
            check(copy.CommitmentVersion==3&&copy.ReplacementVersion==7&&
                copy.Commitment.Span.SequenceEqual(keys[0]),"rectification keys exact versioned composition");
            for(int i=0;i<4;i++)
            {
                var reused=keys.Skip(4).ToArray();reused[i]=keys[i];
                Denied(()=>{using var invalid=config.CloneFor(reused);},"rectification keys reject identity key reuse "+i);
            }
            Denied(()=>{using var invalid=new C06ProfileRectificationKeys(0,keys[0],7,keys[1],keys[2],keys[3]);},
                "rectification keys reject zero version");
            Denied(()=>{using var invalid=new C06ProfileRectificationKeys(3,keys[0],7,keys[1],keys[2],keys[2]);},
                "rectification keys reject cross-purpose reuse");
            Denied(()=>{using var invalid=new C06ProfileRectificationKeys(3,keys[0],7,new byte[32],keys[2],keys[3]);},
                "rectification keys reject zero material");
            var old=keys[0].ToArray();
            try
            {
                keys[0][0]^=1;
                check(config.Commitment.Span.SequenceEqual(old)&&copy.Commitment.Span.SequenceEqual(old),
                    "rectification keys reject caller alias mutation");
                var owned=config.Commitment;
                config.Dispose();
                check(owned.Span.IndexOfAnyExcept((byte)0)<0&&copy.Commitment.Span.SequenceEqual(old),
                    "rectification keys zero owned copy without zeroing other owner");
                Denied(()=>{using var invalid=config.CloneFor(keys[4],keys[5],keys[6],keys[7]);},
                    "rectification keys disposed configuration denied");
            }
            finally{CryptographicOperations.ZeroMemory(old);}
        }
        finally{foreach(var key in keys)CryptographicOperations.ZeroMemory(key);}
    }

    internal static void Run(Action<bool,string> check,C06LockedPrivacyReviewEvidence review,
        C06LockedPrivacyReviewEvidence attesting)
    {
        TestRectificationKeyConfiguration(check);
        var now=review.NowUtc;var tenant=review.Identity.TenantId;
        var resolver=TenantActorId.From(Guid.NewGuid());var member=Guid.NewGuid();var factor=Guid.NewGuid();
        var session=Guid.NewGuid();
        var identity=C06OperationalMembershipContext.VerifyLockedServerEvidence(new C06LockedIdentityEvidence
        {
            VerifiedHostTenant=tenant,SessionTenant=tenant,MembershipTenant=tenant,
            SessionActor=resolver,AccountActor=resolver,MembershipActor=resolver,FactorActor=resolver,
            SessionMembershipId=member,MembershipId=member,SessionFactorId=factor,FactorId=factor,
            SessionRevision=4,AccountRevisionInSession=7,CurrentAccountRevision=7,
            MembershipRevisionInSession=9,CurrentMembershipRevision=9,FactorRevision=1,
            VerifiedHostRevision=3,TenantCatalogRevision=4,
            VerifiedHostAddressMode=TenantAddressMode.Subdomain,TenantCatalogAddressMode=TenantAddressMode.Subdomain,
            SessionNotRevoked=true,AccountActive=true,AccountMailboxVerified=true,MembershipActive=true,FactorActive=true,
            SessionIssuedAtUtc=now.AddMinutes(-12),SessionLastSeenAtUtc=now.AddMinutes(-2),
            SessionExpiresAtUtc=now.AddMinutes(28),MfaVerifiedAtUtc=now.AddMinutes(-12),
            MembershipGrantedAtUtc=now.AddDays(-1),MembershipExpiresAtUtc=now.AddDays(5),
            ServerNowUtc=now,ServerIdleMinutes=30
        });
        static C06PrivacyVersionRef Ref(long revision=1)=>new(Guid.NewGuid(),revision);
        static C06PrivacyVersionRef EventRef(C06PrivacyReviewEvent e)=>new(e.EventId,e.Revision);
        C06PrivacyResolutionProof Proof(C06PrivacyResolutionIntent i)=>new(i,tenant,resolver,member,session,
            identity.SessionRevision,identity.AccountRevision,identity.MembershipRevision,now);
        C06PrivacyResolutionExecution Receipt(C06PrivacyResolutionIntent i)
        {
            bool notice=i.Effect==C06PrivacyResolutionEffect.Notice;
            return new(i,Guid.NewGuid(),notice?null:Guid.NewGuid(),now,true,!notice,true);
        }
        C06PrivacyReviewEvent Assess(C06PrivacyReviewScope s,C06PrivacyPolicyVersion p,C06PrivacyAssessmentBasis b,
            C06PrivacyReviewOutcome outcome,C06PrivacyReviewEvent? previous)
        {
            var authority=review.Authority with {Scope=s};
            var i=review.Intent with {Scope=s,PolicyId=p.PolicyId,PolicyRevision=p.Revision,
                BasisId=b.BasisId,BasisRevision=b.Revision,Outcome=outcome,
                PreviousEventId=previous?.EventId??Guid.Empty,ExpectedRevision=previous?.Revision??0};
            return C06PrivacyAssessmentPolicy.Decide(review with {Intent=i,Policy=p,Basis=b,
                Request=review.Request with {Scope=s},Authority=authority,Previous=previous,
                Proof=review.Proof! with {Intent=i}},Guid.NewGuid())??
                throw new InvalidOperationException("Resolution fixture assessment invalid.");
        }
        C06PrivacyReviewEvent Attest(C06PrivacyReviewScope s,C06PrivacyPolicyVersion p,C06PrivacyAssessmentBasis b,
            C06PrivacyReviewEvent a)
        {
            var authority=attesting.Authority with {Scope=s};
            var i=attesting.Intent with {Scope=s,PolicyId=p.PolicyId,PolicyRevision=p.Revision,
                BasisId=b.BasisId,BasisRevision=b.Revision,Outcome=a.Outcome,
                PreviousEventId=a.EventId,ExpectedRevision=a.Revision};
            return C06PrivacyAssessmentPolicy.Decide(attesting with {Intent=i,Policy=p,Basis=b,
                Request=review.Request with {Scope=s},Authority=authority,Previous=a,
                PreviousReviewerAuthority=review.Authority with {Scope=s},
                Proof=attesting.Proof! with {Intent=i}},Guid.NewGuid())??
                throw new InvalidOperationException("Resolution fixture attestation invalid.");
        }
        C06LockedPrivacyResolutionEvidence Build(string right,string category,C06PrivacyReviewOutcome outcome)
        {
            var s=review.Intent.Scope with {RequestId=Guid.NewGuid(),Right=right,Category=category};
            var p=review.Policy with {Right=right,Category=category};
            var b=review.Basis with {Scope=s,BasisId=Guid.NewGuid()};
            b=outcome switch
            {
                C06PrivacyReviewOutcome.NeedsEvidence=>b with {LegalEvidenceId=Guid.Empty},
                C06PrivacyReviewOutcome.Deferred=>b with {Hold=C06PrivacyHold.Active},
                C06PrivacyReviewOutcome.NotApplicable=>b with {Applicability=C06PrivacyApplicability.NotApplicable},
                _=>b
            };
            var a=Assess(s,p,b,outcome,null);var t=Attest(s,p,b,a);
            var effect=outcome!=C06PrivacyReviewOutcome.FurtherReview?C06PrivacyResolutionEffect.Notice:
                right switch
                {
                    "access"=>C06PrivacyResolutionEffect.SubjectAccessProjection,
                    "rectify"=>C06PrivacyResolutionEffect.CategoryRectification,
                    "erase"=>C06PrivacyResolutionEffect.CategoryMinimization,
                    "object"=>C06PrivacyResolutionEffect.ProcessingRestriction,
                    _=>throw new InvalidOperationException("Invalid fixture right.")
                };
            bool notice=effect==C06PrivacyResolutionEffect.Notice;
            var handler=notice?null:Ref();var targetVersion=notice?null:Ref();
            var i=new C06PrivacyResolutionIntent(s,EventRef(a),EventRef(t),new(p.PolicyId,p.Revision),
                new(b.BasisId,b.Revision),Ref(),Ref(),Ref(),Ref(),handler,targetVersion,effect,Guid.Empty,0);
            return new()
            {
                Identity=identity,SessionId=session,Intent=i,Request=review.Request with {Scope=s},
                Policy=p,Basis=b,Assessment=a,LatestAttestation=t,
                AssessorAuthority=review.Authority with {Scope=s},AttesterAuthority=attesting.Authority with {Scope=s},
                Authority=new(s,i.Authority,resolver,member,identity.AccountRevision,identity.MembershipRevision,
                    Guid.NewGuid(),effect,now.AddMinutes(-1),now.AddHours(1),null,true),
                Plan=new(s,i.Plan,i.Attestation,i.Policy,i.Basis,i.ResponseTemplate,handler,targetVersion,effect,
                    Guid.NewGuid(),now,now.AddHours(1),true,true),
                Recipient=new(s,i.Recipient,Guid.NewGuid(),now.AddMinutes(-1),now.AddHours(1),true),
                Target=notice?null:new(s,targetVersion!,handler!,Guid.NewGuid(),now,true,true),
                PreviousResolution=null,Proof=Proof(i),Execution=null,NowUtc=now
            };
        }
        C06PrivacyResolutionEvent? Decide(C06LockedPrivacyResolutionEvidence e)=>
            C06PrivacyResolutionPolicy.Decide(e with {Execution=Receipt(e.Intent)},Guid.NewGuid());
        void Deny(C06LockedPrivacyResolutionEvidence? e,string label)
        {
            check(!C06PrivacyResolutionPolicy.CanExecute(e),"resolution execute denies "+label);
            check(e is null?C06PrivacyResolutionPolicy.Decide(null,Guid.NewGuid()) is null:
                Decide(e) is null,"resolution receipt denies "+label);
        }

        // Complete four-right/four-category matrix. All valid states are
        // generated by the actual existing assessment and attestation policy.
        foreach(var right in new[]{"access","rectify","erase","object"})
        foreach(var category in new[]{"profile","identity","security","case-records"})
        foreach(var outcome in Enum.GetValues<C06PrivacyReviewOutcome>())
        {
            if(outcome==C06PrivacyReviewOutcome.Deferred&&right!="erase")continue;
            var e=Build(right,category,outcome);
            var expected=outcome switch
            {
                C06PrivacyReviewOutcome.NeedsEvidence=>C06PrivacyResolutionStatus.EvidenceRequested,
                C06PrivacyReviewOutcome.Deferred=>C06PrivacyResolutionStatus.Deferred,
                C06PrivacyReviewOutcome.NotApplicable=>C06PrivacyResolutionStatus.NonApplicabilityResponseRecorded,
                _=>C06PrivacyResolutionStatus.CategoryActionRecorded
            };
            var label=right+"/"+category+"/"+outcome;
            check(C06PrivacyResolutionPolicy.CanPrepare(e with {Proof=null}),"resolution prepares "+label);
            check(C06PrivacyResolutionPolicy.CanExecute(e),"resolution exact proof "+label);
            var decision=Decide(e);
            check(decision is {Revision:1}&&decision.Status==expected&&decision.Intent==e.Intent&&
                decision.ResponsePublicationId!=Guid.Empty&&
                (decision.CategoryExecutionId is null)==(e.Intent.Effect==C06PrivacyResolutionEffect.Notice),
                "resolution exact receipt "+label);
            foreach(var reused in new[]{e.Assessment.AuthorityId,e.LatestAttestation.AuthorityId})
            {
                var authority=e.Intent.Authority with {Id=reused};
                var intent=e.Intent with {Authority=authority};
                var collision=e with {Intent=intent,Authority=e.Authority with {Version=authority},Proof=Proof(intent)};
                check(!C06PrivacyResolutionPolicy.CanPrepare(collision with {Proof=null}),"resolution prepares deny reused reviewer authority "+label);
                Deny(collision,"reused reviewer authority "+label);
            }
        }
        var valid=Build("erase","profile",C06PrivacyReviewOutcome.FurtherReview);
        var i0=valid.Intent;var s0=i0.Scope;var target=valid.Target!;var proof=valid.Proof!;
        var otherTenant=TenantId.From(Guid.NewGuid());var otherSubject=TenantActorId.From(Guid.NewGuid());
        Deny(null,"missing evidence");
        Deny(valid with {Proof=null},"missing MFA consumption");
        Deny(valid with {SessionId=Guid.Empty},"missing session");
        Deny(valid with {SessionId=Guid.NewGuid()},"wrong session");
        Deny(valid with {NowUtc=now.AddSeconds(1)},"stale identity clock");
        Deny(valid with {Request=valid.Request with {IntakeIdentityVerified=false}},"unverified intake");
        Deny(valid with {Request=valid.Request with {Scope=s0 with {Tenant=otherTenant}}},"cross tenant request");
        Deny(valid with {Request=valid.Request with {Scope=s0 with {Subject=otherSubject}}},"wrong subject");
        Deny(valid with {LatestAttestation=valid.LatestAttestation with {Command=C06PrivacyReviewCommand.Assess}},"no independent attestation");
        Deny(valid with {LatestAttestation=valid.LatestAttestation with {PreviousEventId=Guid.NewGuid()}},"broken review chain");
        Deny(valid with {LatestAttestation=valid.LatestAttestation with {Revision=3}},"stale review head");
        Deny(valid with {LatestAttestation=valid.LatestAttestation with {Reviewer=valid.Assessment.Reviewer}},"same reviewer");
        Deny(valid with {AssessorAuthority=valid.AssessorAuthority with {Active=false}},"inactive assessor");
        Deny(valid with {AttesterAuthority=valid.AttesterAuthority with {RevokedAtUtc=now}},"revoked attester");
        Deny(valid with {AttesterAuthority=valid.AttesterAuthority with {Revision=99}},"stale attester revision");
        Deny(valid with {AssessorAuthority=valid.AssessorAuthority with {FromUtc=now.AddSeconds(1)}},"future assessor");
        Deny(valid with {Authority=valid.Authority with {CurrentApproved=false}},"unapproved execution authority");
        Deny(valid with {Authority=valid.Authority with {Actor=s0.Subject}},"self resolution");
        Deny(valid with {Authority=valid.Authority with {Actor=valid.Assessment.Reviewer},Identity=review.Identity},"assessor cannot resolve");
        Deny(valid with {Authority=valid.Authority with {RevokedAtUtc=now}},"revoked resolver");
        Deny(valid with {Authority=valid.Authority with {UntilUtc=now}},"expired resolver");
        Deny(valid with {Authority=valid.Authority with {AccountRevision=1}},"stale resolver account");
        Deny(valid with {Authority=valid.Authority with {Effect=C06PrivacyResolutionEffect.SubjectAccessProjection}},"wrong authority effect");
        Deny(valid with {Policy=valid.Policy with {CurrentApproved=false}},"withdrawn policy");
        Deny(valid with {Policy=valid.Policy with {Revision=valid.Policy.Revision+1}},"policy revised");
        Deny(valid with {Basis=valid.Basis with {Revision=valid.Basis.Revision+1}},"evidence revised");
        Deny(valid with {Basis=valid.Basis with {Hold=C06PrivacyHold.Active}},"legal hold added");
        Deny(valid with {Basis=valid.Basis with {Retention=C06PrivacyRetention.Indefinite}},"mandatory retention");
        Deny(valid with {Basis=valid.Basis with {Retention=C06PrivacyRetention.RetainUntil,RetainUntilUtc=now.AddHours(1)}},"unelapsed retention");
        Deny(valid with {Basis=valid.Basis with {LegalEvidenceId=Guid.Empty}},"legal evidence missing");
        Deny(valid with {Basis=valid.Basis with {Hold=C06PrivacyHold.Unknown}},"unknown hold");
        Deny(valid with {Plan=valid.Plan with {CurrentApproved=false}},"unapproved plan");
        Deny(valid with {Plan=valid.Plan with {ProtectedRecordsExcluded=false}},"protected records included");
        Deny(valid with {Plan=valid.Plan with {Attestation=Ref()}},"plan for another review");
        Deny(valid with {Plan=valid.Plan with {ResponseTemplate=Ref()}},"changed response template");
        Deny(valid with {Plan=valid.Plan with {FromUtc=now.AddSeconds(-1)}},"plan predates attestation");
        Deny(valid with {Recipient=valid.Recipient with {Scope=s0 with {Subject=otherSubject}}},"recipient substitution");
        Deny(valid with {Recipient=valid.Recipient with {CurrentVerified=false}},"unverified recipient");
        Deny(valid with {Recipient=valid.Recipient with {UntilUtc=now}},"expired recipient");
        Deny(valid with {Recipient=valid.Recipient with {Version=Ref()}},"recipient revision changed");
        Deny(valid with {Target=null},"missing target");
        Deny(valid with {Target=target with {Scope=s0 with {Category="identity"}}},"cross category target");
        Deny(valid with {Target=target with {Scope=s0 with {Tenant=otherTenant}}},"cross tenant target");
        Deny(valid with {Target=target with {Scope=s0 with {Subject=otherSubject}}},"cross subject target");
        Deny(valid with {Target=target with {Handler=Ref()}},"handler substitution");
        Deny(valid with {Target=target with {ProtectedRecordsExcluded=false}},"target includes protected records");
        Deny(valid with {Target=target with {VerifiedAtUtc=now.AddSeconds(-1)}},"target not verified in transaction");
        Deny(valid with {Target=target with {Version=Ref()}},"target snapshot changed");
        Deny(valid with {Proof=proof with {Intent=i0 with {Recipient=Ref()}}},"proof for another recipient");
        Deny(valid with {Proof=proof with {Intent=i0 with {Plan=Ref()}}},"proof for another plan");
        Deny(valid with {Proof=proof with {SessionRevision=1}},"stale session proof");
        Deny(valid with {Proof=proof with {ConsumedAtUtc=now.AddSeconds(-1)}},"old proof");
        Deny(valid with {Intent=i0 with {ExpectedResolutionRevision=long.MaxValue}},"revision overflow");
        Deny(valid with {Intent=i0 with {PreviousResolutionId=Guid.NewGuid()}},"invented previous resolution");
        check(C06PrivacyResolutionPolicy.Decide(valid,Guid.NewGuid()) is null,"resolution never records without effect and publication");
        var x=Receipt(i0);
        void DenyReceipt(C06PrivacyResolutionExecution value,string label)=>
            check(C06PrivacyResolutionPolicy.Decide(valid with {Execution=value},Guid.NewGuid()) is null,"resolution receipt "+label);
        DenyReceipt(x with {SubjectPublicationVerified=false},"unverified publication");
        DenyReceipt(x with {CategoryEffectVerified=false},"unverified category effect");
        DenyReceipt(x with {ProtectedRecordsPreserved=false},"protected records changed");
        DenyReceipt(x with {CategoryExecutionId=null},"missing category receipt");
        DenyReceipt(x with {CategoryExecutionId=Guid.Empty},"empty category receipt");
        DenyReceipt(x with {ResponsePublicationId=Guid.Empty},"empty publication ID");
        DenyReceipt(x with {CategoryExecutionId=x.ResponsePublicationId},"effect and publication IDs collide");
        DenyReceipt(x with {Intent=i0 with {Target=Ref()}},"receipt for different snapshot");
        DenyReceipt(x with {RecordedAtUtc=now.AddSeconds(-1)},"old receipt");
        check(C06PrivacyResolutionPolicy.Decide(valid with {Execution=x},x.ResponsePublicationId) is null,"resolution event cannot reuse publication ID");
        check(!C06PrivacyResolutionPolicy.CanExecute(valid with {Execution=x}),"resolution cannot reexecute after effect");
        var notice=Build("erase","profile",C06PrivacyReviewOutcome.Deferred);
        check(C06PrivacyResolutionPolicy.Decide(notice with {Execution=Receipt(notice.Intent) with
            {CategoryExecutionId=Guid.NewGuid(),CategoryEffectVerified=true}},Guid.NewGuid()) is null,
            "resolution notice never accepts destructive receipt");
        Deny(notice with {Target=target},"notice cannot target content");

        // Replay must fail even with a fresh proof for the updated resolution
        // revision. Only genuinely newer assessed evidence can reopen.
        var first=Decide(valid)??throw new InvalidOperationException("Resolution fixture event invalid.");
        var replay=i0 with {PreviousResolutionId=first.EventId,ExpectedResolutionRevision=1};
        Deny(valid with {PreviousResolution=first,Intent=replay,Proof=Proof(replay)},"same attestation replay");
        var b2=valid.Basis with {BasisId=Guid.NewGuid(),Revision=valid.Basis.Revision+1,EvaluatedAtUtc=now};
        var a2=Assess(s0,valid.Policy,b2,C06PrivacyReviewOutcome.FurtherReview,valid.LatestAttestation);
        var t2=Attest(s0,valid.Policy,b2,a2);
        var next=i0 with {Assessment=EventRef(a2),Attestation=EventRef(t2),Basis=new(b2.BasisId,b2.Revision),
            Plan=Ref(),Target=new(target.Version.Id,target.Version.Revision+1),
            PreviousResolutionId=first.EventId,ExpectedResolutionRevision=1};
        var second=valid with {Intent=next,Basis=b2,Assessment=a2,LatestAttestation=t2,PreviousResolution=first,
            Plan=valid.Plan with {Version=next.Plan,Attestation=next.Attestation,Basis=next.Basis,Target=next.Target},
            Target=target with {Version=next.Target!},Proof=Proof(next)};
        check(Decide(second) is {Revision:2},"resolution newer evidence and snapshot append next event");
        var staleTarget=next with {Target=i0.Target};
        Deny(second with {Intent=staleTarget,Proof=Proof(staleTarget),Plan=second.Plan with {Target=i0.Target},Target=target},
            "old data snapshot cannot be executed again");
        var stalePlan=next with {Plan=i0.Plan};
        Deny(second with {Intent=stalePlan,Proof=Proof(stalePlan),Plan=second.Plan with {Version=i0.Plan}},"old plan cannot be reused");
        check(C06PrivacyResolutionPolicy.Decide(second with {Execution=Receipt(next) with
            {ResponsePublicationId=first.ResponsePublicationId}},Guid.NewGuid()) is null,"resolution old publication cannot be replayed");
        check(!first.ToString().Contains(s0.RequestId.ToString(),StringComparison.OrdinalIgnoreCase)&&
            !valid.Intent.ToString().Contains(i0.Recipient.Id.ToString(),StringComparison.OrdinalIgnoreCase),
            "resolution logging redacts identifiers");


        // Narrow object/profile effect: deny optional photo projection and
        // upload without deleting data or deriving authority from a request.
        var restriction=Build("object","profile",C06PrivacyReviewOutcome.FurtherReview);
        var restrictionTarget=restriction.Target??throw new InvalidOperationException("Missing restriction target.");
        var restrictionIntent=restriction.Intent with {Handler=C06ProfilePhotoRestrictionPolicy.Handler};
        restriction=restriction with {Intent=restrictionIntent,
            Plan=restriction.Plan with {Handler=C06ProfilePhotoRestrictionPolicy.Handler},
            Target=restrictionTarget with {Handler=C06ProfilePhotoRestrictionPolicy.Handler},
            Proof=Proof(restrictionIntent)};
        var restrictionBefore=new C06ProfilePhotoRestrictionState(restrictionIntent.Scope.Tenant,
            restrictionIntent.Scope.Subject,0,null,null);
        var restrictionLocked=new C06LockedProfilePhotoRestriction(restrictionBefore,now);
        var restrictionSource=new C06ProfilePhotoRestrictionSource(restrictionIntent.Scope,restrictionIntent.Plan,
            restrictionTarget.Version,C06ProfilePhotoRestrictionPolicy.Handler,restriction.Plan.ApprovalEvidenceId,
            restrictionTarget.VerificationEvidenceId,restriction.Policy.PurposeRuleId,
            restriction.Basis.PurposeEvidenceId,Guid.NewGuid(),restrictionBefore,now,true);
        check(C06ProfilePhotoRestrictionPolicy.CanPrepare(restriction with {Proof=null},restrictionSource,restrictionLocked),
            "photo restriction prepares exact independent source");
        check(!C06ProfilePhotoRestrictionPolicy.CanPrepare(restriction,restrictionSource,restrictionLocked),
            "photo restriction preparation rejects consumed proof");
        var restrictionMutation=C06ProfilePhotoRestrictionPolicy.PlanAfterMfa(restriction,restrictionSource,restrictionLocked)??
            throw new InvalidOperationException("Photo restriction fixture unexpectedly denied.");
        var restrictionAfter=new C06LockedProfilePhotoRestriction(restrictionMutation.After,now);
        check(restrictionMutation.Before==restrictionBefore&&restrictionMutation.After==(restrictionBefore with
            {Revision=1,RequestId=restrictionIntent.Scope.RequestId,RestrictedAtUtc=now}),
            "photo restriction transitions only the tenant subject restriction state");
        check(C06ProfilePhotoRestrictionPolicy.MatchesApplied(restriction,restrictionSource,restrictionLocked,
            restrictionMutation,restrictionAfter),"photo restriction exact readback");
        foreach(var treatment in Enum.GetValues<C06OptionalProfilePhotoTreatment>())
        {
            bool Allows(C06LockedProfilePhotoRestriction? row,DateTimeOffset checkedAt)=>
                C06ProfilePhotoRestrictionPolicy.MayProcess(treatment,restrictionBefore.Tenant,
                    restrictionBefore.Subject,row,checkedAt);
            check(Allows(restrictionLocked,now),"photo restriction verified absence permits "+treatment);
            check(!Allows(restrictionAfter,now),"photo restriction active blocks "+treatment);
            check(!Allows(restrictionAfter with {VerifiedAtUtc=now.AddDays(1)},now.AddDays(1)),
                "photo restriction persists independently of resolution expiry "+treatment);
            check(!Allows(null,now),"photo restriction unavailable state denies "+treatment);
            check(!Allows(restrictionLocked with {VerifiedAtUtc=now.AddSeconds(-1)},now),
                "photo restriction stale lookup denies "+treatment);
            foreach(var badState in new[]{
                restrictionBefore with {Tenant=otherTenant},restrictionBefore with {Subject=otherSubject},
                restrictionBefore with {Revision=-1},restrictionBefore with {Revision=2},
                restrictionBefore with {RequestId=Guid.NewGuid()},restrictionBefore with {RestrictedAtUtc=now},
                restrictionBefore with {Revision=1},restrictionMutation.After with {RequestId=Guid.Empty},
                restrictionMutation.After with {RestrictedAtUtc=now.AddSeconds(1)}
            })check(!Allows(new(badState,now),now),"photo restriction malformed or foreign state denies "+treatment);
        }
        check(!C06ProfilePhotoRestrictionPolicy.MayProcess((C06OptionalProfilePhotoTreatment)99,
            restrictionBefore.Tenant,restrictionBefore.Subject,restrictionLocked,now),
            "photo restriction unknown purpose denied");
        void DenyRestriction(C06LockedPrivacyResolutionEvidence? e,C06ProfilePhotoRestrictionSource? src,
            C06LockedProfilePhotoRestriction? row,string label)=>
            check(C06ProfilePhotoRestrictionPolicy.PlanAfterMfa(e,src,row) is null,"photo restriction denies "+label);
        DenyRestriction(null,restrictionSource,restrictionLocked,"missing evidence");
        DenyRestriction(restriction,null,restrictionLocked,"missing source");
        DenyRestriction(restriction,restrictionSource,null,"unknown state");
        DenyRestriction(restriction with {Proof=null},restrictionSource,restrictionLocked,"missing MFA");
        DenyRestriction(restriction with {Proof=restriction.Proof! with {SessionId=Guid.NewGuid()}},
            restrictionSource,restrictionLocked,"foreign MFA");
        DenyRestriction(restriction with {Authority=restriction.Authority with {RevokedAtUtc=now}},
            restrictionSource,restrictionLocked,"revoked authority");
        DenyRestriction(restriction with {Plan=restriction.Plan with {ProtectedRecordsExcluded=false}},
            restrictionSource,restrictionLocked,"mandatory records not protected");
        DenyRestriction(restriction with {Basis=restriction.Basis with {Retention=C06PrivacyRetention.Unknown}},
            restrictionSource,restrictionLocked,"unknown retention");
        DenyRestriction(Build("object","identity",C06PrivacyReviewOutcome.FurtherReview),
            restrictionSource,restrictionLocked,"cross category");
        DenyRestriction(Build("erase","profile",C06PrivacyReviewOutcome.FurtherReview),
            restrictionSource,restrictionLocked,"cross effect");
        DenyRestriction(restriction,restrictionSource,restrictionAfter,"replay already restricted");
        DenyRestriction(restriction,restrictionSource with {ApprovedBefore=restrictionMutation.After},
            restrictionAfter,"no second effect even with new source");
        foreach(var wrongRestrictionSource in new[]{
            restrictionSource with {Scope=restrictionSource.Scope with {Tenant=otherTenant}},
            restrictionSource with {Scope=restrictionSource.Scope with {Subject=otherSubject}},
            restrictionSource with {Scope=restrictionSource.Scope with {RequestId=Guid.NewGuid()}},
            restrictionSource with {Plan=Ref()},restrictionSource with {Target=Ref()},restrictionSource with {Handler=Ref()},
            restrictionSource with {PlanApprovalEvidenceId=Guid.NewGuid()},
            restrictionSource with {TargetVerificationEvidenceId=Guid.NewGuid()},
            restrictionSource with {PurposeRuleId=Guid.NewGuid()},restrictionSource with {PurposeEvidenceId=Guid.NewGuid()},
            restrictionSource with {RestrictionApprovalEvidenceId=Guid.Empty},
            restrictionSource with {RestrictionApprovalEvidenceId=restrictionSource.PlanApprovalEvidenceId},
            restrictionSource with {RestrictionApprovalEvidenceId=restrictionSource.TargetVerificationEvidenceId},
            restrictionSource with {RestrictionApprovalEvidenceId=restrictionSource.PurposeEvidenceId},
            restrictionSource with {CurrentVerified=false},restrictionSource with {VerifiedAtUtc=now.AddSeconds(-1)}
        })DenyRestriction(restriction,wrongRestrictionSource,restrictionLocked,"substituted source");
        foreach(var incorrectAfter in new[]{
            restrictionBefore,restrictionMutation.After with {Tenant=otherTenant},
            restrictionMutation.After with {Subject=otherSubject},
            restrictionMutation.After with {RequestId=Guid.NewGuid()},
            restrictionMutation.After with {RestrictedAtUtc=now.AddTicks(-10)}
        })check(!C06ProfilePhotoRestrictionPolicy.MatchesApplied(restriction,restrictionSource,restrictionLocked,
            restrictionMutation,new(incorrectAfter,now)),"photo restriction rejects mismatched readback");
        check(!C06ProfilePhotoRestrictionPolicy.MatchesApplied(restriction,restrictionSource,restrictionLocked,
            restrictionMutation with {After=restrictionBefore},restrictionAfter),
            "photo restriction rejects changed mutation");
        // A restriction does not erase retained data. A verified active hold
        // and indefinite retention do not force continued OPTIONAL processing.
        check(C06ProfilePhotoRestrictionPolicy.PlanAfterMfa(restriction with {Basis=restriction.Basis with
            {Hold=C06PrivacyHold.Active,Retention=C06PrivacyRetention.Indefinite,RetainUntilUtc=null}},
            restrictionSource,restrictionLocked) is not null,"photo restriction preserves retained data under hold");
        check(!restrictionMutation.ToString().Contains(restrictionIntent.Scope.RequestId.ToString(),StringComparison.OrdinalIgnoreCase)&&
            !restrictionAfter.ToString().Contains(restrictionBefore.Tenant.Value.ToString(),StringComparison.OrdinalIgnoreCase)&&
            !restrictionAfter.ToString().Contains(restrictionIntent.Scope.RequestId.ToString(),StringComparison.OrdinalIgnoreCase),
            "photo restriction logging redacts identifiers");


        // Independent canonical vector: RFC-order UUID bytes, little-endian Int64.
        // The expected HMAC was also derived with Python hmac/struct/uuid.
        static Guid RestrictionVectorId(int n)=>Guid.Parse($"00000000-0000-4000-8000-{n:x12}");
        var restrictionVectorKey=Enumerable.Range(1,32).Select(n=>(byte)n).ToArray();
        var restrictionRecorded=new DateTimeOffset(2026,1,2,3,4,5,TimeSpan.Zero).AddTicks(1234560);
        var restrictionVectorScope=new C06PrivacyReviewScope(TenantId.From(RestrictionVectorId(1)),
            TenantActorId.From(RestrictionVectorId(2)),RestrictionVectorId(3),"object","profile");
        var restrictionVectorState=new C06ProfilePhotoRestrictionState(restrictionVectorScope.Tenant,
            restrictionVectorScope.Subject,0,null,null);
        var restrictionVectorSource=new C06ProfilePhotoRestrictionSource(restrictionVectorScope,
            new(RestrictionVectorId(4),2),new(RestrictionVectorId(5),3),C06ProfilePhotoRestrictionPolicy.Handler,
            RestrictionVectorId(6),RestrictionVectorId(7),RestrictionVectorId(8),RestrictionVectorId(9),
            RestrictionVectorId(10),restrictionVectorState,restrictionRecorded.AddSeconds(1),true);
        var restrictionVectorLock=new C06LockedProfilePhotoRestriction(restrictionVectorState,restrictionVectorSource.VerifiedAtUtc);
        var restrictionVectorMac=C06ProfilePhotoRestrictionCommitment.Source(restrictionVectorKey,7,
            restrictionVectorSource,restrictionRecorded)??throw new InvalidOperationException("Missing restriction vector.");
        try
        {
            check(Convert.ToHexString(restrictionVectorMac)=="07B4ED54C6CB367F8F500CB3B1EED8E0DC92A0ECCFED74F2ED53B4F1D6A6D10B",
                "photo restriction source canonical HMAC vector");
            bool RestrictionMatches(C06ProfilePhotoRestrictionSource candidate,C06LockedProfilePhotoRestriction state,
                long version=7,DateTimeOffset? recorded=null)=>
                C06ProfilePhotoRestrictionCommitment.MatchesSource(restrictionVectorKey,version,candidate,
                    recorded??restrictionRecorded,state,restrictionVectorMac);
            check(RestrictionMatches(restrictionVectorSource,restrictionVectorLock),"photo restriction source exact MAC");
            check(RestrictionMatches(restrictionVectorSource with {VerifiedAtUtc=restrictionRecorded.AddMinutes(1)},
                restrictionVectorLock with {VerifiedAtUtc=restrictionRecorded.AddMinutes(1)}),
                "photo restriction source independent observation clock");
            foreach(var forged in new[]{
                restrictionVectorSource with {Scope=restrictionVectorScope with {RequestId=Guid.NewGuid()}},
                restrictionVectorSource with {Scope=restrictionVectorScope with {Right="erase"}},
                restrictionVectorSource with {Scope=restrictionVectorScope with {Category="identity"}},
                restrictionVectorSource with {Plan=Ref()},restrictionVectorSource with {Target=Ref()},
                restrictionVectorSource with {Handler=Ref()},
                restrictionVectorSource with {PlanApprovalEvidenceId=Guid.NewGuid()},
                restrictionVectorSource with {TargetVerificationEvidenceId=Guid.NewGuid()},
                restrictionVectorSource with {PurposeRuleId=Guid.NewGuid()},
                restrictionVectorSource with {PurposeEvidenceId=Guid.NewGuid()},
                restrictionVectorSource with {RestrictionApprovalEvidenceId=Guid.NewGuid()},
                restrictionVectorSource with {CurrentVerified=false},
                restrictionVectorSource with {ApprovedBefore=restrictionVectorState with {Revision=1}}
            })check(!RestrictionMatches(forged,restrictionVectorLock),"photo restriction source substitution denied");
            foreach(var state in new[]{
                restrictionVectorState with {Tenant=otherTenant},restrictionVectorState with {Subject=otherSubject},
                restrictionVectorState with {Revision=1},restrictionVectorState with {RequestId=Guid.NewGuid()}
            })check(!RestrictionMatches(restrictionVectorSource,restrictionVectorLock with {State=state}),
                "photo restriction source locked-state mismatch denied");
            check(!RestrictionMatches(restrictionVectorSource,restrictionVectorLock,8),"photo restriction source key version denied");
            check(!RestrictionMatches(restrictionVectorSource,restrictionVectorLock,7,restrictionRecorded.AddTicks(10)),
                "photo restriction source recorded time denied");
            check(!RestrictionMatches(restrictionVectorSource,restrictionVectorLock with {VerifiedAtUtc=restrictionRecorded}),
                "photo restriction source stale observation denied");
            check(!C06ProfilePhotoRestrictionCommitment.MatchesSource(new byte[32],7,restrictionVectorSource,
                restrictionRecorded,restrictionVectorLock,restrictionVectorMac),"photo restriction source zero key denied");
            check(!C06ProfilePhotoRestrictionCommitment.MatchesSource(restrictionVectorKey,7,restrictionVectorSource,
                restrictionRecorded,restrictionVectorLock,new byte[32]),"photo restriction source invalid MAC denied");
        }
        finally{CryptographicOperations.ZeroMemory(restrictionVectorKey);CryptographicOperations.ZeroMemory(restrictionVectorMac);}


        // Confirmation commitment must distinguish review and authority changes
        // from an observation clock; a source MAC alone is not an intent.
        var restrictionIntentKey=RandomNumberGenerator.GetBytes(32);
        var restrictionIntentSourceKey=RandomNumberGenerator.GetBytes(32);
        var restrictionApprovedAt=now.AddTicks(-10);
        var restrictionIntentSourceMac=C06ProfilePhotoRestrictionCommitment.Source(restrictionIntentSourceKey,7,
            restrictionSource,restrictionApprovedAt)??throw new InvalidOperationException("Restriction intent source missing.");
        byte[]? RestrictionIntentMac(C06LockedPrivacyResolutionEvidence? e,C06ProfilePhotoRestrictionSource? src=null,
            C06LockedProfilePhotoRestriction? row=null,long version=7,byte[]? ik=null,byte[]? sk=null,byte[]? mac=null,
            DateTimeOffset? approvedAt=null)=>
            C06ProfilePhotoRestrictionCommitment.ConfirmationIntent(ik??restrictionIntentKey,sk??restrictionIntentSourceKey,
                version,e,src??restrictionSource,approvedAt??restrictionApprovedAt,row??restrictionLocked,mac??restrictionIntentSourceMac);
        byte[]? restrictionPrepared=null,restrictionConfirmed=null;
        try
        {
            restrictionPrepared=RestrictionIntentMac(restriction with {Proof=null});
            restrictionConfirmed=RestrictionIntentMac(restriction);
            check(restrictionPrepared is {Length:32}&&restrictionConfirmed is {Length:32}&&
                CryptographicOperations.FixedTimeEquals(restrictionPrepared,restrictionConfirmed),
                "photo restriction intent stable before and after consumed MFA");
            check(RestrictionIntentMac(null) is null,"photo restriction intent missing evidence denied");
            check(RestrictionIntentMac(restriction,ik:restrictionIntentSourceKey) is null,"photo restriction intent key reuse denied");
            check(RestrictionIntentMac(restriction,ik:new byte[32]) is null,"photo restriction intent zero key denied");
            check(RestrictionIntentMac(restriction,sk:restrictionIntentKey) is null,"photo restriction intent wrong source key denied");
            check(RestrictionIntentMac(restriction,mac:new byte[32]) is null,"photo restriction intent invalid MAC denied");
            check(RestrictionIntentMac(restriction,version:8) is null,"photo restriction intent key version denied");
            check(RestrictionIntentMac(restriction,approvedAt:restrictionApprovedAt.AddTicks(10)) is null,
                "photo restriction intent approval time substitution denied");
            check(RestrictionIntentMac(restriction,src:restrictionSource with {RestrictionApprovalEvidenceId=Guid.NewGuid()}) is null,
                "photo restriction intent source substitution denied");
            check(RestrictionIntentMac(restriction,row:restrictionAfter) is null,"photo restriction intent replay denied");
            check(RestrictionIntentMac(restriction with {Proof=restriction.Proof! with {SessionId=Guid.NewGuid()}}) is null,
                "photo restriction intent foreign MFA denied");
            check(RestrictionIntentMac(Build("erase","profile",C06PrivacyReviewOutcome.FurtherReview)) is null,
                "photo restriction intent cross effect denied");
            foreach(var changed in new[]{
                restriction with {Authority=restriction.Authority with {ApprovalEvidenceId=Guid.NewGuid()}},
                restriction with {Recipient=restriction.Recipient with {VerificationEvidenceId=Guid.NewGuid()}},
                restriction with {Basis=restriction.Basis with {Hold=C06PrivacyHold.Active,Retention=C06PrivacyRetention.Indefinite,RetainUntilUtc=null}},
                restriction with {Basis=restriction.Basis with {LegalEvidenceId=Guid.NewGuid()}},
                restriction with {Policy=restriction.Policy with {LegalBasisRuleId=Guid.NewGuid()}},
                restriction with {AssessorAuthority=restriction.AssessorAuthority with {AuthorityEvidenceId=Guid.NewGuid()}}
            })
            {
                var different=RestrictionIntentMac(changed);
                try{check(different is null||!CryptographicOperations.FixedTimeEquals(restrictionPrepared!,different),
                    "photo restriction intent binds independent decision context");}
                finally{if(different is not null)CryptographicOperations.ZeroMemory(different);}
            }
        }
        finally
        {
            foreach(var bytes in new byte[]?[]{restrictionIntentKey,restrictionIntentSourceKey,restrictionIntentSourceMac,
                restrictionPrepared,restrictionConfirmed})
                if(bytes is not null)CryptographicOperations.ZeroMemory(bytes);
        }

        // First scoped minimization handler: only the optional photo, never a
        // deletion of account, encrypted profile envelope or protected history.
        var minimization=Build("erase","profile",C06PrivacyReviewOutcome.FurtherReview);
        var photoTarget=minimization.Target??throw new InvalidOperationException("Missing photo minimization target.");
        var photoIntent=minimization.Intent with {Handler=C06ProfilePhotoMinimizationPolicy.Handler};
        minimization=minimization with {Intent=photoIntent,
            Plan=minimization.Plan with {Handler=C06ProfilePhotoMinimizationPolicy.Handler},
            Target=photoTarget with {Handler=C06ProfilePhotoMinimizationPolicy.Handler},
            Proof=Proof(photoIntent)};
        var photoBefore=new C06ProfilePhotoMinimizationSnapshot(photoIntent.Scope,now.AddMinutes(-10),
            4,new string('A',64),2,new string('B',64));
        var photoSource=new C06ProfilePhotoMinimizationSource(photoIntent.Scope,photoIntent.Plan,
            photoTarget.Version,C06ProfilePhotoMinimizationPolicy.Handler,minimization.Plan.ApprovalEvidenceId,
            photoTarget.VerificationEvidenceId,Guid.NewGuid(),photoBefore,now,true);
        check(C06ProfilePhotoMinimizationPolicy.CanPrepare(minimization with {Proof=null},photoSource,photoBefore),
            "photo minimization exact independent source prepares");
        check(!C06ProfilePhotoMinimizationPolicy.CanPrepare(minimization,photoSource,photoBefore),
            "photo minimization preparation rejects consumed proof");
        var photoMutation=C06ProfilePhotoMinimizationPolicy.PlanAfterMfa(minimization,photoSource,photoBefore)??
            throw new InvalidOperationException("Photo minimization fixture unexpectedly denied.");
        check(photoMutation.Before==photoBefore&&photoMutation.After==(photoBefore with
            {PhotoState=0,PhotoCommitment=null,UpdatedAtUtc=now}),"photo minimization preserves exact profile commitment");
        check(C06ProfilePhotoMinimizationPolicy.MatchesApplied(minimization,photoSource,photoBefore,
            photoMutation,photoMutation.After),"photo minimization exact readback matches");
        void DenyPhoto(C06LockedPrivacyResolutionEvidence? evidence,C06ProfilePhotoMinimizationSource? source,
            C06ProfilePhotoMinimizationSnapshot? row,string label)=>
            check(C06ProfilePhotoMinimizationPolicy.PlanAfterMfa(evidence,source,row) is null,"photo minimization denies "+label);
        DenyPhoto(null,photoSource,photoBefore,"missing evidence");
        DenyPhoto(minimization,null,photoBefore,"missing source");
        DenyPhoto(minimization,photoSource,null,"missing locked row");
        DenyPhoto(minimization with {Proof=null},photoSource,photoBefore,"missing consumed MFA");
        DenyPhoto(minimization with {Proof=minimization.Proof! with {SessionId=Guid.NewGuid()}},
            photoSource,photoBefore,"foreign MFA session");
        DenyPhoto(minimization with {Authority=minimization.Authority with {RevokedAtUtc=now}},
            photoSource,photoBefore,"revoked authority");
        DenyPhoto(minimization with {Basis=minimization.Basis with {Hold=C06PrivacyHold.Active}},
            photoSource,photoBefore,"active hold");
        DenyPhoto(minimization with {Basis=minimization.Basis with {Retention=C06PrivacyRetention.Indefinite}},
            photoSource,photoBefore,"indefinite retention");
        DenyPhoto(minimization with {Basis=minimization.Basis with
            {Retention=C06PrivacyRetention.RetainUntil,RetainUntilUtc=now.AddHours(1)}},
            photoSource,photoBefore,"unelapsed retention");
        DenyPhoto(minimization with {Basis=minimization.Basis with {Retention=C06PrivacyRetention.Unknown}},
            photoSource,photoBefore,"unknown retention");
        DenyPhoto(minimization with {Plan=minimization.Plan with {ProtectedRecordsExcluded=false}},
            photoSource,photoBefore,"unprotected mandatory records");
        DenyPhoto(minimization with {Target=minimization.Target! with {ProtectedRecordsExcluded=false}},
            photoSource,photoBefore,"unprotected target");
        DenyPhoto(Build("rectify","profile",C06PrivacyReviewOutcome.FurtherReview),photoSource,photoBefore,"cross effect");
        DenyPhoto(Build("erase","identity",C06PrivacyReviewOutcome.FurtherReview),photoSource,photoBefore,"cross category");
        foreach(var wrongSource in new[]{
            photoSource with {Scope=photoSource.Scope with {Tenant=otherTenant}},
            photoSource with {Scope=photoSource.Scope with {Subject=otherSubject}},
            photoSource with {Scope=photoSource.Scope with {RequestId=Guid.NewGuid()}},
            photoSource with {Plan=Ref()},photoSource with {Target=Ref()},photoSource with {Handler=Ref()},
            photoSource with {PlanApprovalEvidenceId=Guid.NewGuid()},
            photoSource with {TargetVerificationEvidenceId=Guid.NewGuid()},
            photoSource with {PhotoRemovalEvidenceId=Guid.Empty},
            photoSource with {PhotoRemovalEvidenceId=photoSource.PlanApprovalEvidenceId},
            photoSource with {PhotoRemovalEvidenceId=photoSource.TargetVerificationEvidenceId},
            photoSource with {CurrentVerified=false},photoSource with {VerifiedAtUtc=now.AddSeconds(-1)},
            photoSource with {VerifiedAtUtc=now.ToOffset(TimeSpan.FromHours(1))}
        })DenyPhoto(minimization,wrongSource,photoBefore,"substituted source");
        foreach(var wrongPhoto in new[]{
            photoBefore with {Scope=photoBefore.Scope with {Tenant=otherTenant}},
            photoBefore with {Scope=photoBefore.Scope with {Subject=otherSubject}},
            photoBefore with {UpdatedAtUtc=photoBefore.UpdatedAtUtc.AddTicks(10)},
            photoBefore with {CommitmentKeyVersion=5},
            photoBefore with {ProtectedProfileCommitment=new string('C',64)},
            photoBefore with {PhotoCommitment=new string('D',64)}
        })DenyPhoto(minimization,photoSource,wrongPhoto,"changed locked snapshot");
        foreach(var invalidPhoto in new[]{
            photoBefore with {PhotoState=0,PhotoCommitment=null},
            photoBefore with {PhotoState=1},photoBefore with {PhotoCommitment=null},
            photoBefore with {CommitmentKeyVersion=0},
            photoBefore with {ProtectedProfileCommitment=new string('0',64)},
            photoBefore with {PhotoCommitment=new string('b',64)},
            photoBefore with {PhotoCommitment=photoBefore.ProtectedProfileCommitment},
            photoBefore with {UpdatedAtUtc=now}
        })DenyPhoto(minimization,photoSource with {ApprovedBefore=invalidPhoto},invalidPhoto,"invalid or no-op approved snapshot");
        foreach(var wrongAfter in new[]{
            photoBefore,photoMutation.After with {PhotoCommitment=photoBefore.PhotoCommitment},
            photoMutation.After with {ProtectedProfileCommitment=new string('C',64)},
            photoMutation.After with {CommitmentKeyVersion=5},
            photoMutation.After with {UpdatedAtUtc=now.AddTicks(10)},
            photoMutation.After with {Scope=photoBefore.Scope with {Subject=otherSubject}}
        })check(!C06ProfilePhotoMinimizationPolicy.MatchesApplied(minimization,photoSource,photoBefore,
            photoMutation,wrongAfter),"photo minimization rejects partial or substituted readback");
        check(!C06ProfilePhotoMinimizationPolicy.MatchesApplied(minimization,photoSource,photoBefore,
            photoMutation with {After=photoBefore},photoMutation.After),"photo minimization rejects substituted mutation");
        check(!photoSource.ToString().Contains(photoIntent.Scope.RequestId.ToString(),StringComparison.OrdinalIgnoreCase)&&
            !photoBefore.ToString().Contains(photoBefore.ProtectedProfileCommitment,StringComparison.Ordinal)&&
            !photoMutation.ToString().Contains(photoBefore.PhotoCommitment!,StringComparison.Ordinal),
            "photo minimization redacts references and commitments");

        // Synthetic byte vectors calculated independently using Python hmac.
        static Guid PhotoVectorId(int n)=>Guid.Parse("00000000-0000-0000-0000-"+n.ToString("x12",System.Globalization.CultureInfo.InvariantCulture));
        var vectorScope=photoIntent.Scope with {Tenant=TenantId.From(PhotoVectorId(1)),
            Subject=TenantActorId.From(PhotoVectorId(2)),RequestId=PhotoVectorId(3)};
        var vectorTime=new DateTimeOffset(2026,1,1,0,0,0,TimeSpan.Zero);
        byte[] photoKey=Enumerable.Range(1,32).Select(n=>(byte)n).ToArray();
        byte[] photoIntentKey=Enumerable.Range(33,32).Select(n=>(byte)n).ToArray();
        byte[] photoEnvelope=Enumerable.Range(0,29).Select(n=>(byte)n).ToArray();
        byte[] photoVector=[9,8,7,6];
        var vectorSnapshot=C06ProfilePhotoMinimizationCommitment.Snapshot(photoKey,4,vectorScope,vectorTime,2,photoEnvelope,photoVector)??
            throw new InvalidOperationException("Photo minimization vector denied.");
        check(vectorSnapshot.ProtectedProfileCommitment=="59BDF350475375D8228173200518C7A0D10208A7D725BFBDDE9DFA48595D2A50"&&
            vectorSnapshot.PhotoCommitment=="99B6BE065940BA325FBC1BBA47C2F70941D8296E1CFB20836B720A2A67CA7342",
            "photo minimization independent canonical content HMAC vectors");
        var vectorSource=new C06ProfilePhotoMinimizationSource(vectorScope,new(PhotoVectorId(4),2),new(PhotoVectorId(5),3),
            C06ProfilePhotoMinimizationPolicy.Handler,PhotoVectorId(6),PhotoVectorId(7),PhotoVectorId(8),
            vectorSnapshot,vectorTime.AddMinutes(1),true);
        var vectorMac=C06ProfilePhotoMinimizationCommitment.Source(photoKey,vectorSource)??
            throw new InvalidOperationException("Photo minimization source vector denied.");
        check(Convert.ToHexString(vectorMac)=="EBF4E8692EC8E219EF4B85C9E4EE4461F10D867DC81D44A7A4C0596A781F4E45",
            "photo minimization independent canonical source HMAC vector");
        check(C06ProfilePhotoMinimizationCommitment.MatchesSource(photoKey,vectorSource,vectorSnapshot,vectorMac),
            "photo minimization source authenticates exact current row");
        var vectorAfter=C06ProfilePhotoMinimizationCommitment.Snapshot(photoKey,4,vectorScope,vectorTime.AddMinutes(1),0,photoEnvelope,[]);
        check(vectorAfter is not null&&vectorAfter.ProtectedProfileCommitment==vectorSnapshot.ProtectedProfileCommitment&&
            vectorAfter.PhotoCommitment is null,"photo minimization unchanged profile HMAC across photo removal");
        foreach(var invalidSource in new[]{
            vectorSource with {Plan=new(PhotoVectorId(9),2)},vectorSource with {Target=new(PhotoVectorId(9),3)},
            vectorSource with {PhotoRemovalEvidenceId=PhotoVectorId(9)},vectorSource with {PlanApprovalEvidenceId=PhotoVectorId(9)},
            vectorSource with {TargetVerificationEvidenceId=PhotoVectorId(9)},vectorSource with {CurrentVerified=false}})
            check(!C06ProfilePhotoMinimizationCommitment.MatchesSource(photoKey,invalidSource,vectorSnapshot,vectorMac),
                "photo minimization substituted source MAC denied");
        var newPhoto=C06ProfilePhotoMinimizationCommitment.Snapshot(photoKey,4,vectorScope,vectorTime,2,photoEnvelope,[9,8,7,5]);
        check(!C06ProfilePhotoMinimizationCommitment.MatchesSource(photoKey,vectorSource,newPhoto,vectorMac),
            "photo minimization changed photo bytes denied");
        var changedEnvelope=(byte[])photoEnvelope.Clone();changedEnvelope[0]^=1;
        var newEnvelope=C06ProfilePhotoMinimizationCommitment.Snapshot(photoKey,4,vectorScope,vectorTime,2,changedEnvelope,photoVector);
        check(!C06ProfilePhotoMinimizationCommitment.MatchesSource(photoKey,vectorSource,newEnvelope,vectorMac),
            "photo minimization changed encrypted profile denied");
        foreach(var changedScope in new[]{vectorScope with {Tenant=otherTenant},vectorScope with {Subject=otherSubject},
            vectorScope with {RequestId=Guid.NewGuid()}})
            check(!C06ProfilePhotoMinimizationCommitment.MatchesSource(photoKey,vectorSource,
                C06ProfilePhotoMinimizationCommitment.Snapshot(photoKey,4,changedScope,vectorTime,2,photoEnvelope,photoVector),vectorMac),
                "photo minimization content HMAC bound to scope");
        check(!C06ProfilePhotoMinimizationCommitment.MatchesSource(photoIntentKey,vectorSource,vectorSnapshot,vectorMac)&&
            !C06ProfilePhotoMinimizationCommitment.MatchesSource(photoKey,vectorSource,vectorSnapshot,new byte[32]),
            "photo minimization wrong key or empty MAC denied");
        check(C06ProfilePhotoMinimizationCommitment.Snapshot(photoKey,4,vectorScope,vectorTime,0,photoEnvelope,photoVector) is null&&
            C06ProfilePhotoMinimizationCommitment.Snapshot(photoKey,4,vectorScope,vectorTime,2,photoEnvelope,[]) is null&&
            C06ProfilePhotoMinimizationCommitment.Snapshot(new byte[32],4,vectorScope,vectorTime,2,photoEnvelope,photoVector) is null,
            "photo minimization rejects invalid byte and key shape");
        var actualBefore=C06ProfilePhotoMinimizationCommitment.Snapshot(photoKey,4,photoIntent.Scope,
            photoBefore.UpdatedAtUtc,2,photoEnvelope,photoVector)??throw new InvalidOperationException("Photo intent vector denied.");
        var actualSource=photoSource with {ApprovedBefore=actualBefore};
        var actualMac=C06ProfilePhotoMinimizationCommitment.Source(photoKey,actualSource)??
            throw new InvalidOperationException("Photo intent source denied.");
        var prepMac=C06ProfilePhotoMinimizationCommitment.ConfirmationIntent(photoIntentKey,photoKey,
            minimization with {Proof=null},actualSource,actualBefore,actualMac);
        var confirmMac=C06ProfilePhotoMinimizationCommitment.ConfirmationIntent(photoIntentKey,photoKey,
            minimization,actualSource,actualBefore,actualMac);
        check(prepMac is {Length:32}&&confirmMac is {Length:32}&&CryptographicOperations.FixedTimeEquals(prepMac,confirmMac),
            "photo minimization intent stable before and after consumed MFA");
        check(C06ProfilePhotoMinimizationCommitment.ConfirmationIntent(photoKey,photoKey,minimization,actualSource,actualBefore,actualMac) is null&&
            C06ProfilePhotoMinimizationCommitment.ConfirmationIntent(photoIntentKey,photoKey,
                minimization with {Proof=minimization.Proof! with {SessionId=Guid.NewGuid()}},actualSource,actualBefore,actualMac) is null&&
            C06ProfilePhotoMinimizationCommitment.ConfirmationIntent(photoIntentKey,photoKey,
                minimization with {Basis=minimization.Basis with {Hold=C06PrivacyHold.Active}},actualSource,actualBefore,actualMac) is null,
            "photo minimization intent rejects reused key foreign MFA or active hold");
        var changedAuthority=C06ProfilePhotoMinimizationCommitment.ConfirmationIntent(photoIntentKey,photoKey,
            minimization with {Authority=minimization.Authority with {ApprovalEvidenceId=Guid.NewGuid()}},actualSource,actualBefore,actualMac);
        check(changedAuthority is null||!CryptographicOperations.FixedTimeEquals(prepMac!,changedAuthority),
            "photo minimization intent binds independent authority evidence");
        foreach(var sensitivePhoto in new byte[]?[]{photoKey,photoIntentKey,photoEnvelope,photoVector,changedEnvelope,
            vectorMac,actualMac,prepMac,confirmMac,changedAuthority})
            if(sensitivePhoto is not null)CryptographicOperations.ZeroMemory(sensitivePhoto);

        // Specific rectification handler: a generic positive resolution
        // decision is insufficient to overwrite any actual profile data.
        var correction=Build("rectify","profile",C06PrivacyReviewOutcome.FurtherReview);
        var correctionTarget=correction.Target??throw new InvalidOperationException("Missing rectification fixture target.");
        var correctionIntent=correction.Intent with {Handler=C06ProfileRectificationPolicy.Handler};
        correction=correction with {Intent=correctionIntent,
            Plan=correction.Plan with {Handler=C06ProfileRectificationPolicy.Handler},
            Target=correctionTarget with {Handler=C06ProfileRectificationPolicy.Handler},
            Proof=Proof(correctionIntent)};
        var before=new C06ProfileRectificationSnapshot(correctionIntent.Scope,now.AddMinutes(-10),
            "Nombre anterior","es-HN","America/Tegucigalpa",2,new string('A',64));
        var approved=new C06ProfileRectificationSource(correctionIntent.Scope,correctionIntent.Plan,
            correctionTarget.Version,C06ProfileRectificationPolicy.Handler,correction.Plan.ApprovalEvidenceId,
            correctionTarget.VerificationEvidenceId,Guid.NewGuid(),before,"Nombre corregido",now,true);
        check(C06ProfileRectificationPolicy.CanPrepare(correction with {Proof=null},approved,before),
            "rectification exact independently verified display name prepares");
        var mutation=C06ProfileRectificationPolicy.PlanAfterMfa(correction,approved,before)??
            throw new InvalidOperationException("Rectification fixture unexpectedly denied.");
        check(mutation.Before==before&&mutation.After==(before with
            {DisplayName="Nombre corregido",UpdatedAtUtc=now}),"rectification changes exactly display name and timestamp");
        check(C06ProfileRectificationPolicy.MatchesApplied(correction,approved,before,mutation,mutation.After),
            "rectification exact readback matches approved effect");
        var withoutPhoto=before with {PhotoState=0,PhotoCommitment=null,DisplayName=""};
        var initialName=C06ProfileRectificationPolicy.PlanAfterMfa(correction,
            approved with {ApprovedBefore=withoutPhoto},withoutPhoto);
        check(initialName is not null&&initialName.After.PhotoState==0&&initialName.After.PhotoCommitment is null,
            "rectification preserves legitimate absent photo and blank original name");

        foreach(var preferencePatch in new[]{
            new C06ProfileRectificationPreferencePatch(C06ProfileRectificationPreference.Language,"en"),
            new C06ProfileRectificationPreferencePatch(C06ProfileRectificationPreference.TimeZone,"UTC")})
        {
            var preferenceSource=approved with {ReplacementDisplayName="",PreferencePatch=preferencePatch};
            var preferenceExpected=preferencePatch.Field==C06ProfileRectificationPreference.Language?
                before with {Language=preferencePatch.Value,UpdatedAtUtc=now}:
                before with {TimeZone=preferencePatch.Value,UpdatedAtUtc=now};
            var preferenceMutation=C06ProfileRectificationPolicy.PlanAfterMfa(correction,preferenceSource,before);
            check(preferenceMutation?.After==preferenceExpected&&
                C06ProfileRectificationPolicy.CanPrepare(correction with {Proof=null},preferenceSource,before),
                "rectification preference exact independently approved field");
            check(C06ProfileRectificationPolicy.MatchesApplied(correction,preferenceSource,before,preferenceMutation,preferenceExpected),
                "rectification preference exact readback");
            check(!C06ProfileRectificationPolicy.MatchesApplied(correction,preferenceSource,before,preferenceMutation,
                preferenceExpected with {DisplayName="Unapproved"}),"rectification preference rejects extra field");
            check(C06ProfileRectificationPolicy.PlanAfterMfa(correction with {Proof=null},preferenceSource,before) is null,
                "rectification preference missing MFA denied");
            check(C06ProfileRectificationPolicy.PlanAfterMfa(correction,preferenceSource with {ReplacementDisplayName="Extra"},before) is null,
                "rectification preference mixed payload denied");
            check(C06ProfileRectificationPolicy.PlanAfterMfa(correction with {Basis=correction.Basis with {Hold=C06PrivacyHold.Active}},
                preferenceSource,before) is null,"rectification preference hold denied");
        }
        foreach(var invalidPreference in new[]{
            new C06ProfileRectificationPreferencePatch(C06ProfileRectificationPreference.Language,"fr"),
            new C06ProfileRectificationPreferencePatch(C06ProfileRectificationPreference.Language,before.Language),
            new C06ProfileRectificationPreferencePatch(C06ProfileRectificationPreference.TimeZone,"Invalid/Zone"),
            new C06ProfileRectificationPreferencePatch(C06ProfileRectificationPreference.TimeZone,before.TimeZone),
            new C06ProfileRectificationPreferencePatch((C06ProfileRectificationPreference)3,"en")})
            check(C06ProfileRectificationPolicy.PlanAfterMfa(correction,
                approved with {ReplacementDisplayName="",PreferencePatch=invalidPreference},before) is null,
                "rectification preference invalid field value or no-op denied");

        void DenyCorrection(C06LockedPrivacyResolutionEvidence? evidence,C06ProfileRectificationSource? source,
            C06ProfileRectificationSnapshot? row,string label)=>
            check(C06ProfileRectificationPolicy.PlanAfterMfa(evidence,source,row) is null,"rectification denies "+label);
        DenyCorrection(null,approved,before,"missing resolution evidence");
        DenyCorrection(correction,null,before,"missing approved source");
        DenyCorrection(correction,approved,null,"missing locked profile");
        DenyCorrection(correction with {Proof=null},approved,before,"missing consumed MFA");
        DenyCorrection(correction with {Proof=correction.Proof! with {SessionId=Guid.NewGuid()}},approved,before,
            "foreign MFA session");
        DenyCorrection(correction with {Authority=correction.Authority with {RevokedAtUtc=now}},approved,before,
            "revoked independent resolver");
        DenyCorrection(Build("access","profile",C06PrivacyReviewOutcome.FurtherReview),approved,before,"access is not rectification");
        DenyCorrection(Build("rectify","identity",C06PrivacyReviewOutcome.FurtherReview),approved,before,"identity is not profile");
        DenyCorrection(correction with {Basis=correction.Basis with {Hold=C06PrivacyHold.Active}},approved,before,
            "active hold requires a preservation handler");
        DenyCorrection(correction with {Basis=correction.Basis with {Retention=C06PrivacyRetention.Indefinite}},
            approved,before,"mandatory retention requires a preservation handler");
        DenyCorrection(correction with {Basis=correction.Basis with {Retention=C06PrivacyRetention.RetainUntil,
            RetainUntilUtc=now.AddHours(1)}},approved,before,"unelapsed retention");
        check(C06ProfileRectificationPolicy.PlanAfterMfa(correction with {Basis=correction.Basis with
            {Retention=C06PrivacyRetention.RetainUntil,RetainUntilUtc=now.AddHours(-1)}},approved,before) is not null,
            "rectification allows elapsed verified retention");

        foreach(var wrong in new[]{
            approved with {Scope=approved.Scope with {Tenant=otherTenant}},
            approved with {Scope=approved.Scope with {Subject=otherSubject}},
            approved with {Scope=approved.Scope with {RequestId=Guid.NewGuid()}},
            approved with {Plan=Ref()},approved with {Target=Ref()},approved with {Handler=Ref()},
            approved with {PlanApprovalEvidenceId=Guid.NewGuid()},
            approved with {TargetVerificationEvidenceId=Guid.NewGuid()},
            approved with {ReplacementEvidenceId=Guid.Empty},
            approved with {CurrentVerified=false},approved with {VerifiedAtUtc=now.AddSeconds(-1)},
            approved with {VerifiedAtUtc=now.ToOffset(TimeSpan.FromHours(1))}
        })DenyCorrection(correction,wrong,before,"substituted or stale source");

        foreach(var wrong in new[]{
            before with {Scope=before.Scope with {Tenant=otherTenant}},
            before with {Scope=before.Scope with {Subject=otherSubject}},
            before with {UpdatedAtUtc=before.UpdatedAtUtc.AddTicks(10)},
            before with {DisplayName="Otra versión"},before with {Language="en"},
            before with {TimeZone="UTC"},before with {PhotoCommitment=new string('B',64)}
        })DenyCorrection(correction,approved,wrong,"stale or substituted exact profile snapshot");

        foreach(var invalid in new[]{
            before with {PhotoState=1,PhotoCommitment=null},
            before with {PhotoState=2,PhotoCommitment=null},
            before with {PhotoCommitment=new string('0',64)},
            before with {PhotoState=0},
            before with {UpdatedAtUtc=now},
            before with {UpdatedAtUtc=before.UpdatedAtUtc.AddTicks(1)},
            before with {UpdatedAtUtc=before.UpdatedAtUtc.ToOffset(TimeSpan.FromHours(1))},
            before with {Language="invalid"},before with {TimeZone=""},
            before with {TimeZone="../bad"}
        })DenyCorrection(correction,approved with {ApprovedBefore=invalid},invalid,"invalid approved profile shape");

        foreach(var invalidName in new[]{"","A",new string('N',81)," Nombre válido","Nombre  válido",
            "Nombre\u202Ealterado","Nombre\ncontrol","A\u0301lvaro","<script>","\u0301\u0302",before.DisplayName})
            DenyCorrection(correction,approved with {ReplacementDisplayName=invalidName},before,
                "unsafe, noncanonical or no-op replacement");

        foreach(var wrongAfter in new[]{
            mutation.After with {DisplayName=before.DisplayName},
            mutation.After with {Language="en"},mutation.After with {TimeZone="UTC"},
            mutation.After with {PhotoCommitment=new string('B',64)},
            mutation.After with {PhotoState=0,PhotoCommitment=null},
            mutation.After with {UpdatedAtUtc=now.AddTicks(10)},
            mutation.After with {UpdatedAtUtc=now.ToOffset(TimeSpan.FromHours(1))},
            mutation.After with {Scope=before.Scope with {Subject=otherSubject}}
        })check(!C06ProfileRectificationPolicy.MatchesApplied(correction,approved,before,mutation,wrongAfter),
            "rectification denies partial or substituted readback");
        check(!C06ProfileRectificationPolicy.MatchesApplied(correction,approved,before,
            mutation with {Intent=mutation.Intent with {Plan=Ref()}},mutation.After),
            "rectification denies fabricated mutation");
        check(!C06ProfileRectificationPolicy.MatchesApplied(correction with {Proof=null},approved,before,mutation,mutation.After),
            "rectification cannot verify applied state without MFA");
        check(new[]{before.ToString(),approved.ToString(),mutation.ToString()}.All(s=>
            !s.Contains(before.DisplayName,StringComparison.Ordinal)&&!s.Contains(approved.ReplacementDisplayName,StringComparison.Ordinal)&&
            !s.Contains(correctionIntent.Scope.RequestId.ToString(),StringComparison.OrdinalIgnoreCase)),
            "rectification logs redact profile and identifiers");

        // C05's actual envelope format (test implementation independent of
        // the codec): AES-GCM, nonce/tag prefix and exact tenant/actor AAD.
        // The codec receives the operational delegates in the future writer.
        var profileCodecKey=RandomNumberGenerator.GetBytes(32);
        var codecPhoto=Enumerable.Repeat((byte)0x5A,64).ToArray();
        byte[] ProtectProfile(byte[] plain,string purpose)
        {
            var output=new byte[28+plain.Length];
            RandomNumberGenerator.Fill(output.AsSpan(0,12));
            using var aes=new AesGcm(profileCodecKey,16);
            aes.Encrypt(output.AsSpan(0,12),plain,output.AsSpan(28),output.AsSpan(12,16),
                System.Text.Encoding.UTF8.GetBytes("C05/operational/v1/"+purpose));
            return output;
        }
        byte[] UnprotectProfile(byte[] encrypted,string purpose)
        {
            var plain=new byte[encrypted.Length-28];
            try
            {
                using var aes=new AesGcm(profileCodecKey,16);
                aes.Decrypt(encrypted.AsSpan(0,12),encrypted.AsSpan(28),encrypted.AsSpan(12,16),plain,
                    System.Text.Encoding.UTF8.GetBytes("C05/operational/v1/"+purpose));
                return plain;
            }
            catch{CryptographicOperations.ZeroMemory(plain);throw;}
        }
        var codecScope=correctionIntent.Scope;
        string CodecPurpose(C06PrivacyReviewScope scope)=>"scoped-profile:"+
            Convert.ToHexString(scope.Tenant.Value.ToByteArray(true))+Convert.ToHexString(scope.Subject.Value.ToByteArray(true));
        byte[] SealProfileJson(string json)
        {
            var bytes=System.Text.Encoding.UTF8.GetBytes(json);
            try{return ProtectProfile(bytes,CodecPurpose(codecScope));}
            finally{CryptographicOperations.ZeroMemory(bytes);}
        }
        var oldProfileEnvelope=SealProfileJson("""{"DisplayName":"Nombre anterior","Language":"es-HN","TimeZone":"America/Tegucigalpa"}""");
        try
        {
            var decodedBefore=C06ProfileRectificationProfileCodec.Decode(codecScope,before.UpdatedAtUtc,oldProfileEnvelope,2,codecPhoto,UnprotectProfile)??
                throw new InvalidOperationException("Synthetic prior profile denied.");
            check(decodedBefore.DisplayName==before.DisplayName&&decodedBefore.Language==before.Language&&decodedBefore.TimeZone==before.TimeZone&&
                decodedBefore.PhotoCommitment==Convert.ToHexString(SHA256.HashData(codecPhoto)),"rectification codec authentic prior C05 envelope");
            var exactSource=approved with {ApprovedBefore=decodedBefore};
            var exactMutation=C06ProfileRectificationPolicy.PlanAfterMfa(correction,exactSource,decodedBefore)!;
            var rewritten=C06ProfileRectificationProfileCodec.EncodeAfterMfa(correction,exactSource,decodedBefore,exactMutation,
                codecPhoto,ProtectProfile,UnprotectProfile)??throw new InvalidOperationException("Synthetic rewrite denied.");
            try
            {
                var decodedAfter=C06ProfileRectificationProfileCodec.Decode(codecScope,now,rewritten,2,codecPhoto,UnprotectProfile);
                check(decodedAfter==exactMutation.After&&!oldProfileEnvelope.SequenceEqual(rewritten),
                    "rectification codec changes only approved name and version");
                check(C06ProfileRectificationProfileCodec.EncodeAfterMfa(correction with {Proof=null},exactSource,decodedBefore,exactMutation,
                    codecPhoto,ProtectProfile,UnprotectProfile) is null,"rectification codec refuses missing MFA");
                check(C06ProfileRectificationProfileCodec.EncodeAfterMfa(correction,exactSource,decodedBefore,
                    exactMutation with {After=exactMutation.After with {Language="en"}},codecPhoto,ProtectProfile,UnprotectProfile) is null,
                    "rectification codec refuses substituted language");
                var alteredPhoto=(byte[])codecPhoto.Clone();alteredPhoto[0]^=1;
                check(C06ProfileRectificationProfileCodec.EncodeAfterMfa(correction,exactSource,decodedBefore,exactMutation,
                    alteredPhoto,ProtectProfile,UnprotectProfile) is null,"rectification codec refuses changed photo");
                check(C06ProfileRectificationProfileCodec.Decode(codecScope with {Tenant=otherTenant},now,rewritten,2,codecPhoto,UnprotectProfile) is null,
                    "rectification codec foreign tenant denied");
                check(C06ProfileRectificationProfileCodec.Decode(codecScope with {Subject=otherSubject},now,rewritten,2,codecPhoto,UnprotectProfile) is null,
                    "rectification codec foreign subject denied");
                var tampered=(byte[])rewritten.Clone();tampered[15]^=1;
                check(C06ProfileRectificationProfileCodec.Decode(codecScope,now,tampered,2,codecPhoto,UnprotectProfile) is null,
                    "rectification codec tampered ciphertext denied");
                check(C06ProfileRectificationProfileCodec.Decode(codecScope,now,rewritten,0,codecPhoto,UnprotectProfile) is null,
                    "rectification codec absent photo cannot retain bytes");
                check(C06ProfileRectificationProfileCodec.Decode(codecScope,now,rewritten,2,Array.Empty<byte>(),UnprotectProfile) is null,
                    "rectification codec present photo requires bytes");
            }
            finally{CryptographicOperations.ZeroMemory(rewritten);}
            foreach(var malformed in new[]{
                """{"DisplayName":"Anterior","Language":"es-HN","TimeZone":"UTC","Extra":"private"}""",
                """{"DisplayName":"Anterior","DisplayName":"Otro","Language":"es-HN","TimeZone":"UTC"}""",
                """{"displayName":"Anterior","Language":"es-HN","TimeZone":"UTC"}""",
                """{"DisplayName":"Anterior","Language":"es-HN"}""",
                """{"DisplayName":null,"Language":"es-HN","TimeZone":"UTC"}""",
                """{"DisplayName":"Anterior","Language":"invalid","TimeZone":"UTC"}""",
                """{"DisplayName":"Anterior","Language":"es-HN","TimeZone":"Invalid/Zone"}""",
                """["Anterior","es-HN","UTC"]"""
            })
            {
                var malformedEnvelope=SealProfileJson(malformed);
                try{check(C06ProfileRectificationProfileCodec.Decode(codecScope,now,malformedEnvelope,2,codecPhoto,UnprotectProfile) is null,
                    "rectification codec refuses unknown or malformed private schema");}
                finally{CryptographicOperations.ZeroMemory(malformedEnvelope);}
            }
        }
        finally
        {
            foreach(var bytes in new[]{profileCodecKey,codecPhoto,oldProfileEnvelope})CryptographicOperations.ZeroMemory(bytes);
        }


        // Independent Python struct/HMAC vectors: fixed synthetic binary
        // envelopes only. These prove the canonical bytes, not decryption.
        Guid BindingId(byte n)=>new(Enumerable.Repeat(n,16).ToArray(),bigEndian:true);
        var bindingScope=new C06PrivacyReviewScope(TenantId.From(BindingId(0x11)),
            TenantActorId.From(BindingId(0x22)),BindingId(0x33),"rectify","profile");
        var binding=new C06ProfileRectificationBinding(bindingScope,new(BindingId(0x44),7),
            new(BindingId(0x55),3),C06ProfileRectificationPolicy.Handler,BindingId(0x66),BindingId(0x77),
            BindingId(0x88),new DateTimeOffset(2026,12,2,12,0,0,TimeSpan.Zero),2);
        var bindingKey=Enumerable.Repeat((byte)0xab,32).ToArray();
        var secondKey=Enumerable.Repeat((byte)0xac,32).ToArray();
        var oldEnvelope=Enumerable.Repeat((byte)0x91,64).ToArray();
        var photoBytes=Enumerable.Repeat((byte)0x92,96).ToArray();
        var replacementEnvelope=Enumerable.Repeat((byte)0x93,48).ToArray();
        var mac=C06ProfileRectificationCommitment.Compute(bindingKey,binding,oldEnvelope,photoBytes,replacementEnvelope)??
            throw new InvalidOperationException("Rectification commitment vector denied.");
        var noPhotoMac=C06ProfileRectificationCommitment.Compute(bindingKey,binding with {PhotoState=0},
            oldEnvelope,Array.Empty<byte>(),replacementEnvelope)??
            throw new InvalidOperationException("Rectification empty photo vector denied.");
        try
        {
            check(Convert.ToHexString(mac)=="978D07AB80FD50F1CD8213C46A9FE8ADAC0C5D7E3B6ADA6D8F19963D9BE1AB5C",
                "rectification source canonical HMAC vector");
            check(Convert.ToHexString(noPhotoMac)=="C0F67641C228FDD43B3CBF9059E7F3C7B895A8152BE8536069B378E0419C8586",
                "rectification source canonical absent-photo HMAC vector");
            bool Match(C06ProfileRectificationBinding? value,byte[] profile,byte[] photo,byte[] replacement,
                byte[]? key=null,byte[]? digest=null)=>C06ProfileRectificationCommitment.Matches(key??bindingKey,value,
                    profile,photo,replacement,digest??mac);
            check(Match(binding with {},oldEnvelope,photoBytes,replacementEnvelope),"rectification source exact commitment");
            foreach(var altered in new[]{
                binding with {Scope=binding.Scope with {Tenant=otherTenant}},
                binding with {Scope=binding.Scope with {Subject=otherSubject}},
                binding with {Scope=binding.Scope with {RequestId=Guid.NewGuid()}},
                binding with {Plan=binding.Plan with {Revision=8}},
                binding with {Target=binding.Target with {Id=Guid.NewGuid()}},
                binding with {PlanApprovalEvidenceId=Guid.NewGuid()},
                binding with {TargetVerificationEvidenceId=Guid.NewGuid()},
                binding with {ReplacementEvidenceId=Guid.NewGuid()},
                binding with {ProfileUpdatedAtUtc=binding.ProfileUpdatedAtUtc.AddTicks(10)}
            })check(!Match(altered,oldEnvelope,photoBytes,replacementEnvelope),"rectification source metadata tamper");
            foreach(var invalidBinding in new[]{
                binding with {Scope=binding.Scope with {Right="access"}},
                binding with {Scope=binding.Scope with {Category="identity"}},
                binding with {Handler=Ref()},binding with {Plan=binding.Plan with {Revision=0}},
                binding with {ReplacementEvidenceId=Guid.Empty},binding with {PhotoState=1},
                binding with {ProfileUpdatedAtUtc=binding.ProfileUpdatedAtUtc.AddTicks(1)},
                binding with {ProfileUpdatedAtUtc=binding.ProfileUpdatedAtUtc.ToOffset(TimeSpan.FromHours(1))}
            })check(!Match(invalidBinding,oldEnvelope,photoBytes,replacementEnvelope),"rectification source invalid binding shape");
            byte[] Alter(byte[] value){var copy=(byte[])value.Clone();copy[0]^=1;return copy;}
            check(!Match(binding,Alter(oldEnvelope),photoBytes,replacementEnvelope),"rectification source exact prior ciphertext");
            check(!Match(binding,oldEnvelope,Alter(photoBytes),replacementEnvelope),"rectification source exact photo bytes");
            check(!Match(binding,oldEnvelope,photoBytes,Alter(replacementEnvelope)),"rectification source exact replacement ciphertext");
            check(!Match(binding,oldEnvelope,photoBytes,replacementEnvelope,key:secondKey),"rectification source dedicated key");
            check(!Match(binding,oldEnvelope,photoBytes,replacementEnvelope,digest:Alter(mac)),"rectification source tampered commitment");
            check(!Match(binding,oldEnvelope,photoBytes,replacementEnvelope,digest:new byte[32]),"rectification source rejects empty commitment");
            check(!Match(binding,oldEnvelope,photoBytes,replacementEnvelope,digest:new byte[31]),"rectification source rejects malformed commitment");
            check(!Match(binding,new byte[28],photoBytes,replacementEnvelope),"rectification source rejects short prior envelope");
            check(!Match(binding,new byte[2049],photoBytes,replacementEnvelope),"rectification source rejects oversized prior envelope");
            check(!Match(binding,oldEnvelope,photoBytes,new byte[28]),"rectification source rejects short replacement");
            check(!Match(binding,oldEnvelope,photoBytes,new byte[1025]),"rectification source rejects oversized replacement");
            check(!Match(binding,oldEnvelope,Array.Empty<byte>(),replacementEnvelope),"rectification source photo state requires bytes");
            check(!Match(binding with {PhotoState=0},oldEnvelope,photoBytes,replacementEnvelope),"rectification source absent photo forbids bytes");
            check(!Match(binding,oldEnvelope,new byte[24577],replacementEnvelope),"rectification source rejects oversized photo");
            check(!Match(null,oldEnvelope,photoBytes,replacementEnvelope),"rectification source rejects absent binding");
            bool deniedKey=false;
            try{_ = C06ProfileRectificationCommitment.Compute(new byte[32],binding,oldEnvelope,photoBytes,replacementEnvelope);}
            catch(InvalidOperationException){deniedKey=true;}
            check(deniedKey,"rectification source rejects zero key");
            check(!binding.ToString().Contains(binding.Scope.RequestId.ToString(),StringComparison.OrdinalIgnoreCase),
                "rectification binding logging redacts references");

            // Independent Python AES-GCM vector, synthetic key/name only.
            var sealedVector=Convert.FromHexString("01000102030405060708090A0B4F97B7745F4CEF4736627ACCAFBA7A63C94A5F6BABE3B6F9B7ECDBB60FFF3385B43927E1F1B97E1BD80BAB31A462BA6A29837C3642BEBC0CC4A7A99511329769036748BFEAAB131102926BEEAB4B9FAB08299E98C735CC1ED98CB73C60B9D1AB7C6A48FE336060FA03229649E27B253AFCBFAC1A9EB295B2338624D1A526AD217AA094F00A40BCD09C6CB956BE57C25D001EB219F17B024F396A8940985D710DEBF33EAB44A4A93AEBD62035F88B66290697FF793A9F80C1044616ECC13ED199BB2C10DD12B3D0AEB971AD855B371DFD92BB6A351053BDBA7AEAC698788BC8B10486D961FC75C5DED08AB4111751D1AF5D982CC56D01A8619A2B9A1CF95F0655BA7C579EC7AF58B82C3890A7B4F8DAF6");
            check(C06ProfileRectificationReplacementEnvelope.Open(secondKey,4,binding,sealedVector)?.Value=="Nombre corregido",
                "rectification replacement independent AES-GCM vector");
            var sealedName=C06ProfileRectificationReplacementEnvelope.Seal(secondKey,4,binding,"Nombre corregido")??
                throw new InvalidOperationException("Synthetic replacement encryption denied.");
            var secondSeal=C06ProfileRectificationReplacementEnvelope.Seal(secondKey,4,binding,"Nombre corregido")??
                throw new InvalidOperationException("Synthetic replacement encryption denied.");
            try
            {
                check(sealedName.Length==285&&secondSeal.Length==285&&!sealedName.SequenceEqual(secondSeal),
                    "rectification replacement fixed size and random nonce");
                check(C06ProfileRectificationReplacementEnvelope.Open(secondKey,4,binding,sealedName)?.Value=="Nombre corregido",
                    "rectification replacement authenticated roundtrip");
                check(C06ProfileRectificationReplacementEnvelope.Open(secondKey,5,binding,sealedName) is null,
                    "rectification replacement wrong key version");
                check(C06ProfileRectificationReplacementEnvelope.Open(bindingKey,4,binding,sealedName) is null,
                    "rectification replacement wrong encryption key");
                foreach(var offset in new[]{0,1,12,13,28,29,284})
                {
                    var changed=(byte[])sealedName.Clone();changed[offset]^=1;
                    check(C06ProfileRectificationReplacementEnvelope.Open(secondKey,4,binding,changed) is null,
                        "rectification replacement altered envelope denied");
                }
                foreach(var changed in new[]{
                    binding with {Scope=binding.Scope with {Tenant=otherTenant}},
                    binding with {Scope=binding.Scope with {Subject=otherSubject}},
                    binding with {Scope=binding.Scope with {RequestId=Guid.NewGuid()}},
                    binding with {Plan=binding.Plan with {Revision=8}},
                    binding with {Target=binding.Target with {Revision=4}},
                    binding with {Handler=Ref()},
                    binding with {PlanApprovalEvidenceId=Guid.NewGuid()},
                    binding with {TargetVerificationEvidenceId=Guid.NewGuid()},
                    binding with {ReplacementEvidenceId=Guid.NewGuid()},
                    binding with {PhotoState=0},
                    binding with {ProfileUpdatedAtUtc=binding.ProfileUpdatedAtUtc.AddTicks(10)}
                })check(C06ProfileRectificationReplacementEnvelope.Open(secondKey,4,changed,sealedName) is null,
                    "rectification replacement foreign or stale AAD denied");
                foreach(var invalid in new[]{"","A"," Nombre","Nombre  corregido","<script>","A\u0301lvaro","Nombre\u202Ealterado",new string('A',81)})
                    check(C06ProfileRectificationReplacementEnvelope.Seal(secondKey,4,binding,invalid) is null,
                        "rectification replacement noncanonical name denied");
                check(C06ProfileRectificationReplacementEnvelope.Open(secondKey,4,binding,sealedName[..^1]) is null,
                    "rectification replacement truncated envelope denied");
                check(C06ProfileRectificationReplacementEnvelope.Open(new byte[32],4,binding,sealedName) is null,
                    "rectification replacement zero key denied");
                check(C06ProfileRectificationReplacementEnvelope.Seal(secondKey,0,binding,"Nombre corregido") is null,
                    "rectification replacement zero key version denied");
                check(C06ProfileRectificationReplacementEnvelope.Open(secondKey,4,null,sealedName) is null,
                    "rectification replacement missing binding denied");
                check(C06ProfileRectificationReplacementEnvelope.Open(secondKey,4,binding,sealedName)?.ToString()=="PrivateDisplayName[redacted]",
                    "rectification replacement name diagnostic redacted");
                // Commitment and ciphertext are both indispensable.
                var sealedCommitment=C06ProfileRectificationCommitment.Compute(bindingKey,binding,oldEnvelope,photoBytes,sealedName)!;
                try
                {
                    check(C06ProfileRectificationCommitment.Matches(bindingKey,binding,oldEnvelope,photoBytes,sealedName,sealedCommitment),
                        "rectification replacement exact sealed payload committed");
                    check(!C06ProfileRectificationCommitment.Matches(bindingKey,binding,oldEnvelope,photoBytes,secondSeal,sealedCommitment),
                        "rectification replacement new nonce cannot replace approved envelope");
                }
                finally{CryptographicOperations.ZeroMemory(sealedCommitment);}
            }
            finally
            {
                foreach(var data in new[]{sealedVector,sealedName,secondSeal})CryptographicOperations.ZeroMemory(data);
            }

            // Opening is independently gated by the existing authorization
            // and exact source. Synthetic domain evidence, no DB write.
            var authorizedBinding=new C06ProfileRectificationBinding(correctionIntent.Scope,correctionIntent.Plan,
                correctionTarget.Version,C06ProfileRectificationPolicy.Handler,approved.PlanApprovalEvidenceId,
                approved.TargetVerificationEvidenceId,approved.ReplacementEvidenceId,before.UpdatedAtUtc,before.PhotoState);
            var authorizedEnvelope=C06ProfileRectificationReplacementEnvelope.Seal(secondKey,4,authorizedBinding,approved.ReplacementDisplayName)??
                throw new InvalidOperationException("Synthetic authorized replacement encryption denied.");
            try
            {
                bool Opens(C06LockedPrivacyResolutionEvidence? e,C06ProfileRectificationBinding b,bool afterMfa,DateTimeOffset checkedAt)=>
                    C06ProfileRectificationReplacementEnvelope.OpenAuthorized(e,b,checkedAt,afterMfa,4,secondKey,authorizedEnvelope)?.Value==
                        approved.ReplacementDisplayName;
                check(Opens(correction with {Proof=null},authorizedBinding,false,now),"rectification replacement authorized preparation");
                check(Opens(correction,authorizedBinding,true,now),"rectification replacement authorized consumed MFA");
                check(!Opens(correction with {Proof=null},authorizedBinding,true,now),"rectification replacement missing consumed MFA denied");
                check(!Opens(correction,authorizedBinding,false,now),"rectification replacement proof cannot impersonate preparation");
                check(!Opens(null,authorizedBinding,true,now),"rectification replacement missing live authorization denied");
                check(!Opens(correction with {Authority=correction.Authority with {RevokedAtUtc=now}},authorizedBinding,true,now),
                    "rectification replacement revoked resolver denied");
                check(!Opens(correction with {Proof=correction.Proof! with {SessionId=Guid.NewGuid()}},authorizedBinding,true,now),
                    "rectification replacement foreign MFA denied");
                check(!Opens(correction with {Basis=correction.Basis with {Hold=C06PrivacyHold.Active}},authorizedBinding,true,now),
                    "rectification replacement hold denies overwrite preparation");
                check(!Opens(correction with {Basis=correction.Basis with {Retention=C06PrivacyRetention.Indefinite}},authorizedBinding,true,now),
                    "rectification replacement retention denies overwrite preparation");
                check(!Opens(correction,authorizedBinding, true,now.AddTicks(10)),"rectification replacement stale checked time denied");
                check(!Opens(correction,authorizedBinding with {Plan=Ref()},true,now),"rectification replacement substituted live plan denied");
                check(!Opens(correction,authorizedBinding with {PlanApprovalEvidenceId=Guid.NewGuid()},true,now),
                    "rectification replacement substituted live approval denied");

                foreach(var preferencePatch in new[]{
                    new C06ProfileRectificationPreferencePatch(C06ProfileRectificationPreference.Language,"en"),
                    new C06ProfileRectificationPreferencePatch(C06ProfileRectificationPreference.TimeZone,"UTC")})
                {
                    var preferenceEnvelope=C06ProfileRectificationReplacementEnvelope.SealPreference(secondKey,4,authorizedBinding,preferencePatch)
                        ??throw new InvalidOperationException("Synthetic preference sealing denied.");
                    try
                    {
                        check(preferenceEnvelope.Length==285&&preferenceEnvelope[0]==2&&
                            C06ProfileRectificationReplacementEnvelope.OpenAuthorized(correction,authorizedBinding,now,true,4,secondKey,preferenceEnvelope)
                                ?.PreferencePatch==preferencePatch,"rectification preference v2 authorized roundtrip");
                        check(C06ProfileRectificationReplacementEnvelope.Open(secondKey,4,authorizedBinding,preferenceEnvelope) is null,
                            "rectification preference cannot impersonate v1 name");
                        check(C06ProfileRectificationReplacementEnvelope.OpenAuthorized(correction with {Proof=null},authorizedBinding,now,true,4,secondKey,preferenceEnvelope) is null,
                            "rectification preference envelope missing MFA denied");
                        check(C06ProfileRectificationReplacementEnvelope.OpenAuthorized(correction,authorizedBinding with {ReplacementEvidenceId=Guid.NewGuid()},now,true,4,secondKey,preferenceEnvelope) is null,
                            "rectification preference envelope foreign binding denied");
                        check(C06ProfileRectificationReplacementEnvelope.OpenAuthorized(correction,authorizedBinding,now,true,5,secondKey,preferenceEnvelope) is null,
                            "rectification preference envelope wrong key version denied");
                        foreach(var offset in new[]{0,1,13,29,284})
                        {
                            var alteredPreference=(byte[])preferenceEnvelope.Clone();alteredPreference[offset]^=1;
                            try{check(C06ProfileRectificationReplacementEnvelope.OpenAuthorized(correction,authorizedBinding,now,true,4,secondKey,alteredPreference) is null,
                                "rectification preference envelope tamper denied");}
                            finally{CryptographicOperations.ZeroMemory(alteredPreference);}
                        }
                    }
                    finally{CryptographicOperations.ZeroMemory(preferenceEnvelope);}
                }

                var intentKey=RandomNumberGenerator.GetBytes(32);
                var sourceMac=RandomNumberGenerator.GetBytes(32);
                byte[]? prepIntent=null;byte[]? confirmedIntent=null;
                try
                {
                    byte[]? Intent(C06LockedPrivacyResolutionEvidence e,C06ProfileRectificationBinding b,long cv,long rv,byte[] mac)=>
                        C06ProfileRectificationCommitment.ConfirmationIntent(intentKey,e,b,cv,rv,mac);
                    prepIntent=Intent(correction with {Proof=null},authorizedBinding,1,4,sourceMac);
                    confirmedIntent=Intent(correction,authorizedBinding,1,4,sourceMac);
                    check(prepIntent is {Length:32}&&confirmedIntent is {Length:32}&&
                        CryptographicOperations.FixedTimeEquals(prepIntent,confirmedIntent),
                        "rectification confirmation exact intent stable before and after MFA");
                    void Different(C06LockedPrivacyResolutionEvidence e,C06ProfileRectificationBinding b,long cv,long rv,byte[] mac,string label)
                    {
                        var actual=Intent(e,b,cv,rv,mac);
                        try{check(actual is null||!CryptographicOperations.FixedTimeEquals(actual,prepIntent!),label);}
                        finally{if(actual is not null)CryptographicOperations.ZeroMemory(actual);}
                    }
                    Different(correction,authorizedBinding,2,4,sourceMac,"rectification confirmation commitment key version bound");
                    Different(correction,authorizedBinding,1,5,sourceMac,"rectification confirmation replacement key version bound");
                    var otherMac=(byte[])sourceMac.Clone();otherMac[0]^=1;
                    Different(correction,authorizedBinding,1,4,otherMac,"rectification confirmation source MAC bound");
                    Different(correction,authorizedBinding with {ReplacementEvidenceId=Guid.NewGuid()},1,4,sourceMac,
                        "rectification confirmation replacement reference bound");
                    Different(correction,authorizedBinding with {ProfileUpdatedAtUtc=authorizedBinding.ProfileUpdatedAtUtc.AddTicks(-10)},1,4,sourceMac,
                        "rectification confirmation prior profile version bound");
                    Different(correction with {Authority=correction.Authority with {ApprovalEvidenceId=Guid.NewGuid()}},authorizedBinding,1,4,sourceMac,
                        "rectification confirmation authority approval bound");
                    Different(correction with {Recipient=correction.Recipient with {VerificationEvidenceId=Guid.NewGuid()}},authorizedBinding,1,4,sourceMac,
                        "rectification confirmation recipient verification bound");
                    check(Intent(correction with {Proof=correction.Proof! with {SessionId=Guid.NewGuid()}},authorizedBinding,1,4,sourceMac) is null,
                        "rectification confirmation foreign proof denied");
                    check(Intent(correction with {Basis=correction.Basis with {Hold=C06PrivacyHold.Active}},authorizedBinding,1,4,sourceMac) is null,
                        "rectification confirmation active hold denied");
                    check(Intent(correction,authorizedBinding,0,4,sourceMac) is null,
                        "rectification confirmation invalid version denied");
                    check(C06ProfileRectificationCommitment.ConfirmationIntent(new byte[32],correction,authorizedBinding,1,4,sourceMac) is null,
                        "rectification confirmation zero key denied");
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(intentKey);CryptographicOperations.ZeroMemory(sourceMac);
                    if(prepIntent is not null)CryptographicOperations.ZeroMemory(prepIntent);
                    if(confirmedIntent is not null)CryptographicOperations.ZeroMemory(confirmedIntent);
                }

            }
            finally{CryptographicOperations.ZeroMemory(authorizedEnvelope);}


        }
        finally
        {
            foreach(var data in new[]{bindingKey,secondKey,oldEnvelope,photoBytes,replacementEnvelope,mac,noPhotoMac})
                CryptographicOperations.ZeroMemory(data);
        }


    }
}
