using System.Data;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

internal sealed record C06OwnerAuthoritySnapshot(C06OwnerAdminAuthority Authority,
    C06OwnerAdminEntitlement Entitlement,DateTimeOffset OwnerMembershipUntilUtc)
{
    public override string ToString() => "C06OwnerAuthoritySnapshot[redacted;not_authorization]";
}
internal sealed record C06OwnerRootSnapshot(C06DelegationCeiling EffectiveCeiling,
    Guid RootApprovalReference,Guid SourceGrantId,long SourceRevision)
{
    public override string ToString() => "C06OwnerRootSnapshot[redacted;not_authorization]";
}

/// <summary>
/// Internal read-only source adapter for migration 034. It cannot verify an
/// authenticated session, create an approval, consume MFA, mint a ceiling,
/// commit a transaction or grant a private read. The caller must resolve the
/// trusted identity and database clock within the SAME Serializable transaction
/// and revalidate these exact sources before any future administrative write.
/// No fallback to an unapproved parent ceiling or a role label is permitted.
/// </summary>
internal sealed class MySqlC06OwnerAuthoritySources(MySqlConnection connection,MySqlTransaction transaction)
{
    private void RequireTransaction()
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
            transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable owner authority sources transaction required.");
    }
    private static bool Valid(C06OperationalMembershipContext? identity,C06OwnerAdminBinding? binding,
        C06DelegationScope? scope) =>
        identity is not null&&binding is not null&&identity.TenantId==binding.Tenant&&
        binding.AuthorityId!=Guid.Empty&&binding.ApprovalReference!=Guid.Empty&&
        binding.AuthorityRevision==1&&binding.EntitlementRevision>0&&
        identity.VerifiedAtUtc!=default&&identity.VerifiedAtUtc.Offset==TimeSpan.Zero&&
        (scope is null||(scope.Tenant==identity.TenantId&&scope.Branch is not null&&
            scope.Resource is not null&&scope.Action?.Value=="identity.private.read"));

    internal async Task<C06OwnerAuthoritySnapshot?> ReadAuthorityAsync(C06OperationalMembershipContext identity,
        C06OwnerAdminBinding binding,C06DelegationScope? scope,CancellationToken ct)
    {
        RequireTransaction();
        if(!Valid(identity,binding,scope))return null;
        await using var cmd=new MySqlCommand("""
            SELECT au.authority_id,au.approval_ref,au.revision,au.action_mask,au.may_assign,au.may_revoke,
                   au.valid_from_utc AS approval_from,au.valid_until_utc AS approval_until,
                   e.revision AS entitlement_revision,e.valid_from_utc AS entitlement_from,
                   e.valid_until_utc AS entitlement_until,m.expires_at_utc AS owner_until
            FROM c06_owner_admin_authority au
            JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.owner_membership_id
              AND m.account_id=au.owner_account_id
            JOIN c05_identity_account a ON a.account_id=m.account_id
            JOIN c04_tenant_catalog t ON t.tenant_id=au.tenant_id
            JOIN c06_delegation_lab_entitlement e ON e.tenant_id=au.tenant_id
            WHERE au.tenant_id=@t AND au.authority_id=@authority AND au.approval_ref=@approval
              AND au.owner_account_id=@owner AND au.owner_membership_id=@member
              AND au.account_revision=@accountRevision AND au.membership_revision=@membershipRevision
              AND au.revision=@authorityRevision AND au.revision=1 AND au.revoked_at_utc IS NULL
              AND au.recorded_at_utc<=@now AND au.valid_from_utc<=@now AND au.valid_until_utc>@now
              AND au.entitlement_revision=@entitlement AND e.revision=au.entitlement_revision AND e.enabled=1
              AND e.valid_from_utc<=@now AND e.valid_until_utc>@now
              AND e.valid_from_utc<=au.valid_from_utc AND e.valid_until_utc>=au.valid_until_utc
              AND m.membership_state=1 AND m.role_code IN('OWNER','tenant-owner')
              AND m.approval_revision=@membershipRevision AND m.granted_at_utc<=@now AND m.expires_at_utc>@now
              AND m.granted_at_utc<=au.valid_from_utc AND m.expires_at_utc>=au.valid_until_utc
              AND a.account_state=1 AND a.security_revision=@accountRevision AND a.mailbox_verified_at_utc IS NOT NULL
              AND t.lifecycle_state=3 AND t.catalog_revision=@catalogRevision AND t.updated_at_utc<=@now
              AND ((@scoped=0 AND au.action_mask IN(1,2,3) AND au.branch_id IS NULL
                    AND au.resource_id IS NULL AND au.action_id IS NULL AND au.may_assign=0 AND au.may_revoke=0)
                OR (@scoped=1 AND au.action_mask IN(4,8,12) AND au.branch_id=@b AND au.resource_id=@r
                    AND au.action_id='identity.private.read'
                    AND EXISTS(SELECT 1 FROM c05_identity_private_resource x
                      JOIN c05_identity_branch br ON br.tenant_id=x.tenant_id AND br.branch_id=x.branch_id
                      WHERE x.tenant_id=au.tenant_id AND x.branch_id=au.branch_id AND x.resource_id=au.resource_id FOR SHARE)))
            LIMIT 2 FOR SHARE
            """,connection,transaction);
        BindIdentity(cmd,identity,binding.EntitlementRevision);
        Add(cmd,"authority",Key(binding.AuthorityId));Add(cmd,"approval",Key(binding.ApprovalReference));
        Add(cmd,"authorityRevision",binding.AuthorityRevision);Add(cmd,"scoped",scope is null?0:1);
        Add(cmd,"b",scope is null?DBNull.Value:Key(scope.Branch.Value));
        Add(cmd,"r",scope is null?DBNull.Value:Key(scope.Resource.Value));
        await using var rows=await cmd.ExecuteReaderAsync(ct);
        if(!await rows.ReadAsync(ct))return null;
        var authority=new C06OwnerAdminAuthority(identity.TenantId,identity.ActorId,identity.MembershipId,
            identity.AccountRevision,identity.MembershipRevision,Id(rows,"authority_id"),Number(rows,"revision"),
            Id(rows,"approval_ref"),(C06OwnerAdminActions)Number(rows,"action_mask"),scope,
            Flag(rows,"may_assign"),Flag(rows,"may_revoke"),Utc(rows,"approval_from"),Utc(rows,"approval_until"),null);
        var entitlement=new C06OwnerAdminEntitlement(identity.TenantId,Number(rows,"entitlement_revision"),true,
            Utc(rows,"entitlement_from"),Utc(rows,"entitlement_until"));
        var result=new C06OwnerAuthoritySnapshot(authority,entitlement,Utc(rows,"owner_until"));
        return await rows.ReadAsync(ct)?null:result;
    }

    internal async Task<C06OwnerRootSnapshot?> ReadRootAsync(C06OperationalMembershipContext identity,
        C06DelegationScope scope,Guid rootApprovalReference,long expectedCeilingRevision,
        Guid sourceGrantId,long sourceRevision,long entitlementRevision,CancellationToken ct)
    {
        RequireTransaction();
        if(identity is null||scope is null||scope.Tenant!=identity.TenantId||scope.Branch is null||
            scope.Resource is null||scope.Action?.Value!="identity.private.read"||
            rootApprovalReference==Guid.Empty||expectedCeilingRevision!=1||
            sourceGrantId==Guid.Empty||sourceRevision<=0||entitlementRevision<=0||
            identity.VerifiedAtUtc==default||identity.VerifiedAtUtc.Offset!=TimeSpan.Zero)return null;
        await using var cmd=new MySqlCommand("""
            SELECT p.root_approval_ref,p.source_grant_id,p.source_revision,p.ceiling_revision,
                   p.may_assign,p.may_revoke,p.valid_from_utc,p.valid_until_utc
            FROM c06_owner_root_ceiling p
            JOIN c06_delegation_ceiling c ON c.tenant_id=p.tenant_id AND c.actor_membership_id=p.owner_membership_id
              AND c.branch_id=p.branch_id AND c.resource_id=p.resource_id AND c.action_id=p.action_id
            JOIN c05_identity_membership m ON m.tenant_id=p.tenant_id AND m.membership_id=p.owner_membership_id
              AND m.account_id=p.owner_account_id
            JOIN c05_identity_account a ON a.account_id=m.account_id
            JOIN c04_tenant_catalog t ON t.tenant_id=p.tenant_id
            JOIN c06_delegation_lab_entitlement e ON e.tenant_id=p.tenant_id
            JOIN c05_identity_private_resource r ON r.tenant_id=p.tenant_id AND r.branch_id=p.branch_id AND r.resource_id=p.resource_id
            JOIN c05_identity_branch b ON b.tenant_id=r.tenant_id AND b.branch_id=r.branch_id
            JOIN c05_identity_resource_grant g ON g.tenant_id=p.tenant_id AND g.grant_id=p.source_grant_id
            WHERE p.tenant_id=@t AND p.owner_account_id=@owner AND p.owner_membership_id=@member
              AND p.branch_id=@b AND p.resource_id=@r AND p.action_id='identity.private.read'
              AND p.root_approval_ref=@root AND p.revision=1 AND p.revoked_at_utc IS NULL
              AND p.account_revision=@accountRevision AND p.membership_revision=@membershipRevision
              AND p.ceiling_revision=@ceiling AND p.source_grant_id=@source AND p.source_revision=@sourceRevision
              AND p.recorded_at_utc<=@now AND p.valid_from_utc<=@now AND p.valid_until_utc>@now
              AND c.revision=p.ceiling_revision AND c.revoked_at_utc IS NULL
              AND c.valid_from_utc<=p.valid_from_utc AND c.valid_until_utc>=p.valid_until_utc
              AND c.may_assign>=p.may_assign AND c.may_revoke>=p.may_revoke
              AND m.membership_state=1 AND m.role_code IN('OWNER','tenant-owner')
              AND m.approval_revision=@membershipRevision AND m.granted_at_utc<=p.valid_from_utc
              AND m.expires_at_utc>=p.valid_until_utc
              AND a.account_state=1 AND a.security_revision=@accountRevision AND a.mailbox_verified_at_utc IS NOT NULL
              AND t.lifecycle_state=3 AND t.catalog_revision=@catalogRevision AND t.updated_at_utc<=@now
              AND e.enabled=1 AND e.revision=p.entitlement_revision AND e.revision=@entitlement
              AND e.valid_from_utc<=p.valid_from_utc AND e.valid_until_utc>=p.valid_until_utc
              AND b.active=1 AND r.resource_state=1 AND r.owner_account_id=p.resource_owner_account_id
              AND g.account_id=m.account_id AND g.branch_id=p.branch_id AND g.permission_code='RESOURCE_READ'
              AND g.grant_revision=p.source_revision AND g.revoked_at_utc IS NULL
              AND g.granted_at_utc<=p.valid_from_utc AND g.expires_at_utc>=p.valid_until_utc
              AND ((g.scope_kind=2 AND g.resource_id IS NULL) OR
                   (g.scope_kind=1 AND g.resource_id=p.resource_id AND r.owner_account_id=m.account_id))
              AND NOT EXISTS(SELECT 1 FROM c05_identity_resource_grant other
                   WHERE other.tenant_id=g.tenant_id AND other.account_id=g.account_id
                     AND other.branch_id=g.branch_id AND other.permission_code='RESOURCE_READ'
                     AND other.grant_id<>g.grant_id AND other.revoked_at_utc IS NULL
                     AND other.granted_at_utc<=@now AND other.expires_at_utc>@now
                     AND ((other.scope_kind=1 AND other.resource_id=p.resource_id)
                       OR (other.scope_kind=2 AND other.resource_id IS NULL)) FOR SHARE)
            LIMIT 2 FOR SHARE
            """,connection,transaction);
        BindIdentity(cmd,identity,entitlementRevision);
        Add(cmd,"b",Key(scope.Branch.Value));Add(cmd,"r",Key(scope.Resource.Value));
        Add(cmd,"root",Key(rootApprovalReference));Add(cmd,"ceiling",expectedCeilingRevision);
        Add(cmd,"source",Key(sourceGrantId));Add(cmd,"sourceRevision",sourceRevision);
        await using var rows=await cmd.ExecuteReaderAsync(ct);
        if(!await rows.ReadAsync(ct))return null;
        // Return the narrower root flags and window, NOT the wider raw ceiling.
        var ceiling=new C06DelegationCeiling(scope,identity.ActorId,identity.MembershipId,
            Number(rows,"ceiling_revision"),Flag(rows,"may_assign"),Flag(rows,"may_revoke"),
            Utc(rows,"valid_from_utc"),Utc(rows,"valid_until_utc"),null);
        var result=new C06OwnerRootSnapshot(ceiling,Id(rows,"root_approval_ref"),
            Id(rows,"source_grant_id"),Number(rows,"source_revision"));
        return await rows.ReadAsync(ct)?null:result;
    }

    private static void BindIdentity(MySqlCommand cmd,C06OperationalMembershipContext identity,long entitlementRevision)
    {
        Add(cmd,"t",Key(identity.TenantId.Value));Add(cmd,"owner",Key(identity.ActorId.Value));
        Add(cmd,"member",Key(identity.MembershipId));Add(cmd,"accountRevision",identity.AccountRevision);
        Add(cmd,"membershipRevision",identity.MembershipRevision);
        Add(cmd,"catalogRevision",identity.TenantCatalogRevision);
        Add(cmd,"entitlement",entitlementRevision);Add(cmd,"now",identity.VerifiedAtUtc.UtcDateTime);
    }
    private static void Add(MySqlCommand cmd,string name,object value)=>cmd.Parameters.AddWithValue("@"+name,value);
    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static Guid Id(MySqlDataReader row,string name)=>new((byte[])row.GetValue(row.GetOrdinal(name)),bigEndian:true);
    private static long Number(MySqlDataReader row,string name)=>row.GetInt64(row.GetOrdinal(name));
    private static bool Flag(MySqlDataReader row,string name)=>row.GetBoolean(row.GetOrdinal(name));
    private static DateTimeOffset Utc(MySqlDataReader row,string name)=>
        new(DateTime.SpecifyKind(row.GetDateTime(row.GetOrdinal(name)),DateTimeKind.Utc));
}
