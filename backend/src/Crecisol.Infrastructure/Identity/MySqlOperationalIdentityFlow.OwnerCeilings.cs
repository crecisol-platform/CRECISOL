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

    // An authenticated, revision-bound cursor contains only the last
    // authorized scope. It never discloses a denied candidate or a count.
    private bool TryOwnerCeilingCursor(string cursor,string purpose,DateTimeOffset now,out byte[] last)
    {
        last=new byte[48];
        if(cursor=="start")return true;
        if(cursor.Length!=112)return false;
        byte[]? plain=null;
        try
        {
            var envelope=Convert.FromBase64String(cursor);
            if(envelope.Length!=84||Convert.ToBase64String(envelope)!=cursor)return false;
            plain=Unprotect(envelope,purpose);
            if(plain.Length!=56)return false;
            var expiry=System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(plain);
            if(expiry<=now.ToUnixTimeSeconds()||expiry>now.ToUnixTimeSeconds()+300)return false;
            plain.AsSpan(8,48).CopyTo(last);
            for(int i=0;i<48;i+=16)if(DbId(last.AsSpan(i,16).ToArray())==Guid.Empty)return false;
            return true;
        }
        catch(FormatException){return false;}
        catch(CryptographicException){return false;}
        finally{if(plain is not null)CryptographicOperations.ZeroMemory(plain);}
    }
    private string SealOwnerCeilingCursor(byte[] last,string purpose,DateTimeOffset now)
    {
        var plain=new byte[56];
        try
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(plain,now.ToUnixTimeSeconds()+300);
            last.CopyTo(plain,8);
            return Convert.ToBase64String(Protect(plain,purpose));
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    private async Task<OperationalIdentityResult> C06OwnerCeilingCatalogRead(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> factor,int idle,OperationalIdentityRequest request,CancellationToken ct)
    {
        if(Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED")!="true"||
           !request.Host.EndsWith(".example.test",StringComparison.Ordinal)||!u.VerifiedActor||u.VerifiedHost is null||
           Text(member,"role_code") is not ("OWNER" or "tenant-owner")||request.Fields.Count!=1||
           !request.Fields.TryGetValue("cursor",out var cursor)||cursor is null||
           !await HasCurrentTerms(u,tenant,actor))return new(false);
        var clock=await u.One("SELECT UTC_TIMESTAMP(6) AS trusted_now_utc");
        if(clock is null)return new(false);
        var now=Utc(clock,"trusted_now_utc");
        var ent=await u.One("""
            SELECT revision FROM c06_delegation_lab_entitlement WHERE tenant_id=@t AND enabled=1
              AND valid_from_utc<=@now AND valid_until_utc>@now FOR SHARE
            """,("t",tenant),("now",now.UtcDateTime));
        var totp=await u.One("""
            SELECT factor_id,factor_revision FROM c05_identity_mfa_factor WHERE account_id=@a AND factor_kind=1
              AND factor_state=1 AND revoked_at_utc IS NULL FOR SHARE
            """,("a",actor));
        if(ent is null||totp is null||Number(ent,"revision")<=0)return new(false);
        var er=Number(ent,"revision");var membership=Bytes(member,"membership_id");
        var identity=ResolveC06TenantContextFromLockedRows(u.VerifiedHost,tenant,account,member,session,factor,idle,now);
        var purpose=DelegationCursorPurpose(u,tenant,actor,account,member,session,factor,er)
            +":owner-ceiling/v1:"+Hex(Bytes(totp,"factor_id"))+":"+Number(totp,"factor_revision").ToString(CultureInfo.InvariantCulture);
        if(!TryOwnerCeilingCursor(cursor,purpose,now,out var last))return new(false);
        static byte[] ScanKey(Dictionary<string,object> row)
        {
            var key=new byte[48];Bytes(row,"branch_id").CopyTo(key,0);Bytes(row,"resource_id").CopyTo(key,16);
            Bytes(row,"membership_id").CopyTo(key,32);return key;
        }
        // Current scoped approvals are the entry point, not a tenant-wide
        // directory. Candidate rows are not returned without the exact
        // canonical locked writer check below. A ninth authorized row, not
        // raw scan cardinality, is the sole proof of continuation.
        Task<List<Dictionary<string,object>>> Candidates(byte[] after,bool first)=>u.All("""
            SELECT DISTINCT au.branch_id,au.resource_id,m.membership_id
            FROM c06_owner_admin_authority au
            JOIN c05_identity_private_resource x ON x.tenant_id=au.tenant_id AND x.branch_id=au.branch_id AND x.resource_id=au.resource_id
            JOIN c05_identity_branch b ON b.tenant_id=x.tenant_id AND b.branch_id=x.branch_id
            JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.account_id<>au.owner_account_id
            JOIN c05_identity_account a ON a.account_id=m.account_id
            LEFT JOIN c06_delegation_ceiling c ON c.tenant_id=au.tenant_id AND c.branch_id=au.branch_id
              AND c.resource_id=au.resource_id AND c.action_id=au.action_id AND c.actor_membership_id=m.membership_id
            WHERE au.tenant_id=@t AND au.owner_account_id=@a AND au.owner_membership_id=@m
              AND au.account_revision=@ar AND au.membership_revision=@mr AND au.entitlement_revision=@er
              AND au.revision=1 AND au.revoked_at_utc IS NULL AND au.recorded_at_utc<=@now
              AND au.valid_from_utc<=@now AND au.valid_until_utc>@now AND au.action_id='identity.private.read'
              AND (((au.action_mask & 4)=4 AND c.revision IS NULL AND b.active=1 AND x.resource_state=1
                  AND m.role_code IN('ADMIN','tenant-admin') AND m.membership_state=1 AND a.account_state=1
                  AND a.mailbox_verified_at_utc IS NOT NULL AND m.granted_at_utc<=@now AND m.expires_at_utc>@now
                  AND EXISTS(SELECT 1 FROM c06_owner_root_ceiling rt
                    WHERE rt.tenant_id=au.tenant_id AND rt.owner_account_id=au.owner_account_id
                      AND rt.owner_membership_id=au.owner_membership_id AND rt.branch_id=au.branch_id
                      AND rt.resource_id=au.resource_id AND rt.action_id=au.action_id AND rt.revision=1
                      AND rt.revoked_at_utc IS NULL AND rt.valid_from_utc<=@now AND rt.valid_until_utc>@now
                      AND rt.account_revision=au.account_revision AND rt.membership_revision=au.membership_revision
                      AND rt.entitlement_revision=au.entitlement_revision
                      AND ((rt.may_assign=1 AND au.may_assign=1) OR (rt.may_revoke=1 AND au.may_revoke=1))))
                OR ((au.action_mask & 8)=8 AND c.revision=1 AND c.revoked_at_utc IS NULL
                  AND EXISTS(SELECT 1 FROM c06_owner_ceiling_event ev
                    WHERE ev.tenant_id=c.tenant_id AND ev.recipient_membership_id=c.actor_membership_id
                      AND ev.branch_id=c.branch_id AND ev.resource_id=c.resource_id AND ev.action_id=c.action_id AND ev.revision=1)))
              AND (@first=1 OR (au.branch_id,au.resource_id,m.membership_id)>(@lb,@lr,@lm))
            ORDER BY au.branch_id,au.resource_id,m.membership_id LIMIT 9
            """,("t",tenant),("a",actor),("m",membership),("ar",identity.AccountRevision),
            ("mr",identity.MembershipRevision),("er",er),("now",now.UtcDateTime),("first",first?1:0),
            ("lb",after[..16]),("lr",after[16..32]),("lm",after[32..48]));

        async Task<OwnerCeilingSelection?> Choice(Dictionary<string,object> row)
        {
            var branch=Bytes(row,"branch_id");var resource=Bytes(row,"resource_id");var recipient=Bytes(row,"membership_id");
            var target=await u.One("""
                SELECT m.approval_revision,a.security_revision,c.revision
                FROM c05_identity_membership m JOIN c05_identity_account a ON a.account_id=m.account_id
                LEFT JOIN c06_delegation_ceiling c ON c.tenant_id=m.tenant_id AND c.actor_membership_id=m.membership_id
                  AND c.branch_id=@b AND c.resource_id=@r AND c.action_id='identity.private.read'
                WHERE m.tenant_id=@t AND m.membership_id=@recipient AND m.account_id<>@a FOR SHARE
                """,("t",tenant),("b",branch),("r",resource),("recipient",recipient),("a",actor));
            if(target is null)return null;
            bool issuing=target["revision"] is DBNull;
            if(!issuing&&Number(target,"revision")!=1)return null;
            var mask=issuing?4:8;
            // One exact live authority, selected deterministically. Never
            // merge flags across approvals. Full current evidence is checked
            // again by ReadOwnerCeilingEvidence, even on an apparently valid row.
            var source=await u.One("""
                SELECT au.authority_id,au.approval_ref,rt.root_approval_ref,rt.source_grant_id,rt.source_revision,
                       (au.may_assign AND rt.may_assign) AS can_assign,(au.may_revoke AND rt.may_revoke) AS can_revoke,
                       CAST(LEAST(au.valid_until_utc,e.valid_until_utc,rt.valid_until_utc,m.expires_at_utc,@ownerUntil,g.expires_at_utc) AS DATETIME(6)) AS max_until
                FROM c06_owner_admin_authority au
                JOIN c06_delegation_lab_entitlement e ON e.tenant_id=au.tenant_id AND e.revision=au.entitlement_revision
                JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=@recipient
                LEFT JOIN c06_owner_root_ceiling rt ON @mask=4 AND rt.tenant_id=au.tenant_id
                  AND rt.owner_membership_id=au.owner_membership_id AND rt.owner_account_id=au.owner_account_id
                  AND rt.branch_id=au.branch_id AND rt.resource_id=au.resource_id AND rt.action_id=au.action_id
                  AND rt.revision=1 AND rt.revoked_at_utc IS NULL AND rt.valid_from_utc<=@now AND rt.valid_until_utc>@now
                  AND rt.account_revision=au.account_revision AND rt.membership_revision=au.membership_revision
                  AND rt.entitlement_revision=au.entitlement_revision
                LEFT JOIN c05_identity_resource_grant g ON g.tenant_id=rt.tenant_id AND g.grant_id=rt.source_grant_id
                  AND g.grant_revision=rt.source_revision AND g.revoked_at_utc IS NULL AND g.expires_at_utc>@now
                WHERE au.tenant_id=@t AND au.owner_account_id=@a AND au.owner_membership_id=@m
                  AND au.account_revision=@ar AND au.membership_revision=@mr AND au.entitlement_revision=@er
                  AND au.revision=1 AND au.revoked_at_utc IS NULL AND au.recorded_at_utc<=@now
                  AND au.valid_from_utc<=@now AND au.valid_until_utc>@now AND (au.action_mask & @mask)=@mask
                  AND au.branch_id=@b AND au.resource_id=@r AND au.action_id='identity.private.read'
                  AND e.enabled=1 AND e.valid_from_utc<=au.valid_from_utc AND e.valid_until_utc>=au.valid_until_utc
                  AND au.valid_from_utc>=@ownerFrom AND au.valid_until_utc<=@ownerUntil
                  AND (@mask=8 OR (rt.root_approval_ref IS NOT NULL AND g.grant_id IS NOT NULL
                       AND ((au.may_assign=1 AND rt.may_assign=1) OR (au.may_revoke=1 AND rt.may_revoke=1))))
                ORDER BY au.valid_until_utc DESC,au.authority_id LIMIT 1 FOR SHARE
                """,("t",tenant),("a",actor),("m",membership),("ar",identity.AccountRevision),("mr",identity.MembershipRevision),
                ("er",er),("now",now.UtcDateTime),("mask",mask),("b",branch),("r",resource),("recipient",recipient),
                ("ownerFrom",Utc(member,"granted_at_utc").UtcDateTime),("ownerUntil",Utc(member,"expires_at_utc").UtcDateTime));
            if(source is null)return null;
            Guid root=Guid.Empty,grant=Guid.Empty,prior=Guid.Empty;
            long sourceRevision=0;bool assign=false,revoke=false;DateTimeOffset? until=null;
            if(issuing)
            {
                if(source["root_approval_ref"] is DBNull||source["source_grant_id"] is DBNull||source["max_until"] is DBNull)return null;
                root=DbId(Bytes(source,"root_approval_ref"));grant=DbId(Bytes(source,"source_grant_id"));
                sourceRevision=Number(source,"source_revision");
                assign=Number(source,"can_assign")==1;revoke=Number(source,"can_revoke")==1;
                until=Utc(source,"max_until");
                if(until<=now.AddSeconds(15))return null;
            }
            else
            {
                var eventRow=await u.One("""
                    SELECT ev.event_id FROM c06_owner_ceiling_event ev
                    WHERE ev.tenant_id=@t AND ev.recipient_membership_id=@m AND ev.branch_id=@b AND ev.resource_id=@r
                      AND ev.action_id='identity.private.read' AND ev.revision=1 LIMIT 2 FOR SHARE
                    """,("t",tenant),("m",recipient),("b",branch),("r",resource));
                if(eventRow is null)return null;
                prior=DbId(Bytes(eventRow,"event_id"));
            }
            var binding=new C06OwnerAdminBinding(identity.TenantId,DbId(Bytes(source,"authority_id")),1,
                DbId(Bytes(source,"approval_ref")),er);
            return new(binding,issuing?C06CeilingAdminCommand.Issue:C06CeilingAdminCommand.Revoke,
                issuing?0:1,DbId(branch),DbId(resource),DbId(recipient),Number(target,"approval_revision"),
                Number(target,"security_revision"),assign,revoke,until,root,grant,sourceRevision,prior,null,null);
        }

        var items=new List<C06OwnerCeilingChoice>(8);
        byte[]? lastAuthorized=null;bool first=cursor=="start";
        for(int batch=0;batch<8;batch++)
        {
            ct.ThrowIfCancellationRequested();
            var rows=await Candidates(last,first);first=false;
            foreach(var row in rows)
            {
                ct.ThrowIfCancellationRequested();
                last=ScanKey(row);
                var selected=await Choice(row);
                if(selected is null)continue;
                var loaded=await ReadOwnerCeilingEvidence(u,tenant,actor,account,member,session,factor,idle,selected,ct);
                if(loaded is null)continue;
                if(items.Count==8)
                    return new(true,new C06OwnerCeilingCatalog(items,SealOwnerCeilingCursor(lastAuthorized!,purpose,now)));
                items.Add(CeilingChoice(selected));
                lastAuthorized=last;
            }
            // A short raw batch proves the ordered candidate set is exhausted.
            // A full batch does not prove that a later authorized row is absent.
            if(rows.Count<9)return new(true,new C06OwnerCeilingCatalog(items,null));
        }
        // Match the delegation catalogue's fail-closed scan contract: never
        // publish a raw scan cursor, a partial page or a false end-of-list.
        return new(false);
    }
    private static C06OwnerCeilingChoice CeilingChoice(OwnerCeilingSelection s)
    {
        static string N(long value)=>value.ToString(CultureInfo.InvariantCulture);
        static string G(Guid value)=>value==Guid.Empty?"none":value.ToString("D");
        return new(s.Binding.AuthorityId,s.Binding.ApprovalReference,"1",N(s.Binding.EntitlementRevision),
            s.Command==C06CeilingAdminCommand.Issue?"issue":"revoke",N(s.ExpectedRevision),s.Branch,s.Resource,
            s.RecipientMembership,N(s.RecipientMembershipRevision),N(s.RecipientAccountRevision),
            s.MayAssign?"true":"false",s.MayRevoke?"true":"false",s.Until?.ToString("O",CultureInfo.InvariantCulture)??"none",
            G(s.Root),G(s.Source),N(s.SourceRevision),G(s.PriorIssue));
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
