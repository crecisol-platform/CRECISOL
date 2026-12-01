using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;

namespace Crecisol.Infrastructure.Identity;

// Laboratory writer: independent HTTP opt-in is separate from this gate.
// No normative permission. Test-only SQL principals; production runtime
// receives no privileges.
public sealed partial class MySqlOperationalIdentityFlow
{
    private sealed record OwnerCeilingSelection(C06OwnerAdminBinding Binding,C06CeilingAdminCommand Command,
        long ExpectedRevision,Guid Branch,Guid Resource,Guid RecipientMembership,long RecipientMembershipRevision,
        long RecipientAccountRevision,bool MayAssign,bool MayRevoke,DateTimeOffset? Until,Guid Root,
        Guid Source,long SourceRevision,Guid PriorIssue,string? Challenge,string? Code)
    {
        public override string ToString()=>"OwnerCeilingSelection[redacted]";
    }
    private static OwnerCeilingSelection? ParseOwnerCeiling(OperationalIdentityRequest r,TenantId tenant)
    {
        if(r.Operation is not ("owner/ceilings/prepare" or "owner/ceilings/confirm"))return null;
        var confirm=r.Operation=="owner/ceilings/confirm";
        string[] names=["authorityId","approvalReference","authorityRevision","entitlementRevision","command",
            "expectedRevision","branchId","resourceId","membershipId","membershipRevision","accountRevision",
            "mayAssign","mayRevoke","expiresAtUtc","rootApprovalReference","sourceGrantId","sourceRevision","priorIssueEventId"];
        if(r.Fields.Count!=names.Length+(confirm?2:0)||
           names.Any(n=>!r.Fields.TryGetValue(n,out var value)||value is null||value.Length is <1 or >64))return null;
        string F(string name)=>r.Fields[name];
        static bool Key(string value,out Guid id)=>Guid.TryParseExact(value,"D",out id)&&id!=Guid.Empty;
        static long Revision(string value)=>long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&
            n>=0&&value==n.ToString(CultureInfo.InvariantCulture)?n:-1;
        if(!Key(F("authorityId"),out var authority)||!Key(F("approvalReference"),out var approval)||
           !Key(F("branchId"),out var branch)||!Key(F("resourceId"),out var resource)||!Key(F("membershipId"),out var member)||
           Revision(F("authorityRevision"))!=1||Revision(F("entitlementRevision"))<=0||
           Revision(F("membershipRevision"))<=0||Revision(F("accountRevision"))<=0||
           F("mayAssign") is not ("true" or "false")||F("mayRevoke") is not ("true" or "false"))return null;
        var assign=F("mayAssign")=="true";var revoke=F("mayRevoke")=="true";
        var command=F("command") switch
        {
            "issue"=>C06CeilingAdminCommand.Issue,"revoke"=>C06CeilingAdminCommand.Revoke,_=>(C06CeilingAdminCommand)0
        };
        var expected=Revision(F("expectedRevision"));var sourceRevision=Revision(F("sourceRevision"));
        if(!Enum.IsDefined(command)||expected!=(command==C06CeilingAdminCommand.Issue?0:1))return null;
        Guid root=Guid.Empty,source=Guid.Empty,prior=Guid.Empty;
        DateTimeOffset? until=null;
        if(command==C06CeilingAdminCommand.Issue)
        {
            if((!assign&&!revoke)||!Key(F("rootApprovalReference"),out root)||!Key(F("sourceGrantId"),out source)||
               sourceRevision<=0||F("priorIssueEventId")!="none"||
               !DateTimeOffset.TryParseExact(F("expiresAtUtc"),"O",CultureInfo.InvariantCulture,DateTimeStyles.None,out var expiry)||
               expiry.Offset!=TimeSpan.Zero||expiry.Ticks%10!=0)return null;
            until=expiry;
        }
        else if(assign||revoke||F("expiresAtUtc")!="none"||F("rootApprovalReference")!="none"||
                F("sourceGrantId")!="none"||sourceRevision!=0||!Key(F("priorIssueEventId"),out prior))return null;
        if(confirm&&(!r.Fields.TryGetValue("challenge",out var challenge)||challenge is not {Length:64}||
           !challenge.All(Uri.IsHexDigit)||!r.Fields.TryGetValue("code",out var code)||code is not {Length:6}||
           !code.All(char.IsAsciiDigit)))return null;
        return new(new(tenant,authority,1,approval,Revision(F("entitlementRevision"))),command,expected,
            branch,resource,member,Revision(F("membershipRevision")),Revision(F("accountRevision")),assign,revoke,until,
            root,source,sourceRevision,prior,confirm?F("challenge").ToUpperInvariant():null,confirm?F("code"):null);
    }

    private static C06DelegationCeiling? OwnerCeilingRow(Dictionary<string,object>? row,C06DelegationScope scope,
        TenantActorId actor,Guid membership)
    {
        if(row is null)return null;
        return new(scope,actor,membership,Number(row,"revision"),Number(row,"may_assign")==1,Number(row,"may_revoke")==1,
            Utc(row,"valid_from_utc"),Utc(row,"valid_until_utc"),DbNullableUtc(row,"revoked_at_utc"));
    }

    private byte[] OwnerCeilingBinding(C06LockedCeilingAdminEvidence e,Guid priorIssue,byte[] resourceOwner,
        string host,Dictionary<string,object> sessionFactor)
    {
        using var stream=new MemoryStream();using var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        var i=e.Intent;var c=e.Context;var id=c.Identity;var a=c.Authority;var ent=c.Entitlement;
        void G(Guid value)=>writer.Write(value.ToByteArray(true));
        void Ceiling(C06DelegationCeiling? value)
        {
            writer.Write(value is not null);
            if(value is null)return;
            writer.Write(value.Revision);writer.Write(value.MayAssign);writer.Write(value.MayRevoke);
            writer.Write(value.FromUtc.UtcTicks);writer.Write(value.UntilUtc.UtcTicks);
            writer.Write(value.RevokedAtUtc?.UtcTicks??0);
        }
        writer.Write("CRECISOL/C06/owner-ceiling/confirmation/v1");
        writer.Write(host);G(id.TenantId.Value);G(id.ActorId.Value);G(id.MembershipId);G(c.SessionId);
        writer.Write(id.SessionRevision);writer.Write(id.AccountRevision);writer.Write(id.MembershipRevision);
        writer.Write(id.HostRevision);writer.Write(id.TenantCatalogRevision);
        writer.Write(Bytes(sessionFactor,"factor_id"));writer.Write(Number(sessionFactor,"factor_revision"));
        G(c.FactorId);writer.Write(c.FactorRevision);writer.Write(c.OwnerRole);
        G(a.AuthorityId);writer.Write(a.Revision);G(a.ApprovalReference);writer.Write((int)a.Actions);
        writer.Write(a.MayAssign);writer.Write(a.MayRevoke);writer.Write(a.FromUtc.UtcTicks);writer.Write(a.UntilUtc.UtcTicks);
        writer.Write(ent.Revision);writer.Write(ent.FromUtc.UtcTicks);writer.Write(ent.UntilUtc.UtcTicks);
        writer.Write(c.OwnerMembershipUntilUtc.UtcTicks);
        G(i.Scope.Branch.Value);G(i.Scope.Resource.Value);writer.Write(i.Scope.Action.Value);
        G(i.Recipient.Value);G(i.RecipientMembershipId);writer.Write(i.RecipientMembershipRevision);
        writer.Write(i.RecipientAccountRevision);writer.Write(e.Recipient.RoleCode);
        writer.Write(e.Recipient.FromUtc.UtcTicks);writer.Write(e.Recipient.UntilUtc.UtcTicks);
        writer.Write(e.Recipient.MembershipActive);writer.Write(e.Recipient.AccountActive);writer.Write(e.Recipient.MailboxVerified);
        writer.Write(e.BranchActive);writer.Write(e.ResourceActive);writer.Write(resourceOwner);
        writer.Write((int)i.Command);writer.Write(i.ExpectedRevision);writer.Write(i.MayAssign);writer.Write(i.MayRevoke);
        writer.Write(i.UntilUtc?.UtcTicks??0);writer.Write(i.ParentCeilingRevision);G(i.ParentRootApprovalReference);
        G(i.SourceGrantId);writer.Write(i.SourceGrantRevision);G(priorIssue);
        Ceiling(e.Existing);Ceiling(e.ParentCeiling);
        if(e.OwnerRead is { } own)
        {
            writer.Write(own.GrantScope);writer.Write(own.GrantRevision);writer.Write(own.GrantIssuedAtUtc.UtcTicks);
            writer.Write(own.GrantExpiresAtUtc?.UtcTicks??0);
        }
        writer.Flush();var data=stream.ToArray();
        try{return HMACSHA256.HashData(tokenKey,data);}
        finally{CryptographicOperations.ZeroMemory(data);if(stream.TryGetBuffer(out var buffer))CryptographicOperations.ZeroMemory(buffer.AsSpan());}
    }

    private static async Task<C06DelegationCeiling?> ReadOwnerCeilingTarget(Unit u,byte[] tenant,byte[] recipientId,
        byte[] branch,byte[] resource,C06DelegationScope scope,C06CeilingRecipient recipient)
    {
        var row=await u.One("""
            SELECT revision,may_assign,may_revoke,valid_from_utc,valid_until_utc,revoked_at_utc
            FROM c06_delegation_ceiling WHERE tenant_id=@t AND actor_membership_id=@m AND branch_id=@b
              AND resource_id=@r AND action_id='identity.private.read' FOR SHARE
            """,("t",tenant),("m",recipientId),("b",branch),("r",resource));
        return OwnerCeilingRow(row,scope,recipient.Actor,recipient.MembershipId);
    }

    private sealed record OwnerCeilingEvidence(C06LockedCeilingAdminEvidence Evidence,byte[] ResourceOwner,
        Dictionary<string,object> StepFactor)
    {
        public override string ToString()=>"OwnerCeilingEvidence[redacted]";
    }

    // Shared read-only, locked validation for discovery and mutation.
    // The mutation separately consumes operation-specific MFA and appends its event.
    private async Task<OwnerCeilingEvidence?> ReadOwnerCeilingEvidence(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> sessionFactor,int idle,OwnerCeilingSelection selected,CancellationToken ct)
    {
        if(!u.VerifiedActor||u.VerifiedHost is null)return null;
        var issuing=selected.Command==C06CeilingAdminCommand.Issue;
        var branch=selected.Branch.ToByteArray(true);var resource=selected.Resource.ToByteArray(true);
        var recipientId=selected.RecipientMembership.ToByteArray(true);
        var scope=new C06DelegationScope(DbTenant(tenant),DbBranch(branch),DbResource(resource),
            TenantRequiredAction.FromServerPolicy("identity.private.read"));
        var scoped=await u.One("""
            SELECT r.tenant_id,r.branch_id,r.resource_id,r.owner_account_id,r.resource_state,b.active AS branch_active
            FROM c05_identity_private_resource r JOIN c05_identity_branch b ON b.tenant_id=r.tenant_id AND b.branch_id=r.branch_id
            WHERE r.tenant_id=@t AND r.branch_id=@b AND r.resource_id=@r FOR SHARE
            """,("t",tenant),("b",branch),("r",resource));
        var target=await u.One("""
            SELECT m.tenant_id,m.membership_id,m.account_id,m.role_code,m.approval_revision,m.membership_state,
                   m.granted_at_utc,m.expires_at_utc,a.account_state,a.mailbox_verified_at_utc,a.security_revision
            FROM c05_identity_membership m JOIN c05_identity_account a ON a.account_id=m.account_id
            WHERE m.tenant_id=@t AND m.membership_id=@m FOR SHARE
            """,("t",tenant),("m",recipientId));
        if(scoped is null||target is null)return null;
        var targetAccount=Bytes(target,"account_id");var resourceOwner=Bytes(scoped,"owner_account_id");
        var recipient=new C06CeilingRecipient(DbTenant(Bytes(target,"tenant_id")),DbActor(targetAccount),
            DbId(Bytes(target,"membership_id")),Number(target,"approval_revision"),Number(target,"security_revision"),
            Text(target,"role_code"),Number(target,"membership_state")==1,Number(target,"account_state")==1,
            target["mailbox_verified_at_utc"] is not DBNull,DbNullableUtc(target,"granted_at_utc")??default,
            DbNullableUtc(target,"expires_at_utc")??default);
        var i=new C06CeilingAdminIntent(selected.Binding,selected.ExpectedRevision,selected.Command,scope,recipient.Actor,
            selected.RecipientMembership,selected.RecipientMembershipRevision,selected.RecipientAccountRevision,
            selected.MayAssign,selected.MayRevoke,selected.Until,issuing?1:0,selected.Root,selected.Source,selected.SourceRevision);
        var existing=await ReadOwnerCeilingTarget(u,tenant,recipientId,branch,resource,scope,recipient);
        // Terminal withdrawal must name the immutable exact issuance. Do not
        // demand that the withdrawn root or original grant remain live.
        if(!issuing)
        {
            var prior=await u.One("""
                SELECT ev.event_id FROM c06_owner_ceiling_event ev
                JOIN c06_owner_ceiling_confirmation p ON p.tenant_id=ev.tenant_id AND p.challenge_hmac=ev.challenge_hmac
                JOIN c06_delegation_ceiling c ON c.tenant_id=ev.tenant_id AND c.actor_membership_id=ev.recipient_membership_id
                  AND c.branch_id=ev.branch_id AND c.resource_id=ev.resource_id AND c.action_id=ev.action_id
                WHERE ev.tenant_id=@t AND ev.event_id=@prior AND ev.recipient_membership_id=@m
                  AND ev.branch_id=@b AND ev.resource_id=@r AND ev.action_id='identity.private.read'
                  AND ev.revision=1 AND p.command_code=1 AND p.recipient_account_id=@recipient
                  AND p.recipient_membership_id=ev.recipient_membership_id AND p.branch_id=ev.branch_id
                  AND p.resource_id=ev.resource_id AND p.action_id=ev.action_id
                  AND p.consumed_at_utc=ev.recorded_at_utc AND p.accepted_step>0
                  AND c.revision=1 AND c.revoked_at_utc IS NULL AND c.valid_from_utc=ev.recorded_at_utc
                  AND c.valid_until_utc=p.ceiling_until_utc AND c.may_assign=p.may_assign AND c.may_revoke=p.may_revoke
                LIMIT 2 FOR SHARE
                """,("t",tenant),("prior",selected.PriorIssue.ToByteArray(true)),("m",recipientId),
                ("b",branch),("r",resource),("recipient",targetAccount));
            if(prior is null)return null;
        }
        var stepFactor=await u.One("""
            SELECT * FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_kind=1
              AND factor_state=1 AND revoked_at_utc IS NULL FOR UPDATE
            """,("a",actor));
        if(stepFactor is null)return null;
        var clock=await u.One("SELECT UTC_TIMESTAMP(6) AS trusted_now_utc");if(clock is null)return null;
        var now=Utc(clock,"trusted_now_utc");
        var identity=ResolveC06TenantContextFromLockedRows(u.VerifiedHost,tenant,account,member,session,sessionFactor,idle,now);
        var authority=await u.OwnerAuthoritySources().ReadAuthorityAsync(identity,i.Binding,scope,ct);
        if(authority is null)return null;
        var context=new C06OwnerAdminContext(identity,Text(member,"role_code"),authority.OwnerMembershipUntilUtc,
            DbId(Bytes(session,"session_id")),DbId(Bytes(stepFactor,"factor_id")),Number(stepFactor,"factor_revision"),
            authority.Authority,authority.Entitlement,null,now);
        C06DelegationCeiling? parent=null;C06CaseAbacEvidence? ownRead=null;
        if(issuing)
        {
            var root=await u.OwnerAuthoritySources().ReadRootAsync(identity,scope,selected.Root,1,
                selected.Source,selected.SourceRevision,i.Binding.EntitlementRevision,ct);
            if(root is null)return null;
            parent=root.EffectiveCeiling;
            var own=await u.One("""
                SELECT grant_id,tenant_id,account_id,branch_id,resource_id,permission_code,scope_kind,grant_revision,
                       granted_at_utc,expires_at_utc,revoked_at_utc
                FROM c05_identity_resource_grant
                WHERE tenant_id=@t AND account_id=@a AND branch_id=@b AND permission_code='RESOURCE_READ'
                  AND revoked_at_utc IS NULL AND granted_at_utc<=@now AND expires_at_utc>@now
                  AND ((scope_kind=1 AND resource_id=@r) OR (scope_kind=2 AND resource_id IS NULL))
                LIMIT 2 FOR SHARE
                """,("t",tenant),("a",actor),("b",branch),("r",resource),("now",now.UtcDateTime));
            if(own is null||DbId(Bytes(own,"grant_id"))!=root.SourceGrantId||
               Number(own,"grant_revision")!=root.SourceRevision)return null;
            ownRead=new()
            {
                Identity=identity,ResourceTenant=scope.Tenant,ResourceBranch=scope.Branch,ResourceId=scope.Resource,
                ResourceOwner=DbActor(resourceOwner),SelectorBranch=scope.Branch,SelectorResource=scope.Resource,
                BranchActive=Number(scoped,"branch_active")==1,ResourceActive=Number(scoped,"resource_state")==1,
                RoleCode=context.OwnerRole,RequiredAction=scope.Action,GrantTenant=DbTenant(Bytes(own,"tenant_id")),
                GrantActor=DbActor(Bytes(own,"account_id")),GrantBranch=DbBranch(Bytes(own,"branch_id")),
                GrantResource=own["resource_id"] is DBNull?null:DbResource(Bytes(own,"resource_id")),
                GrantPermissionCode=Text(own,"permission_code"),GrantScope=checked((int)Number(own,"scope_kind")),
                GrantRevision=Number(own,"grant_revision"),GrantIssuedAtUtc=Utc(own,"granted_at_utc"),
                GrantExpiresAtUtc=DbNullableUtc(own,"expires_at_utc"),GrantRevokedAtUtc=DbNullableUtc(own,"revoked_at_utc"),
                Assignment=null,CheckedAtUtc=now
            };
        }
        var evidence=new C06LockedCeilingAdminEvidence(context,i,scope,Number(scoped,"branch_active")==1,
            Number(scoped,"resource_state")==1,recipient,existing,parent,ownRead,selected.Root,selected.Source);
        if(!C06OwnerAdministrationPolicy.CanPrepareCeiling(evidence))return null;
        return new(evidence,resourceOwner,stepFactor);
    }

    private async Task<OperationalIdentityResult> C06OwnerCeilingTransition(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> sessionFactor,int idle,OperationalIdentityRequest r,CancellationToken ct)
    {
        if(Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED")!="true"||
           !r.Host.EndsWith(".example.test",StringComparison.Ordinal)||!u.VerifiedActor||u.VerifiedHost is null||
           !await HasCurrentTerms(u,tenant,actor))return new(false);
        var selected=ParseOwnerCeiling(r,DbTenant(tenant));if(selected is null)return new(false);
        var loaded=await ReadOwnerCeilingEvidence(u,tenant,actor,account,member,session,sessionFactor,idle,selected,ct);
        if(loaded is null)return new(false);
        var evidence=loaded.Evidence;var context=evidence.Context;var identity=context.Identity;var now=context.NowUtc;
        var i=evidence.Intent;var scope=evidence.VerifiedScope;var recipient=evidence.Recipient;var existing=evidence.Existing;
        var issuing=selected.Command==C06CeilingAdminCommand.Issue;
        var branch=selected.Branch.ToByteArray(true);var resource=selected.Resource.ToByteArray(true);
        var recipientId=selected.RecipientMembership.ToByteArray(true);
        var targetAccount=recipient.Actor.Value.ToByteArray(true);
        var resourceOwner=loaded.ResourceOwner;var stepFactor=loaded.StepFactor;
        Task<C06DelegationCeiling?> LockTarget()=>ReadOwnerCeilingTarget(u,tenant,recipientId,branch,resource,scope,recipient);
        var binding=OwnerCeilingBinding(evidence,selected.PriorIssue,resourceOwner,r.Host,sessionFactor);
        var sessionId=Bytes(session,"session_id");var membership=Bytes(member,"membership_id");var factorId=Bytes(stepFactor,"factor_id");
        try
        {
            if(r.Operation=="owner/ceilings/prepare")
            {
                var pending=await u.One("""
                    SELECT COUNT(*) AS pending FROM c06_owner_ceiling_confirmation
                    WHERE tenant_id=@t AND session_id=@s AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6)
                    """,("t",tenant),("s",sessionId));
                if(pending is null||Number(pending,"pending")>=3)return new(false);
                var until=new[]{now.AddMinutes(5),context.Authority.UntilUtc,context.Entitlement.UntilUtc,
                    context.OwnerMembershipUntilUtc,Utc(session,"expires_at_utc"),i.UntilUtc??DateTimeOffset.MaxValue}.Min();
                if(until<=now)return new(false);
                var challenge=Token();var h=Digest("c06-owner-ceiling-challenge",challenge);
                object Optional(Guid value)=>value==Guid.Empty?DBNull.Value:value.ToByteArray(true);
                try
                {
                    if(await u.Run("""
                        INSERT INTO c06_owner_ceiling_confirmation
                        (tenant_id,challenge_hmac,owner_account_id,owner_membership_id,session_id,session_revision,account_revision,
                         membership_revision,factor_id,factor_revision,host_revision,catalog_revision,authority_id,approval_ref,
                         authority_revision,entitlement_revision,recipient_account_id,recipient_membership_id,recipient_account_revision,
                         recipient_membership_revision,branch_id,resource_id,action_id,command_code,expected_revision,prior_issue_event_id,
                         parent_revision,root_approval_ref,source_grant_id,source_revision,resource_owner_account_id,may_assign,may_revoke,
                         ceiling_until_utc,binding_hmac,issued_at_utc,expires_at_utc)
                        VALUES(@t,@h,@a,@m,@s,@sr,@ar,@mr,@f,@fr,@hr,@cr,@authority,@approval,@aur,@er,@recipient,@rm,@rar,@rmr,
                         @b,@r,'identity.private.read',@command,@expected,@prior,@parent,@root,@source,@sourceRevision,@resourceOwner,
                         @assign,@revoke,@ceilingUntil,@binding,@now,@until)
                        """,("t",tenant),("h",h),("a",actor),("m",membership),("s",sessionId),
                        ("sr",identity.SessionRevision),("ar",identity.AccountRevision),("mr",identity.MembershipRevision),
                        ("f",factorId),("fr",context.FactorRevision),("hr",identity.HostRevision),("cr",identity.TenantCatalogRevision),
                        ("authority",i.Binding.AuthorityId.ToByteArray(true)),("approval",i.Binding.ApprovalReference.ToByteArray(true)),
                        ("aur",i.Binding.AuthorityRevision),("er",i.Binding.EntitlementRevision),("recipient",targetAccount),("rm",recipientId),
                        ("rar",recipient.AccountRevision),("rmr",recipient.MembershipRevision),("b",branch),("r",resource),
                        ("command",(int)i.Command),("expected",i.ExpectedRevision),("prior",Optional(selected.PriorIssue)),
                        ("parent",i.ParentCeilingRevision),("root",Optional(i.ParentRootApprovalReference)),("source",Optional(i.SourceGrantId)),
                        ("sourceRevision",i.SourceGrantRevision),("resourceOwner",issuing?(object)resourceOwner:DBNull.Value),
                        ("assign",i.MayAssign),("revoke",i.MayRevoke),("ceilingUntil",i.UntilUtc is { } expiry?(object)expiry.UtcDateTime:DBNull.Value),
                        ("binding",binding),("now",now.UtcDateTime),("until",until.UtcDateTime))!=1)
                        throw new InvalidOperationException("Owner ceiling preparation not appended.");
                    return new(true,new C06OwnerAdminPreparation(challenge,until));
                }
                finally{CryptographicOperations.ZeroMemory(h);}
            }
            var hash=Digest("c06-owner-ceiling-challenge",selected.Challenge!);
            try
            {
                var proof=await u.One("""
                    SELECT binding_hmac FROM c06_owner_ceiling_confirmation
                    WHERE tenant_id=@t AND challenge_hmac=@h AND owner_account_id=@a AND owner_membership_id=@m
                      AND session_id=@s AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6) FOR UPDATE
                    """,("t",tenant),("h",hash),("a",actor),("m",membership),("s",sessionId));
                if(proof is null||!CryptographicOperations.FixedTimeEquals(Bytes(proof,"binding_hmac"),binding))return new(false);
                if(!await Reserve(tenant,"stepup:"+Hex(actor),8,ct)||!await AcceptTotp(u,actor,stepFactor,selected.Code!,activate:false))return new(false);
                var accepted=await u.One("""
                    SELECT last_accepted_step FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_id=@f
                      AND factor_revision=@revision FOR UPDATE
                    """,("a",actor),("f",factorId),("revision",context.FactorRevision));
                if(accepted is null||accepted["last_accepted_step"] is DBNull)
                    throw new InvalidOperationException("Owner ceiling factor step unavailable.");
                if(await u.Run("""
                    UPDATE c06_owner_ceiling_confirmation SET consumed_at_utc=@now,accepted_step=@step
                    WHERE tenant_id=@t AND challenge_hmac=@h AND owner_account_id=@a AND owner_membership_id=@m
                      AND session_id=@s AND consumed_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6)
                    """,("t",tenant),("h",hash),("a",actor),("m",membership),("s",sessionId),
                    ("now",now.UtcDateTime),("step",Number(accepted,"last_accepted_step")))!=1)
                    throw new InvalidOperationException("Owner ceiling proof changed.");
                var proved=context with {Proof=new(i,identity.TenantId,identity.ActorId,identity.MembershipId,context.SessionId,
                    identity.SessionRevision,identity.AccountRevision,identity.MembershipRevision,context.FactorId,
                    context.FactorRevision,identity.HostRevision,identity.TenantCatalogRevision,now)};
                var decision=C06OwnerAdministrationPolicy.DecideCeiling(evidence with {Context=proved});
                if(decision is null)throw new InvalidOperationException("Owner ceiling proof denied.");
                var eventId=Guid.NewGuid();
                // The definer trigger performs the exact raw ceiling CAS.
                // No direct DML on c06_delegation_ceiling is permitted here.
                if(await u.Run("""
                    INSERT INTO c06_owner_ceiling_event
                    (tenant_id,event_id,challenge_hmac,recipient_membership_id,branch_id,resource_id,action_id,revision,recorded_at_utc)
                    VALUES(@t,@event,@h,@m,@b,@r,'identity.private.read',@revision,@now)
                    """,("t",tenant),("event",eventId.ToByteArray(true)),("h",hash),("m",recipientId),("b",branch),("r",resource),
                    ("revision",decision.NextRevision),("now",now.UtcDateTime))!=1)
                    throw new InvalidOperationException("Owner ceiling event not appended.");
                var stored=await LockTarget();
                if(stored is null||stored.Scope!=scope||stored.Actor!=recipient.Actor||stored.ActorMembershipId!=recipient.MembershipId||
                   stored.Revision!=decision.NextRevision||
                   (issuing?(stored.FromUtc!=now||stored.UntilUtc!=i.UntilUtc||stored.MayAssign!=i.MayAssign||
                       stored.MayRevoke!=i.MayRevoke||stored.RevokedAtUtc is not null):
                       (existing is null||stored.FromUtc!=existing.FromUtc||stored.UntilUtc!=existing.UntilUtc||
                        stored.MayAssign!=existing.MayAssign||stored.MayRevoke!=existing.MayRevoke||stored.RevokedAtUtc!=now)))
                    throw new InvalidOperationException("Owner ceiling event receipt mismatch.");
                u.Subject=targetAccount;
                // The existing ExecuteCoreAsync appends audit and commits once
                // in the same identity transaction.
                return new(true,new C06OwnerCeilingReceipt(eventId,decision.NextRevision.ToString(CultureInfo.InvariantCulture),
                    issuing?"issued":"revoked"));
            }
            finally{CryptographicOperations.ZeroMemory(hash);}
        }
        finally{CryptographicOperations.ZeroMemory(binding);}
    }
}
