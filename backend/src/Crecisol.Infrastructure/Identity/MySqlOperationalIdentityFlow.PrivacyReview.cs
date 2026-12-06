using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;
using Crecisol.Infrastructure.Authorization;

namespace Crecisol.Infrastructure.Identity;

// Laboratory review overlay; read-only inspection and exact MFA transition.
// The 029 metadata is supplied by the isolated, separately privileged
// fixture. Real policy/evidence approval and authority provisioning remain
// independent requirements; this code does not decide substantive legal rights.
public sealed partial class MySqlOperationalIdentityFlow
{
    private sealed record ReviewSelection(Guid RequestId,C06PrivacyReviewCommand Command,
        long ExpectedRevision,long PolicyRevision,long BasisRevision,long AuthorityRevision,
        C06PrivacyReviewOutcome Outcome,string? Challenge,string? Code)
    {
        public override string ToString()=>"ReviewSelection[redacted]";
    }

    private static ReviewSelection? ParseReview(OperationalIdentityRequest r)
    {
        var confirming=r.Operation=="privacy/review/confirm";
        string[] names=["requestId","command","expectedRevision","policyRevision","basisRevision","authorityRevision","outcome"];
        if(r.Fields.Count!=names.Length+(confirming?2:0)||
           names.Any(n=>!r.Fields.TryGetValue(n,out var v)||v is null||v.Length is <1 or >36)||
           !Guid.TryParseExact(r.Fields["requestId"],"D",out var requestId)||requestId==Guid.Empty||
           (confirming&&(!r.Fields.TryGetValue("challenge",out var challenge)||challenge is not {Length:64}||
            !challenge.All(Uri.IsHexDigit)||!r.Fields.TryGetValue("code",out var code)||code is not {Length:6}||
            !code.All(char.IsAsciiDigit))))return null;
        static long Revision(string s)=>long.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&
            n>=0&&s==n.ToString(CultureInfo.InvariantCulture)?n:-1;
        var revision=Revision(r.Fields["expectedRevision"]);
        var policy=Revision(r.Fields["policyRevision"]);var basis=Revision(r.Fields["basisRevision"]);
        var authority=Revision(r.Fields["authorityRevision"]);
        var command=r.Fields["command"] switch
        {
            "assess"=>C06PrivacyReviewCommand.Assess,"attest"=>C06PrivacyReviewCommand.Attest,_=>(C06PrivacyReviewCommand)0
        };
        var outcome=r.Fields["outcome"] switch
        {
            "needs-evidence"=>C06PrivacyReviewOutcome.NeedsEvidence,"deferred"=>C06PrivacyReviewOutcome.Deferred,
            "not-applicable"=>C06PrivacyReviewOutcome.NotApplicable,"further-review"=>C06PrivacyReviewOutcome.FurtherReview,
            _=>(C06PrivacyReviewOutcome)0
        };
        if(revision<0||revision==long.MaxValue||policy<=0||basis<=0||authority<=0||
           command==0||outcome==0)return null;
        return new(requestId,command,revision,policy,basis,authority,outcome,
            confirming?r.Fields["challenge"].ToUpperInvariant():null,confirming?r.Fields["code"]:null);
    }

    private static Guid ReviewRef(Dictionary<string,object> row,string name)=>
        row[name] is DBNull?Guid.Empty:DbId(Bytes(row,name));

    private async Task<C06PrivacyReviewerAuthority?> LoadReviewAuthority(Unit u,C06PrivacyReviewScope scope,byte[] actor)
    {
        var row=await u.One("""
            SELECT r.authority_id,r.revision,r.reviewer_membership_id,r.account_revision,r.membership_revision,
                   r.authority_ref,r.may_assess,r.may_attest,r.valid_from_utc,r.valid_until_utc,r.revoked_at_utc,
                   (m.account_id=r.reviewer_account_id AND m.membership_state=1 AND
                    m.approval_revision=r.membership_revision AND m.granted_at_utc<=UTC_TIMESTAMP(6) AND
                    m.expires_at_utc>UTC_TIMESTAMP(6) AND a.account_state=1 AND
                    a.security_revision=r.account_revision AND a.mailbox_verified_at_utc IS NOT NULL) AS active
            FROM c06_privacy_review_authority r
            JOIN c05_identity_membership m ON m.tenant_id=r.tenant_id AND m.membership_id=r.reviewer_membership_id
            JOIN c05_identity_account a ON a.account_id=r.reviewer_account_id
            WHERE r.tenant_id=@t AND r.request_id=@q AND r.reviewer_account_id=@a
            ORDER BY r.revision DESC LIMIT 1 FOR SHARE
            """,("t",scope.Tenant.Value.ToByteArray(true)),("q",scope.RequestId.ToByteArray(true)),("a",actor));
        return row is null?null:new(scope,DbActor(actor),ReviewRef(row,"reviewer_membership_id"),ReviewRef(row,"authority_id"),
            Number(row,"revision"),Number(row,"account_revision"),Number(row,"membership_revision"),
            ReviewRef(row,"authority_ref"),Number(row,"active")==1,Number(row,"may_assess")==1,
            Number(row,"may_attest")==1,Utc(row,"valid_from_utc"),Utc(row,"valid_until_utc"),DbNullableUtc(row,"revoked_at_utc"));
    }

    private byte[] ReviewBinding(byte[] intent,Dictionary<string,object> factor,Dictionary<string,object> stepFactor,
        C06LockedPrivacyReviewEvidence evidence)
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        writer.Write("CRECISOL/C06/privacy-review/confirmation/v1");writer.Write(intent);
        writer.Write(Bytes(factor,"factor_id"));writer.Write(Number(factor,"factor_revision"));
        writer.Write(Bytes(stepFactor,"factor_id"));writer.Write(Number(stepFactor,"factor_revision"));
        if(evidence.PreviousReviewerAuthority is { } prior)
        {
            writer.Write(true);writer.Write(prior.AuthorityId.ToByteArray(true));writer.Write(prior.Revision);
            writer.Write(prior.AccountRevision);writer.Write(prior.MembershipRevision);
        }
        else writer.Write(false);
        writer.Flush();
        var data=stream.ToArray();
        try{return HMACSHA256.HashData(tokenKey,data);}
        finally
        {
            CryptographicOperations.ZeroMemory(data);
            if(stream.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());
        }
    }

    private async Task<OperationalIdentityResult> C06ReviewTransition(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> factor,int idle,OperationalIdentityRequest r,CancellationToken ct)
    {
        if(Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED")!="true"||
           !r.Host.EndsWith(".example.test",StringComparison.Ordinal)||!u.VerifiedActor||u.VerifiedHost is null)
            return new(false);
        if(r.Operation=="privacy/review/catalog")
            return await C06ReviewCatalog(u,tenant,actor,account,member,session,factor,idle,r,ct);
        var inspecting=r.Operation=="privacy/review/inspect";
        ReviewSelection? selection=null;
        Guid requestId;
        if(inspecting)
        {
            if(r.Fields.Count!=1||!r.Fields.TryGetValue("requestId",out var requested)||
               !Guid.TryParseExact(requested,"D",out requestId)||requestId==Guid.Empty)return new(false);
        }
        else
        {
            if(r.Operation is not ("privacy/review/prepare" or "privacy/review/confirm"))return new(false);
            selection=ParseReview(r);
            if(selection is null)return new(false);
            requestId=selection.RequestId;
        }
        var request=requestId.ToByteArray(true);
        // Check reviewer authority in the same tenant before loading metadata.
        // All references come from the separately controlled store, not fields.
        // Do not fetch protected_detail, source records, or private references.
        var receipt=await u.One("""
            SELECT q.account_id,q.right_code,q.category_code,q.submitted_at_utc,q.identity_state
            FROM c06_privacy_request q
            WHERE q.tenant_id=@t AND q.request_id=@q AND q.account_id<>@a
              AND EXISTS(SELECT 1 FROM c06_privacy_review_authority au WHERE au.tenant_id=q.tenant_id
                AND au.request_id=q.request_id AND au.reviewer_account_id=@a
                AND au.reviewer_membership_id=@m AND au.revoked_at_utc IS NULL
                AND au.valid_from_utc<=UTC_TIMESTAMP(6) AND au.valid_until_utc>UTC_TIMESTAMP(6))
            LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request),("a",actor),("m",Bytes(member,"membership_id")));
        if(receipt is null)return new(false);
        var scope=new C06PrivacyReviewScope(DbTenant(tenant),DbActor(Bytes(receipt,"account_id")),requestId,
            Text(receipt,"right_code"),Text(receipt,"category_code"));
        var authority=await LoadReviewAuthority(u,scope,actor);
        if(authority is null||(selection is not null&&authority.Revision!=selection.AuthorityRevision)||
           !authority.Active||authority.RevokedAtUtc is not null)return new(false);

        var policyRow=await u.One("""
            SELECT policy_id,revision,approval_ref,purpose_rule_ref,legal_basis_rule_ref,retention_rule_ref,
                   valid_from_utc,valid_until_utc,withdrawn_at_utc
            FROM c06_privacy_review_policy WHERE tenant_id=@t AND right_code=@right AND category_code=@category
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,("t",tenant),("right",scope.Right),("category",scope.Category));
        var basisRow=await u.One("""
            SELECT basis_id,revision,policy_id,policy_revision,identity_ref,purpose_ref,legal_ref,retention_ref,
                   hold_ref,verification_ref,applicability,retention_state,retain_until_utc,hold_state,evaluated_at_utc
            FROM c06_privacy_review_basis WHERE tenant_id=@t AND request_id=@q
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,("t",tenant),("q",request));
        if(policyRow is null||basisRow is null||
           (selection is not null&&(Number(policyRow,"revision")!=selection.PolicyRevision||
           Number(basisRow,"revision")!=selection.BasisRevision)))return new(false);
        var policy=new C06PrivacyPolicyVersion(scope.Tenant,scope.Right,scope.Category,
            ReviewRef(policyRow,"policy_id"),Number(policyRow,"revision"),ReviewRef(policyRow,"approval_ref"),
            ReviewRef(policyRow,"purpose_rule_ref"),ReviewRef(policyRow,"legal_basis_rule_ref"),
            ReviewRef(policyRow,"retention_rule_ref"),Utc(policyRow,"valid_from_utc"),Utc(policyRow,"valid_until_utc"),
            policyRow["withdrawn_at_utc"] is DBNull);
        var basis=new C06PrivacyAssessmentBasis(scope,ReviewRef(basisRow,"basis_id"),Number(basisRow,"revision"),
            ReviewRef(basisRow,"policy_id"),Number(basisRow,"policy_revision"),ReviewRef(basisRow,"identity_ref"),
            ReviewRef(basisRow,"purpose_ref"),ReviewRef(basisRow,"legal_ref"),ReviewRef(basisRow,"retention_ref"),
            ReviewRef(basisRow,"hold_ref"),ReviewRef(basisRow,"verification_ref"),
            (C06PrivacyApplicability)Number(basisRow,"applicability"),(C06PrivacyRetention)Number(basisRow,"retention_state"),
            DbNullableUtc(basisRow,"retain_until_utc"),(C06PrivacyHold)Number(basisRow,"hold_state"),
            Utc(basisRow,"evaluated_at_utc"),true);
        var ledger=u.PrivacyReviewLedger();
        var previous=await ledger.ReadLatestAsync(scope,ct);
        if(selection is not null&&(previous?.Revision??0)!=selection.ExpectedRevision)return new(false);
        var command=selection?.Command??(previous is null||basis.Revision>previous.BasisRevision
            ?C06PrivacyReviewCommand.Assess:C06PrivacyReviewCommand.Attest);
        C06PrivacyReviewerAuthority? prior=null;
        if(previous is not null)
        {
            var provenance=await u.One("""
                SELECT event_id FROM c06_privacy_review_provenance
                WHERE tenant_id=@t AND request_id=@q AND event_revision=@revision AND event_id=@event FOR SHARE
                """,("t",tenant),("q",request),("revision",previous.Revision),("event",previous.EventId.ToByteArray(true)));
            if(provenance is null)return new(false);
            if(command==C06PrivacyReviewCommand.Attest)
                prior=await LoadReviewAuthority(u,scope,previous.Reviewer.Value.ToByteArray(true));
        }
        // Discovery never loads the additional encrypted TOTP seed. The
        // actual prepare/confirm path keeps the original factor lock.
        var stepFactor=inspecting?await u.One("""
            SELECT factor_id,factor_revision FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_kind=1
              AND factor_state=1 AND revoked_at_utc IS NULL FOR SHARE
            """,("a",actor)):await u.One("""
            SELECT * FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_kind=1
              AND factor_state=1 AND revoked_at_utc IS NULL FOR UPDATE
            """,("a",actor));
        var clock=await u.One("SELECT UTC_TIMESTAMP(6) AS trusted_now_utc");
        if(stepFactor is null||clock is null)return new(false);
        var now=Utc(clock,"trusted_now_utc");
        var identity=ResolveC06TenantContextFromLockedRows(u.VerifiedHost,tenant,account,member,session,factor,idle,now);
        var sessionId=Bytes(session,"session_id");var membership=Bytes(member,"membership_id");
        var factorId=Bytes(stepFactor,"factor_id");
        var intent=new C06PrivacyReviewIntent(scope,command,policy.PolicyId,policy.Revision,basis.BasisId,basis.Revision,
            authority.AuthorityId,authority.Revision,previous?.EventId??Guid.Empty,previous?.Revision??0,
            selection?.Outcome??C06PrivacyReviewOutcome.NeedsEvidence);
        var evidence=new C06LockedPrivacyReviewEvidence
        {
            Identity=identity,SessionId=DbId(sessionId),Intent=intent,Request=new(scope,Text(receipt,"identity_state")=="mfa-verified",
                Utc(receipt,"submitted_at_utc")),Policy=policy,Basis=basis,Authority=authority,Previous=previous,
            PreviousReviewerAuthority=prior,Proof=null,NowUtc=now
        };
        if(inspecting)
        {
            // Same domain and locked SQL validation as prepare; derive the
            // exact admissible outcome, never accept a browser legal finding.
            foreach(var outcome in Enum.GetValues<C06PrivacyReviewOutcome>())
            {
                var candidate=evidence with {Intent=intent with {Outcome=outcome}};
                if(await ledger.CanPrepareAsync(candidate,ct))
                    return new(true,new C06PrivacyReviewInspection(scope.RequestId,scope.Right,scope.Category,
                        evidence.Request.SubmittedAtUtc,command,intent.ExpectedRevision,policy.Revision,basis.Revision,
                        authority.Revision,outcome));
            }
            return new(false);
        }
        if(selection is null||!await ledger.CanPrepareAsync(evidence,ct))return new(false);
        var digest=MySqlC06PrivacyReviewLedger.Digest(evidence,DbId(sessionId),tokenKey);
        var binding=ReviewBinding(digest,factor,stepFactor,evidence);
        try
        {
            if(r.Operation=="privacy/review/prepare")
            {
                var count=await u.One("""
                    SELECT COUNT(*) AS pending FROM c06_privacy_review_confirmation WHERE tenant_id=@t AND session_id=@s
                      AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6)
                    """,("t",tenant),("s",sessionId));
                if(count is null||Number(count,"pending")>=3)return new(false);
                var until=new[]{now.AddMinutes(5),policy.UntilUtc,authority.UntilUtc,prior?.UntilUtc??DateTimeOffset.MaxValue,
                    Utc(member,"expires_at_utc"),Utc(session,"expires_at_utc")}.Min();
                if(until<=now)return new(false);
                var challenge=Token();var h=Digest("c06-privacy-review-challenge",challenge);
                try
                {
                    if(await u.Run("""
                        INSERT INTO c06_privacy_review_confirmation
                        (tenant_id,challenge_hmac,request_id,reviewer_account_id,reviewer_membership_id,session_id,
                         session_revision,account_revision,membership_revision,factor_id,factor_revision,intent_hmac,
                         binding_hmac,issued_at_utc,expires_at_utc)
                        VALUES(@t,@h,@q,@a,@m,@s,@sr,@ar,@mr,@f,@fr,@intent,@binding,@now,@until)
                        """,("t",tenant),("h",h),("q",request),("a",actor),("m",membership),("s",sessionId),
                        ("sr",identity.SessionRevision),("ar",identity.AccountRevision),("mr",identity.MembershipRevision),
                        ("f",factorId),("fr",Number(stepFactor,"factor_revision")),("intent",digest),("binding",binding),
                        ("now",now.UtcDateTime),("until",until.UtcDateTime))!=1)
                        throw new InvalidOperationException("Privacy review preparation not appended.");
                    return new(true,new C06PrivacyPreparation(challenge,until));
                }
                finally{CryptographicOperations.ZeroMemory(h);}
            }
            var hash=Digest("c06-privacy-review-challenge",selection.Challenge!);
            try
            {
                var confirmed=await u.One("""
                    SELECT intent_hmac,binding_hmac FROM c06_privacy_review_confirmation
                    WHERE tenant_id=@t AND request_id=@q AND reviewer_account_id=@a AND reviewer_membership_id=@m
                      AND session_id=@s AND challenge_hmac=@h AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6)
                    FOR UPDATE
                    """,("t",tenant),("q",request),("a",actor),("m",membership),("s",sessionId),("h",hash));
                if(confirmed is null||!CryptographicOperations.FixedTimeEquals(Bytes(confirmed,"intent_hmac"),digest)||
                   !CryptographicOperations.FixedTimeEquals(Bytes(confirmed,"binding_hmac"),binding))return new(false);
                if(!await Reserve(tenant,"stepup:"+Hex(actor),8,ct)||
                   !await AcceptTotp(u,actor,stepFactor,selection.Code!,activate:false))return new(false);
                var accepted=await u.One("""
                    SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f
                      AND factor_revision=@revision FOR UPDATE
                    """,("a",actor),("f",factorId),("revision",Number(stepFactor,"factor_revision")));
                if(accepted is null||accepted["last_accepted_step"] is DBNull)
                    throw new InvalidOperationException("Privacy review factor step unavailable.");
                if(await u.Run("""
                    UPDATE c06_privacy_review_confirmation SET consumed_at_utc=@now,accepted_step=@step
                    WHERE tenant_id=@t AND challenge_hmac=@h AND request_id=@q AND reviewer_account_id=@a
                      AND reviewer_membership_id=@m AND session_id=@s AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6)
                    """,("t",tenant),("h",hash),("q",request),("a",actor),("m",membership),("s",sessionId),
                    ("now",now.UtcDateTime),("step",Number(accepted,"last_accepted_step")))!=1)
                    throw new InvalidOperationException("Privacy review confirmation changed.");
                var proved=evidence with {Proof=new(intent,identity.TenantId,identity.ActorId,identity.MembershipId,
                    DbId(sessionId),identity.SessionRevision,identity.AccountRevision,identity.MembershipRevision,now)};
                var result=await ledger.AppendAsync(proved,DbId(sessionId),tokenKey,ct)
                    ??throw new InvalidOperationException("Privacy review evidence changed before append.");
                if(await u.Run("""
                    INSERT INTO c06_privacy_review_provenance
                    (tenant_id,request_id,event_revision,event_id,challenge_hmac)
                    VALUES(@t,@q,@revision,@event,@h)
                    """,("t",tenant),("q",request),("revision",result.Revision),("event",result.EventId.ToByteArray(true)),
                    ("h",hash))!=1)throw new InvalidOperationException("Privacy review provenance not appended.");
                // The existing ExecuteCoreAsync audit and commit are part of
                // the same transaction; every late failure rolls back proof.
                u.Subject=Bytes(receipt,"account_id");
                return new(true,new C06PrivacyReviewReceipt(result.Scope.RequestId,result.EventId,result.Revision,result.Outcome));
            }
            finally{CryptographicOperations.ZeroMemory(hash);}
        }
        finally{CryptographicOperations.ZeroMemory(digest);CryptographicOperations.ZeroMemory(binding);}
    }
}
