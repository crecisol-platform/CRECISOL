using System.Data;
using System.Security.Cryptography;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

// Compute from the actual decrypted C05 SHA1 TOTP seed using a dedicated,
// stable server key. This is factor provenance, not proof of possession.
// The registrar and eventual proof consumer must run real TOTP verification
// and advance the existing C05 counter atomically; no client digest is trusted.
internal static class C06RootFactorCommitment
{
    internal static byte[] Compute(ReadOnlySpan<byte> key,ReadOnlySpan<byte> seed)
    {
        if(key.Length!=32||key.IndexOfAnyExcept((byte)0)<0||
           seed.Length!=20||seed.IndexOfAnyExcept((byte)0)<0)
            throw new InvalidOperationException("Protected root factor provenance required.");
        ReadOnlySpan<byte> context="CRECISOL/C06/root-factor/v1\0"u8;
        Span<byte> message=stackalloc byte[context.Length+seed.Length];
        context.CopyTo(message);seed.CopyTo(message[context.Length..]);
        try { return HMACSHA256.HashData(key,message); }
        finally { CryptographicOperations.ZeroMemory(message); }
    }
}

internal sealed record C06RootAuthorityReference(Guid AuthorityId,Guid ApprovalReference,long AuthorityRevision,
    Guid FactorId,long FactorRevision,long AccountRevision)
{
    public override string ToString()=>"C06RootAuthorityReference[redacted]";
}
internal sealed record C06RootAuthoritySource(C06RootGovernanceAuthority Authority,Guid ApprovalReference,Guid RegistrationReference)
{
    public override string ToString()=>"C06RootAuthoritySource[redacted;not_authorization]";
}

// A protected policy snapshot and a source read in the same live transaction.
// Neither is a decision, fresh MFA proof, or a private-read grant.
internal sealed record C06PolicyBoundRootAuthority(C06RootPolicySnapshot Policy,C06RootAuthoritySource Source)
{
    public override string ToString()=>"C06PolicyBoundRootAuthority[redacted;not_authorization]";
}

/// <summary>
/// Read only, no routes/DI, no provisioning or cryptographic MFA consumption.
/// The caller must have independently verified the C05 operator and current
/// seed, derive the commitment server-side, and use the same Serializable
/// transaction for trusted clock, current policy, proof consumption and writes.
/// No success result alone permits any action or private data access.
/// </summary>
internal sealed class MySqlC06RootGovernanceSources(MySqlConnection connection,MySqlTransaction transaction)
{
    private void RequireTransaction()
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable root governance sources transaction required.");
    }

    // Consumer-facing composition for the future root proof adapter. Read the
    // latest protected policy FIRST, holding its tenant lock until completion.
    // The deadline is bounded by this epoch, not by an earlier enabled epoch.
    // A source pre-created for a not-yet-recorded policy cannot become valid
    // merely because a matching revision later appears. Raw 038 reads remain
    // available for isolated metadata fixtures only; neither result authorizes.
    internal async Task<C06PolicyBoundRootAuthority?> ReadPolicyBoundAuthorityAsync(
        C06RootGovernanceIntent? intent,C06RootGovernanceStage stage,TenantActorId? verifiedActor,
        C06RootAuthorityReference? reference,DateTimeOffset now,
        ReadOnlyMemory<byte> serverComputedFactorCommitment,CancellationToken ct)
    {
        RequireTransaction();
        if(intent?.Scope is not {Tenant:not null} scope||!Enum.IsDefined(intent.Command)||
           !Enum.IsDefined(stage)||intent.DeadlineUtc==default||intent.DeadlineUtc.Offset!=TimeSpan.Zero||
           now>=intent.DeadlineUtc)return null;
        var policy=await new MySqlC06RootPolicySource(connection,transaction)
            .ReadCurrentAsync(scope.Tenant,intent.Command,intent.PolicyRevision,now,ct);
        if(policy is null||intent.DeadlineUtc>policy.UntilUtc)return null;
        var source=await ReadAuthorityAsync(intent,stage,verifiedActor,reference,now,
            serverComputedFactorCommitment,ct);
        if(source is null||source.Authority.FromUtc<policy.RecordedAtUtc||
           source.Authority.FromUtc>=policy.UntilUtc||
           source.Authority.PolicyRevision!=policy.Revision)return null;
        return new C06PolicyBoundRootAuthority(policy,source);
    }

    internal async Task<C06RootAuthoritySource?> ReadAuthorityAsync(C06RootGovernanceIntent? intent,
        C06RootGovernanceStage stage,TenantActorId? verifiedActor,C06RootAuthorityReference? reference,
        DateTimeOffset now,ReadOnlyMemory<byte> serverComputedFactorCommitment,CancellationToken ct)
    {
        RequireTransaction();
        if(intent is null||intent.Scope is not {Tenant:not null,Branch:not null,Resource:not null,Action:not null} scope||
           scope.Action.Value!="identity.private.read"||intent.Owner is null||verifiedActor is null||
           intent.Owner==verifiedActor||intent.OwnerMembershipId==Guid.Empty||intent.PolicyRevision<=0||
           !Enum.IsDefined(intent.Command)||!Enum.IsDefined(stage)||reference is null||
           reference.AuthorityId==Guid.Empty||reference.ApprovalReference==Guid.Empty||reference.AuthorityRevision!=1||
           reference.FactorId==Guid.Empty||reference.FactorRevision<=0||reference.AccountRevision<=0||
           now==default||now.Offset!=TimeSpan.Zero||serverComputedFactorCommitment.Length!=32||
           serverComputedFactorCommitment.Span.IndexOfAnyExcept((byte)0)<0)return null;
        var historicOwner=intent.Command==C06RootGovernanceCommand.Issue?intent.Issue?.ResourceOwner:
            intent.WithdrawalTarget?.ResourceOwner;
        if(historicOwner is null||historicOwner==verifiedActor)return null;

        await using var cmd=new MySqlCommand("""
            SELECT au.authority_id,au.approval_ref,au.revision,au.factor_id,au.factor_revision,
                   au.account_revision,au.may_assign,au.may_revoke,au.valid_from_utc,au.valid_until_utc,
                   b.registration_ref,f.seed_commitment
            FROM c06_root_governance_authority au
            JOIN c06_root_actor_binding b ON b.operator_id=au.operator_id AND b.factor_id=au.factor_id
              AND b.factor_revision=au.factor_revision AND b.account_revision=au.account_revision
            JOIN c06_root_factor_identity f ON f.operator_id=b.operator_id AND f.factor_id=b.factor_id
            JOIN c05_platform_operator o ON o.operator_id=b.operator_id
            JOIN c05_platform_identity_audit a ON a.audit_id=b.mailbox_audit_id
            JOIN c05_identity_membership m ON m.tenant_id=au.tenant_id AND m.membership_id=au.owner_membership_id
              AND m.account_id=au.owner_account_id
            JOIN c05_identity_account owner ON owner.account_id=m.account_id
            JOIN c05_identity_private_resource r ON r.tenant_id=au.tenant_id AND r.branch_id=au.branch_id
              AND r.resource_id=au.resource_id
            JOIN c05_identity_account subject ON subject.account_id=r.owner_account_id
            JOIN c05_identity_account historical ON historical.account_id=@historical
            WHERE au.tenant_id=@t AND au.authority_id=@id AND au.approval_ref=@approval
              AND au.revision=@revision AND au.revision=1 AND au.withdrawn_at_utc IS NULL
              AND au.operator_id=@operator AND au.account_revision=@accountRevision
              AND au.factor_id=@factor AND au.factor_revision=@factorRevision
              AND au.owner_account_id=@owner AND au.owner_membership_id=@member
              AND au.branch_id=@branch AND au.resource_id=@resource AND au.action_id='identity.private.read'
              AND au.command_code=@command AND au.stage_code=@stage AND au.policy_revision=@policy
              AND @now<=UTC_TIMESTAMP(6) AND au.valid_from_utc<=@now AND au.valid_until_utc>@now
              AND au.valid_until_utc>UTC_TIMESTAMP(6) AND au.recorded_at_utc<=@now
              AND b.recorded_at_utc<=@now AND b.withdrawn_at_utc IS NULL
              AND f.recorded_at_utc<=b.recorded_at_utc AND f.retired_at_utc IS NULL
              AND o.active=1 AND o.recovery_pending=0 AND o.security_revision=b.account_revision
              AND o.protected_contact IS NOT NULL
              AND a.operator_id=o.operator_id AND a.action_code='platform/mailbox/confirm' AND a.allowed=1
              AND a.created_at_utc>=o.contact_changed_at_utc AND a.created_at_utc<=b.recorded_at_utc
              AND b.seed_cipher_sha256=UNHEX(SHA2(o.protected_seed,256))
              AND b.contact_cipher_sha256=UNHEX(SHA2(o.protected_contact,256))
              AND o.operator_id<>owner.account_id AND o.operator_id<>subject.account_id
              AND o.operator_id<>historical.account_id
              AND o.conflict_login_hmac<>owner.login_lookup_hmac
              AND o.conflict_login_hmac<>subject.login_lookup_hmac
              AND o.conflict_login_hmac<>historical.login_lookup_hmac
              AND (@command=2 OR r.owner_account_id=@historical)
            LIMIT 2 FOR SHARE
            """,connection,transaction);
        Add(cmd,"t",Key(scope.Tenant.Value));Add(cmd,"id",Key(reference.AuthorityId));
        Add(cmd,"approval",Key(reference.ApprovalReference));Add(cmd,"revision",reference.AuthorityRevision);
        Add(cmd,"operator",Key(verifiedActor.Value));Add(cmd,"accountRevision",reference.AccountRevision);
        Add(cmd,"factor",Key(reference.FactorId));Add(cmd,"factorRevision",reference.FactorRevision);
        Add(cmd,"owner",Key(intent.Owner.Value));Add(cmd,"member",Key(intent.OwnerMembershipId));
        Add(cmd,"branch",Key(scope.Branch.Value));Add(cmd,"resource",Key(scope.Resource.Value));
        Add(cmd,"command",(byte)intent.Command);Add(cmd,"stage",(byte)stage);Add(cmd,"policy",intent.PolicyRevision);
        Add(cmd,"historical",Key(historicOwner.Value));Add(cmd,"now",now.UtcDateTime);
        await using var rows=await cmd.ExecuteReaderAsync(ct);
        if(!await rows.ReadAsync(ct))return null;
        var expected=(byte[])rows.GetValue(rows.GetOrdinal("seed_commitment"));
        try
        {
            if(expected.Length!=32||!CryptographicOperations.FixedTimeEquals(expected,serverComputedFactorCommitment.Span))return null;
        }
        finally { CryptographicOperations.ZeroMemory(expected); }
        var authority=new C06RootGovernanceAuthority(Id(rows,"authority_id"),Number(rows,"revision"),
            verifiedActor,Number(rows,"account_revision"),Id(rows,"factor_id"),Number(rows,"factor_revision"),
            true,true,scope,intent.Owner,intent.OwnerMembershipId,intent.Command,stage,intent.PolicyRevision,
            Flag(rows,"may_assign"),Flag(rows,"may_revoke"),Utc(rows,"valid_from_utc"),Utc(rows,"valid_until_utc"),null);
        var result=new C06RootAuthoritySource(authority,Id(rows,"approval_ref"),Id(rows,"registration_ref"));
        return await rows.ReadAsync(ct)?null:result;
    }

    private static void Add(MySqlCommand cmd,string name,object value)=>cmd.Parameters.AddWithValue("@"+name,value);
    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static Guid Id(MySqlDataReader row,string name)=>new((byte[])row.GetValue(row.GetOrdinal(name)),bigEndian:true);
    private static long Number(MySqlDataReader row,string name)=>row.GetInt64(row.GetOrdinal(name));
    private static bool Flag(MySqlDataReader row,string name)=>row.GetBoolean(row.GetOrdinal(name));
    private static DateTimeOffset Utc(MySqlDataReader row,string name)=>
        new(DateTime.SpecifyKind(row.GetDateTime(row.GetOrdinal(name)),DateTimeKind.Utc));
}
