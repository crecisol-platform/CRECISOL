using System.Data;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Isolated metadata adapter for 036, not a current-session or MFA verifier.
/// Call only with a server-resolved scope, actor and membership and a trusted
/// database clock inside the same Serializable transaction as the operation.
/// A successful result is a ceiling, never permission to read private data.
/// Missing issuance or any inconsistent source is denied. The original owner
/// session is historical, not a new login or a standing authentication proof.
/// No API, writer, grant reader or runtime privilege is enabled by this class.
/// </summary>
internal sealed class MySqlC06SubordinateCeilingSources(MySqlConnection connection,MySqlTransaction transaction)
{
    private void RequireTransaction()
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable subordinate provenance transaction required.");
    }

    internal async Task<C06DelegationCeiling?> ReadAsync(C06DelegationScope scope,TenantActorId recipient,
        Guid membership,long expectedRevision,DateTimeOffset now,CancellationToken ct)
    {
        RequireTransaction();
        if(scope is not {Tenant:not null,Branch:not null,Resource:not null,Action:not null}||
           scope.Action.Value!="identity.private.read"||recipient is null||membership==Guid.Empty||
           expectedRevision!=1||now==default||now.Offset!=TimeSpan.Zero)return null;

        // Exact persisted issuance, current source rows, no selection of
        // encrypted data, credentials, HMAC values or resource contents.
        await using var cmd=new MySqlCommand("""
            SELECT ev.event_id,ev.recorded_at_utc AS event_at,
                   p.owner_account_id AS proof_owner,p.owner_membership_id AS proof_member,
                   p.session_id,p.session_revision,p.account_revision AS proof_account_rev,
                   p.membership_revision AS proof_member_rev,p.factor_id,p.factor_revision,p.host_revision,
                   p.catalog_revision AS proof_catalog_rev,p.authority_id AS proof_authority,
                   p.approval_ref AS proof_approval,p.authority_revision AS proof_authority_rev,
                   p.entitlement_revision AS proof_entitlement_rev,
                   p.recipient_membership_revision AS proof_recipient_member_rev,
                   p.recipient_account_revision AS proof_recipient_account_rev,
                   p.may_assign AS proof_assign,p.may_revoke AS proof_revoke,p.ceiling_until_utc,
                   p.parent_revision,p.root_approval_ref AS proof_root,p.source_grant_id AS proof_source,
                   p.source_revision AS proof_source_rev,p.resource_owner_account_id AS proof_resource_owner,
                   p.consumed_at_utc,
                   om.account_id AS owner_account,om.membership_id AS owner_member,
                   om.approval_revision AS owner_member_rev,oa.security_revision AS owner_account_rev,
                   om.role_code AS owner_role,om.membership_state AS owner_member_state,
                   oa.account_state AS owner_account_state,(oa.mailbox_verified_at_utc IS NOT NULL) AS owner_verified,
                   om.granted_at_utc AS owner_from,om.expires_at_utc AS owner_until,
                   am.account_id AS admin_account,am.membership_id AS admin_member,
                   am.approval_revision AS admin_member_rev,aa.security_revision AS admin_account_rev,
                   am.role_code AS admin_role,am.membership_state AS admin_member_state,
                   aa.account_state AS admin_account_state,(aa.mailbox_verified_at_utc IS NOT NULL) AS admin_verified,
                   am.granted_at_utc AS admin_from,am.expires_at_utc AS admin_until,
                   au.owner_account_id AS auth_owner,au.owner_membership_id AS auth_member,
                   au.account_revision AS auth_account_rev,au.membership_revision AS auth_member_rev,
                   au.authority_id AS auth_id,au.approval_ref AS auth_ref,au.revision AS auth_rev,
                   au.action_mask,au.may_assign AS auth_assign,au.may_revoke AS auth_revoke,
                   au.valid_from_utc AS auth_from,au.valid_until_utc AS auth_until,au.revoked_at_utc AS auth_revoked,
                   en.revision AS ent_rev,en.enabled AS ent_enabled,en.valid_from_utc AS ent_from,en.valid_until_utc AS ent_until,
                   rt.root_approval_ref AS root_id,rt.revision AS root_rev,rt.owner_account_id AS root_owner,
                   rt.owner_membership_id AS root_member,rt.ceiling_revision AS root_ceiling_rev,
                   rt.account_revision AS root_account_rev,rt.membership_revision AS root_member_rev,
                   rt.entitlement_revision AS root_ent_rev,rt.source_grant_id AS root_source,
                   rt.source_revision AS root_source_rev,rt.resource_owner_account_id AS root_resource_owner,
                   rt.may_assign AS root_assign,rt.may_revoke AS root_revoke,rt.valid_from_utc AS root_from,
                   rt.valid_until_utc AS root_until,rt.recorded_at_utc AS root_at,rt.revoked_at_utc AS root_revoked,
                   par.actor_membership_id AS parent_member,par.revision AS parent_rev,par.may_assign AS parent_assign,
                   par.may_revoke AS parent_revoke,par.valid_from_utc AS parent_from,par.valid_until_utc AS parent_until,
                   par.revoked_at_utc AS parent_revoked,
                   src.account_id AS source_actor,src.grant_id AS source_id,src.grant_revision AS source_rev,
                   src.permission_code AS source_permission,src.scope_kind AS source_kind,src.resource_id AS source_resource,
                   src.granted_at_utc AS source_from,src.expires_at_utc AS source_until,src.revoked_at_utc AS source_revoked,
                   ch.actor_membership_id AS child_member,ch.revision AS child_rev,ch.may_assign AS child_assign,
                   ch.may_revoke AS child_revoke,ch.valid_from_utc AS child_from,ch.valid_until_utc AS child_until,
                   ch.revoked_at_utc AS child_revoked,
                   t.lifecycle_state,t.catalog_revision,b.active AS branch_active,r.resource_state,r.owner_account_id AS resource_owner
            FROM c06_owner_ceiling_event ev
            JOIN c06_owner_ceiling_confirmation p ON p.tenant_id=ev.tenant_id AND p.challenge_hmac=ev.challenge_hmac
              AND p.recipient_membership_id=ev.recipient_membership_id AND p.branch_id=ev.branch_id
              AND p.resource_id=ev.resource_id AND p.action_id=ev.action_id
            JOIN c05_identity_membership om ON om.tenant_id=p.tenant_id AND om.membership_id=p.owner_membership_id
              AND om.account_id=p.owner_account_id
            JOIN c05_identity_account oa ON oa.account_id=om.account_id
            JOIN c05_identity_membership am ON am.tenant_id=p.tenant_id AND am.membership_id=p.recipient_membership_id
              AND am.account_id=p.recipient_account_id
            JOIN c05_identity_account aa ON aa.account_id=am.account_id
            JOIN c06_owner_admin_authority au ON au.tenant_id=p.tenant_id AND au.authority_id=p.authority_id
              AND au.branch_id=p.branch_id AND au.resource_id=p.resource_id AND au.action_id=p.action_id
            JOIN c06_delegation_lab_entitlement en ON en.tenant_id=p.tenant_id
            JOIN c06_owner_root_ceiling rt ON rt.tenant_id=p.tenant_id AND rt.root_approval_ref=p.root_approval_ref
              AND rt.branch_id=p.branch_id AND rt.resource_id=p.resource_id AND rt.action_id=p.action_id
              AND rt.owner_account_id=p.owner_account_id AND rt.owner_membership_id=p.owner_membership_id
            JOIN c06_delegation_ceiling par ON par.tenant_id=rt.tenant_id AND par.actor_membership_id=rt.owner_membership_id
              AND par.branch_id=rt.branch_id AND par.resource_id=rt.resource_id AND par.action_id=rt.action_id
            JOIN c06_delegation_ceiling ch ON ch.tenant_id=ev.tenant_id AND ch.actor_membership_id=ev.recipient_membership_id
              AND ch.branch_id=ev.branch_id AND ch.resource_id=ev.resource_id AND ch.action_id=ev.action_id
            JOIN c05_identity_resource_grant src ON src.tenant_id=p.tenant_id AND src.grant_id=p.source_grant_id
              AND src.branch_id=p.branch_id
            JOIN c04_tenant_catalog t ON t.tenant_id=ev.tenant_id
            JOIN c05_identity_branch b ON b.tenant_id=ev.tenant_id AND b.branch_id=ev.branch_id
            JOIN c05_identity_private_resource r ON r.tenant_id=ev.tenant_id AND r.branch_id=ev.branch_id AND r.resource_id=ev.resource_id
            WHERE ev.tenant_id=@t AND ev.branch_id=@b AND ev.resource_id=@r AND ev.action_id='identity.private.read'
              AND ev.recipient_membership_id=@m AND p.recipient_account_id=@a AND ev.revision=1
              AND p.command_code=1 AND p.expected_revision=0 AND p.prior_issue_event_id IS NULL
              AND p.parent_revision=1 AND p.consumed_at_utc=ev.recorded_at_utc AND p.accepted_step>0
              AND p.issued_at_utc<=p.consumed_at_utc AND p.consumed_at_utc<p.expires_at_utc
              AND ev.recorded_at_utc<=@now AND au.recorded_at_utc<=p.issued_at_utc
              AND rt.recorded_at_utc<=p.issued_at_utc AND t.updated_at_utc<=@now
            LIMIT 2 FOR SHARE
            """,connection,transaction);
        BindScope(cmd,scope);Add(cmd,"m",Key(membership));Add(cmd,"a",Key(recipient.Value));Add(cmd,"now",now.UtcDateTime);
        C06LockedSubordinateCeilingEvidence evidence;
        await using(var row=await cmd.ExecuteReaderAsync(ct))
        {
            if(!await row.ReadAsync(ct))return null;
            var tenant=scope.Tenant;
            var owner=Actor(row,"proof_owner");var ownerMember=Id(row,"proof_member");
            var binding=new C06OwnerAdminBinding(tenant,Id(row,"proof_authority"),Number(row,"proof_authority_rev"),
                Id(row,"proof_approval"),Number(row,"proof_entitlement_rev"));
            var intent=new C06CeilingAdminIntent(binding,0,C06CeilingAdminCommand.Issue,scope,recipient,membership,
                Number(row,"proof_recipient_member_rev"),Number(row,"proof_recipient_account_rev"),
                Flag(row,"proof_assign"),Flag(row,"proof_revoke"),Utc(row,"ceiling_until_utc"),
                Number(row,"parent_revision"),Id(row,"proof_root"),Id(row,"proof_source"),Number(row,"proof_source_rev"));
            var proof=new C06OwnerAdminStepUp(intent,tenant,owner,ownerMember,Id(row,"session_id"),
                Number(row,"session_revision"),Number(row,"proof_account_rev"),Number(row,"proof_member_rev"),
                Id(row,"factor_id"),Number(row,"factor_revision"),Number(row,"host_revision"),
                Number(row,"proof_catalog_rev"),Utc(row,"consumed_at_utc"));
            var issuance=new C06SubordinateCeilingIssuance(Id(row,"event_id"),intent,proof,
                Actor(row,"proof_resource_owner"),Utc(row,"event_at"));
            var ownerRow=Membership(row,tenant,"owner");var adminRow=Membership(row,tenant,"admin");
            var auth=new C06OwnerAdminAuthority(tenant,Actor(row,"auth_owner"),Id(row,"auth_member"),
                Number(row,"auth_account_rev"),Number(row,"auth_member_rev"),Id(row,"auth_id"),
                Number(row,"auth_rev"),Id(row,"auth_ref"),(C06OwnerAdminActions)Number(row,"action_mask"),scope,
                Flag(row,"auth_assign"),Flag(row,"auth_revoke"),Utc(row,"auth_from"),Utc(row,"auth_until"),OptionalUtc(row,"auth_revoked"));
            var ent=new C06OwnerAdminEntitlement(tenant,Number(row,"ent_rev"),Flag(row,"ent_enabled"),Utc(row,"ent_from"),Utc(row,"ent_until"));
            var approved=new C06DelegationCeiling(scope,Actor(row,"root_owner"),Id(row,"root_member"),
                Number(row,"root_ceiling_rev"),Flag(row,"root_assign"),Flag(row,"root_revoke"),
                Utc(row,"root_from"),Utc(row,"root_until"),OptionalUtc(row,"root_revoked"));
            var root=new C06OwnerRootApproval(Id(row,"root_id"),Number(row,"root_rev"),approved,
                Number(row,"root_account_rev"),Number(row,"root_member_rev"),Number(row,"root_ent_rev"),
                Id(row,"root_source"),Number(row,"root_source_rev"),Actor(row,"root_resource_owner"),
                Utc(row,"root_at"),OptionalUtc(row,"root_revoked"));
            var parent=Ceiling(row,scope,ownerRow.Actor,"parent");
            var child=Ceiling(row,scope,adminRow.Actor,"child");
            var source=new C06OwnerReadSource(tenant,Actor(row,"source_actor"),scope.Branch,
                row.IsDBNull(row.GetOrdinal("source_resource"))?null:TenantResourceId.From(Id(row,"source_resource")),
                Id(row,"source_id"),Number(row,"source_rev"),row.GetString(row.GetOrdinal("source_permission")),
                checked((int)Number(row,"source_kind")),0,Utc(row,"source_from"),Utc(row,"source_until"),OptionalUtc(row,"source_revoked"));
            evidence=new(issuance,scope,Actor(row,"resource_owner"),Number(row,"lifecycle_state")==3,
                Number(row,"catalog_revision"),Flag(row,"branch_active"),Number(row,"resource_state")==1,
                ownerRow,adminRow,auth,ent,root,parent,source,child,now);
            if(await row.ReadAsync(ct))return null;
        }
        // Re-evaluate all matching original-owner read sources under locks,
        // not just the ID referenced by the issuance. Reject multiplicity.
        if(!await HasUniqueSourceAsync(scope,evidence.Owner.Actor,evidence.OwnerRead.GrantId,now,ct))
            return null;
        return C06SubordinateCeilingUsePolicy.Resolve(evidence with
            {OwnerRead=evidence.OwnerRead with {MatchingGrantCount=1}});
    }

    /// <summary>
    /// Resolve the effective OWNER root or ADMIN child from current locked
    /// membership/account/catalog rows. Revision preconditions are server
    /// metadata, not request authority. No fallback to a raw ceiling.
    /// This is also usable for an issuer of a historical grant, without
    /// fabricating an authenticated session for that issuer. Callers must
    /// independently authenticate the current request and enforce ABAC.
    /// </summary>
    internal async Task<C06DelegationCeiling?> ReadEffectiveAsync(C06DelegationScope scope,TenantActorId issuer,
        Guid membership,long expectedRevision,long accountRevision,long membershipRevision,long catalogRevision,
        DateTimeOffset now,CancellationToken ct)
    {
        RequireTransaction();
        if(scope is not {Tenant:not null,Branch:not null,Resource:not null,Action:not null}||
           scope.Action.Value!="identity.private.read"||issuer is null||membership==Guid.Empty||
           expectedRevision!=1||accountRevision<=0||membershipRevision<=0||catalogRevision<=0||
           now==default||now.Offset!=TimeSpan.Zero)return null;

        await using var member=new MySqlCommand("""
            SELECT m.role_code
            FROM c05_identity_membership m
            JOIN c05_identity_account a ON a.account_id=m.account_id
            JOIN c04_tenant_catalog t ON t.tenant_id=m.tenant_id
            WHERE m.tenant_id=@t AND m.membership_id=@m AND m.account_id=@a
              AND m.approval_revision=@memberRevision AND m.membership_state=1
              AND m.granted_at_utc<=@now AND m.expires_at_utc>@now
              AND a.security_revision=@accountRevision AND a.account_state=1
              AND a.mailbox_verified_at_utc IS NOT NULL
              AND t.lifecycle_state=3 AND t.catalog_revision=@catalogRevision AND t.updated_at_utc<=@now
            LIMIT 2 FOR SHARE
            """,connection,transaction);
        void BindIdentity(MySqlCommand cmd)
        {
            Add(cmd,"t",Key(scope.Tenant.Value));Add(cmd,"m",Key(membership));Add(cmd,"a",Key(issuer.Value));
            Add(cmd,"memberRevision",membershipRevision);Add(cmd,"accountRevision",accountRevision);
            Add(cmd,"catalogRevision",catalogRevision);Add(cmd,"now",now.UtcDateTime);
        }
        BindIdentity(member);
        string role;
        await using(var rows=await member.ExecuteReaderAsync(ct))
        {
            if(!await rows.ReadAsync(ct))return null;
            role=rows.GetString(rows.GetOrdinal("role_code"));
            if(await rows.ReadAsync(ct))return null;
        }
        if(role is "ADMIN" or "tenant-admin")
            return await ReadAsync(scope,issuer,membership,expectedRevision,now,ct);
        if(role is not ("OWNER" or "tenant-owner"))return null;

        // A unique, independent root approval can only narrow the raw
        // parent. Its recorded time is a lower bound on any derived grant.
        // All joins are tenant-bound; the caller does not select a root ID.
        await using var root=new MySqlCommand("""
            SELECT p.source_grant_id,p.may_assign,p.may_revoke,
                   GREATEST(p.valid_from_utc,p.recorded_at_utc) AS effective_from,
                   p.valid_until_utc AS effective_until
            FROM c06_owner_root_ceiling p
            JOIN c06_delegation_ceiling c ON c.tenant_id=p.tenant_id AND c.actor_membership_id=p.owner_membership_id
              AND c.branch_id=p.branch_id AND c.resource_id=p.resource_id AND c.action_id=p.action_id
            JOIN c05_identity_membership m ON m.tenant_id=p.tenant_id AND m.membership_id=p.owner_membership_id
              AND m.account_id=p.owner_account_id
            JOIN c06_delegation_lab_entitlement e ON e.tenant_id=p.tenant_id
            JOIN c05_identity_private_resource r ON r.tenant_id=p.tenant_id AND r.branch_id=p.branch_id AND r.resource_id=p.resource_id
            JOIN c05_identity_branch b ON b.tenant_id=r.tenant_id AND b.branch_id=r.branch_id
            JOIN c05_identity_resource_grant g ON g.tenant_id=p.tenant_id AND g.grant_id=p.source_grant_id
            WHERE p.tenant_id=@t AND p.owner_account_id=@a AND p.owner_membership_id=@m
              AND p.branch_id=@b AND p.resource_id=@r AND p.action_id='identity.private.read'
              AND p.revision=1 AND p.revoked_at_utc IS NULL AND p.ceiling_revision=1
              AND p.account_revision=@accountRevision AND p.membership_revision=@memberRevision
              AND p.recorded_at_utc<=@now AND p.valid_from_utc<=@now AND p.valid_until_utc>@now
              AND c.revision=p.ceiling_revision AND c.revoked_at_utc IS NULL
              AND c.valid_from_utc<=p.valid_from_utc AND c.valid_until_utc>=p.valid_until_utc
              AND c.may_assign>=p.may_assign AND c.may_revoke>=p.may_revoke
              AND m.granted_at_utc<=p.valid_from_utc AND m.expires_at_utc>=p.valid_until_utc
              AND e.enabled=1 AND e.revision=p.entitlement_revision
              AND e.valid_from_utc<=p.valid_from_utc AND e.valid_until_utc>=p.valid_until_utc
              AND b.active=1 AND r.resource_state=1 AND r.owner_account_id=p.resource_owner_account_id
              AND g.account_id=p.owner_account_id AND g.branch_id=p.branch_id AND g.permission_code='RESOURCE_READ'
              AND g.grant_revision=p.source_revision AND g.revoked_at_utc IS NULL
              AND g.granted_at_utc<=p.valid_from_utc AND g.expires_at_utc>=p.valid_until_utc
              AND ((g.scope_kind=2 AND g.resource_id IS NULL) OR
                   (g.scope_kind=1 AND g.resource_id=p.resource_id AND r.owner_account_id=p.owner_account_id))
            LIMIT 2 FOR SHARE
            """,connection,transaction);
        BindIdentity(root);Add(root,"b",Key(scope.Branch.Value));Add(root,"r",Key(scope.Resource.Value));
        C06DelegationCeiling effective;
        Guid sourceId;
        await using(var rows=await root.ExecuteReaderAsync(ct))
        {
            if(!await rows.ReadAsync(ct))return null;
            sourceId=Id(rows,"source_grant_id");
            effective=new(scope,issuer,membership,expectedRevision,Flag(rows,"may_assign"),Flag(rows,"may_revoke"),
                Utc(rows,"effective_from"),Utc(rows,"effective_until"),null);
            if(await rows.ReadAsync(ct))return null;
        }
        if(sourceId==Guid.Empty||(!effective.MayAssign&&!effective.MayRevoke)||
           effective.FromUtc>now||effective.UntilUtc<=now)return null;
        return await HasUniqueSourceAsync(scope,issuer,sourceId,now,ct)?effective:null;
    }

    private async Task<bool> HasUniqueSourceAsync(C06DelegationScope scope,TenantActorId issuer,Guid sourceId,
        DateTimeOffset now,CancellationToken ct)
    {
        await using var sources=new MySqlCommand("""
            SELECT grant_id FROM c05_identity_resource_grant
            WHERE tenant_id=@t AND account_id=@owner AND branch_id=@b AND permission_code='RESOURCE_READ'
              AND revoked_at_utc IS NULL AND granted_at_utc<=@now AND expires_at_utc>@now
              AND ((scope_kind=1 AND resource_id=@r) OR (scope_kind=2 AND resource_id IS NULL))
            LIMIT 2 FOR SHARE
            """,connection,transaction);
        BindScope(sources,scope);Add(sources,"owner",Key(issuer.Value));Add(sources,"now",now.UtcDateTime);
        await using var matches=await sources.ExecuteReaderAsync(ct);
        return await matches.ReadAsync(ct)&&Id(matches,"grant_id")==sourceId&&!await matches.ReadAsync(ct);
    }

    private static C06CeilingRecipient Membership(MySqlDataReader r,TenantId tenant,string prefix)=>
        new(tenant,Actor(r,prefix+"_account"),Id(r,prefix+"_member"),Number(r,prefix+"_member_rev"),
            Number(r,prefix+"_account_rev"),r.GetString(r.GetOrdinal(prefix+"_role")),
            Number(r,prefix+"_member_state")==1,Number(r,prefix+"_account_state")==1,Flag(r,prefix+"_verified"),
            Utc(r,prefix+"_from"),Utc(r,prefix+"_until"));
    private static C06DelegationCeiling Ceiling(MySqlDataReader r,C06DelegationScope scope,TenantActorId actor,string prefix)=>
        new(scope,actor,Id(r,prefix+"_member"),Number(r,prefix+"_rev"),Flag(r,prefix+"_assign"),
            Flag(r,prefix+"_revoke"),Utc(r,prefix+"_from"),Utc(r,prefix+"_until"),OptionalUtc(r,prefix+"_revoked"));
    private static void BindScope(MySqlCommand cmd,C06DelegationScope scope)
    {
        Add(cmd,"t",Key(scope.Tenant.Value));Add(cmd,"b",Key(scope.Branch.Value));Add(cmd,"r",Key(scope.Resource.Value));
    }
    private static void Add(MySqlCommand cmd,string name,object value)=>cmd.Parameters.AddWithValue("@"+name,value);
    private static byte[] Key(Guid value)=>value.ToByteArray(bigEndian:true);
    private static Guid Id(MySqlDataReader r,string name)=>new((byte[])r.GetValue(r.GetOrdinal(name)),bigEndian:true);
    private static TenantActorId Actor(MySqlDataReader r,string name)=>TenantActorId.From(Id(r,name));
    private static long Number(MySqlDataReader r,string name)=>r.GetInt64(r.GetOrdinal(name));
    private static bool Flag(MySqlDataReader r,string name)=>r.GetBoolean(r.GetOrdinal(name));
    private static DateTimeOffset Utc(MySqlDataReader r,string name)=>
        new(DateTime.SpecifyKind(r.GetDateTime(r.GetOrdinal(name)),DateTimeKind.Utc));
    private static DateTimeOffset? OptionalUtc(MySqlDataReader r,string name)=>
        r.IsDBNull(r.GetOrdinal(name))?null:Utc(r,name);
}
