using System.Data;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

// Metadata only: does not establish the approval, authority, MFA or a grant.
internal sealed record C06RootPolicySnapshot(TenantId Tenant,long Revision,Guid ApprovalReference,
    bool IssueEnabled,bool WithdrawalEnabled,DateTimeOffset RecordedAtUtc,DateTimeOffset UntilUtc)
{
    public override string ToString()=>"C06RootPolicySnapshot[redacted;not_authorization]";
}

internal sealed class MySqlC06RootPolicySource(MySqlConnection connection,MySqlTransaction transaction)
{
    internal async Task<C06RootPolicySnapshot?> ReadCurrentAsync(TenantId? tenant,
        C06RootGovernanceCommand command,long expectedRevision,DateTimeOffset now,CancellationToken ct)
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable root policy transaction required.");
        if(tenant is null||tenant.Value==Guid.Empty||!Enum.IsDefined(command)||
           expectedRevision<=0||now==default||now.Offset!=TimeSpan.Zero)return null;
        var key=tenant.Value.ToByteArray(bigEndian:true);
        // Explicit stable lock, including absence of policy. Registrar must
        // acquire the same tenant row first; it cannot race a successful read.
        await using(var tenantLock=new MySqlCommand(
            "SELECT tenant_id FROM c04_tenant_catalog WHERE tenant_id=@tenant FOR SHARE",connection,transaction))
        {
            tenantLock.Parameters.AddWithValue("@tenant",key);
            if(await tenantLock.ExecuteScalarAsync(ct) is not byte[])return null;
        }
        await using var cmd=new MySqlCommand("""
            SELECT revision,approval_ref,policy_schema,issue_enabled,withdrawal_enabled,
                   recorded_at_utc,valid_until_utc,UTC_TIMESTAMP(6) AS db_now
            FROM c06_root_policy_revision
            WHERE tenant_id=@tenant
            ORDER BY revision DESC LIMIT 1 FOR SHARE
            """,connection,transaction);
        cmd.Parameters.AddWithValue("@tenant",key);
        await using var rows=await cmd.ExecuteReaderAsync(ct);
        if(!await rows.ReadAsync(ct))return null;
        var revision=rows.GetInt64(rows.GetOrdinal("revision"));
        var approval=new Guid((byte[])rows.GetValue(rows.GetOrdinal("approval_ref")),bigEndian:true);
        var recorded=Utc(rows,"recorded_at_utc");var until=Utc(rows,"valid_until_utc");
        var dbNow=Utc(rows,"db_now");
        var issue=rows.GetBoolean(rows.GetOrdinal("issue_enabled"));
        var withdraw=rows.GetBoolean(rows.GetOrdinal("withdrawal_enabled"));
        // Never filter before choosing latest: expired or disabled newest
        // revision must deny, rather than reviving an older enabled revision.
        if(revision!=expectedRevision||approval==Guid.Empty||
           rows.GetInt32(rows.GetOrdinal("policy_schema"))!=1||now>dbNow||recorded>now||
           now>=until||dbNow>=until||!(command==C06RootGovernanceCommand.Issue?issue:withdraw))
            return null;
        var result=new C06RootPolicySnapshot(tenant,revision,approval,issue,withdraw,recorded,until);
        return await rows.ReadAsync(ct)?null:result;
    }

    private static DateTimeOffset Utc(MySqlDataReader row,string name)=>
        new(DateTime.SpecifyKind(row.GetDateTime(row.GetOrdinal(name)),DateTimeKind.Utc));
}
