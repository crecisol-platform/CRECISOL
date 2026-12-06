using System.Data;
using System.Security.Cryptography;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

internal enum C06RootFlowOperation { PrepareProposal=1, ConfirmProposal=2, PrepareRatification=3, ConfirmRatification=4 }

internal sealed record C06RootFlowReceipt(Guid? ChallengeId, bool ProposalRecorded, Guid? RootReference, long? RootRevision)
{
    public override string ToString()=>"RootFlowReceipt[redacted]";
}

// Server-only laboratory composition. The caller supplies only an approved
// request reference; scope and authority are reconstructed under locks.
// No deserialized intent or authority reference crosses this boundary.
// A successful terminal receipt is returned only after the transaction commits.
internal sealed class MySqlC06RootGovernanceFlow(string trustedDsn,IOperationalIdentityCrypto crypto,
    Func<byte[],string,byte[]> unprotectSeed,Func<TenantActorId,CancellationToken,Task<bool>> reserveAttempt,
    ReadOnlyMemory<byte> factorKey,ReadOnlyMemory<byte> intentKey)
{
    internal async Task<C06RootFlowReceipt?> ExecuteAsync(Guid approvedRequestId,C06RootFlowOperation operation,
        ReadOnlyMemory<byte> sessionHash,Guid challengeId,string? code,CancellationToken ct)
    {
        var cfg=new MySqlConnectionStringBuilder(trustedDsn);
        if(cfg.Server!="127.0.0.1"||cfg.Database!="crecisol_c05"||cfg.Port is 0 or 3306||
           cfg.UserID!="c06_root_mfa_test"||cfg.AllowLoadLocalInfile||cfg.AllowUserVariables)
            throw new InvalidOperationException("Disposable root governance laboratory principal required.");
        if(!Enum.IsDefined(operation)||sessionHash.Length!=32||sessionHash.Span.IndexOfAnyExcept((byte)0)<0)
            return null;
        bool prepare=operation is C06RootFlowOperation.PrepareProposal or C06RootFlowOperation.PrepareRatification;
        var stage=operation is C06RootFlowOperation.PrepareProposal or C06RootFlowOperation.ConfirmProposal
            ?C06RootGovernanceStage.Propose:C06RootGovernanceStage.Ratify;
        if(prepare?(challengeId!=Guid.Empty||code is not null):
           (challengeId==Guid.Empty||code is null||code.Length!=6||code.Any(ch=>ch is <'0' or >'9')))return null;
        if(factorKey.Length!=32||intentKey.Length!=32||factorKey.Span.IndexOfAnyExcept((byte)0)<0||
           intentKey.Span.IndexOfAnyExcept((byte)0)<0||CryptographicOperations.FixedTimeEquals(factorKey.Span,intentKey.Span))
            throw new InvalidOperationException("Independent protected root keys required.");
        if(approvedRequestId==Guid.Empty)return null;
        await using var db=new MySqlConnection(cfg.ConnectionString);
        await db.OpenAsync(ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var i=await new MySqlC06RootApprovedRequestSource(db,tx).ReadAsync(approvedRequestId,ct);
        if(i is null)return null;
        var digest=C06RootIntentCommitment.Compute(intentKey.Span,i);
        if(digest is null)return null;
        CryptographicOperations.ZeroMemory(digest);
        var reference=await ResolveAuthorityAsync(db,tx,i,stage,sessionHash,ct);
        if(reference is null)return null;
        var ledger=new MySqlC06RootMfaProofLedger(db,tx,crypto,unprotectSeed,reserveAttempt,factorKey,intentKey);
        C06RootFlowReceipt? result;
        if(prepare)
        {
            var challenge=await ledger.PrepareAsync(i,stage,reference,sessionHash,ct);
            result=challenge.HasValue?new(challenge.Value,false,null,null):null;
        }
        else if(stage==C06RootGovernanceStage.Propose)
        {
            var proof=await ledger.ConsumeAsync(i,stage,reference,challengeId,sessionHash,code,ct);
            result=proof is null?null:new(null,true,null,null);
        }
        else
        {
            // The only ratification path is the existing terminal writer;
            // no caller-supplied callback can claim success without the event.
            var root=await new MySqlC06RootGovernanceWriter(db,tx,crypto,unprotectSeed,reserveAttempt,
                factorKey,intentKey).RatifyAsync(i,reference,challengeId,sessionHash,code,ct);
            result=root is null?null:new(null,false,root.Reference,root.Revision);
        }
        if(result is null)
        {
            if(tx.Connection==db)await tx.RollbackAsync(CancellationToken.None);
            return null;
        }
        if(tx.Connection!=db)throw new InvalidOperationException("Root transaction is no longer active.");
        await tx.CommitAsync(ct);
        return result;
    }

    private static async Task<C06RootAuthorityReference?> ResolveAuthorityAsync(MySqlConnection db,MySqlTransaction tx,
        C06RootGovernanceIntent intent,C06RootGovernanceStage stage,ReadOnlyMemory<byte> sessionHash,CancellationToken ct)
    {
        // Same policy/tenant lock order as the existing proof ledger. Select
        // all live candidates before any factor check; ambiguous sources deny.
        await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        var now=new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await clock.ExecuteScalarAsync(ct))!,DateTimeKind.Utc));
        if(await new MySqlC06RootPolicySource(db,tx).ReadCurrentAsync(intent.Scope.Tenant,intent.Command,
            intent.PolicyRevision,now,ct) is null)return null;
        if(now>=intent.DeadlineUtc)return null;
        await using var cmd=new MySqlCommand("""
            SELECT au.authority_id,au.approval_ref,au.revision,au.factor_id,au.factor_revision,au.account_revision
            FROM c05_platform_session s
            JOIN c05_platform_operator o ON o.operator_id=s.operator_id
            JOIN c06_root_governance_authority au ON au.operator_id=o.operator_id
            WHERE s.token_hmac=@token AND s.revoked_at_utc IS NULL AND s.auth_method='TOTP'
              AND s.expires_at_utc>UTC_TIMESTAMP(6) AND s.security_revision=o.security_revision
              AND o.active=1 AND o.recovery_pending=0 AND au.account_revision=o.security_revision
              AND au.tenant_id=@tenant AND au.owner_account_id=@owner AND au.owner_membership_id=@membership
              AND au.branch_id=@branch AND au.resource_id=@resource AND au.action_id='identity.private.read'
              AND au.command_code=@command AND au.stage_code=@stage AND au.policy_revision=@policy
              AND au.revision=1 AND au.withdrawn_at_utc IS NULL
              AND au.valid_from_utc<=UTC_TIMESTAMP(6) AND au.valid_until_utc>UTC_TIMESTAMP(6)
            LIMIT 2 FOR UPDATE OF o FOR SHARE OF s,au
            """,db,tx);
        static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
        cmd.Parameters.AddWithValue("@token",sessionHash.ToArray());
        cmd.Parameters.AddWithValue("@tenant",Key(intent.Scope.Tenant.Value));
        cmd.Parameters.AddWithValue("@owner",Key(intent.Owner.Value));
        cmd.Parameters.AddWithValue("@membership",Key(intent.OwnerMembershipId));
        cmd.Parameters.AddWithValue("@branch",Key(intent.Scope.Branch.Value));
        cmd.Parameters.AddWithValue("@resource",Key(intent.Scope.Resource.Value));
        cmd.Parameters.AddWithValue("@command",(byte)intent.Command);
        cmd.Parameters.AddWithValue("@stage",(byte)stage);
        cmd.Parameters.AddWithValue("@policy",intent.PolicyRevision);
        await using var rows=await cmd.ExecuteReaderAsync(ct);
        if(!await rows.ReadAsync(ct))return null;
        Guid Id(string field)=>new((byte[])rows.GetValue(rows.GetOrdinal(field)),bigEndian:true);
        long Revision(string field)=>rows.GetInt64(rows.GetOrdinal(field));
        var reference=new C06RootAuthorityReference(Id("authority_id"),Id("approval_ref"),Revision("revision"),
            Id("factor_id"),Revision("factor_revision"),Revision("account_revision"));
        return await rows.ReadAsync(ct)?null:reference;
    }
}
