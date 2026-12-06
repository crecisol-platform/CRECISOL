using System.Data;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

// Trusted immutable request data only, not an authorization. The root policy,
// both authorities, live factor/session, MFA and terminal writer still decide.
// The caller supplies only an opaque request reference; all intent terms,
// tenant, scope, action and revisions are reconstructed from protected rows.
internal sealed class MySqlC06RootApprovedRequestSource(MySqlConnection connection,MySqlTransaction transaction)
{
    internal async Task<C06RootGovernanceIntent?> ReadAsync(Guid requestId,CancellationToken ct)
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable root request transaction required.");
        if(requestId==Guid.Empty)return null;
        await using var cmd=new MySqlCommand("""
            SELECT r.* FROM c06_root_approved_request r
            WHERE r.request_id=@request AND r.recorded_at_utc<=UTC_TIMESTAMP(6)
              AND r.deadline_utc>UTC_TIMESTAMP(6)
              AND NOT EXISTS(SELECT 1 FROM c06_root_approved_request_cancellation c
                WHERE c.tenant_id=r.tenant_id AND c.request_id=r.request_id)
              AND NOT EXISTS(SELECT 1 FROM c06_root_governance_event e
                WHERE e.tenant_id=r.tenant_id AND e.request_id=r.request_id)
            LIMIT 2 FOR SHARE
            """,connection,transaction);
        cmd.Parameters.AddWithValue("@request",requestId.ToByteArray(bigEndian:true));
        await using var rows=await cmd.ExecuteReaderAsync(ct);
        if(!await rows.ReadAsync(ct))return null;
        Guid Id(string field)=>new((byte[])rows.GetValue(rows.GetOrdinal(field)),bigEndian:true);
        long Revision(string field)=>rows.GetInt64(rows.GetOrdinal(field));
        DateTimeOffset Utc(string field)=>new(DateTime.SpecifyKind(rows.GetDateTime(rows.GetOrdinal(field)),DateTimeKind.Utc));
        bool Flag(string field)=>rows.GetBoolean(rows.GetOrdinal(field));
        if(Id("request_id")!=requestId||Id("approval_ref")==Guid.Empty||
           rows.GetString(rows.GetOrdinal("action_id"))!="identity.private.read")return null;
        var scope=new C06DelegationScope(TenantId.From(Id("tenant_id")),TenantBranchId.From(Id("branch_id")),
            TenantResourceId.From(Id("resource_id")),TenantRequiredAction.FromServerPolicy("identity.private.read"));
        var owner=TenantActorId.From(Id("owner_account_id"));
        var member=Id("owner_membership_id");var root=Id("root_reference");
        long expected=Revision("expected_revision"),policy=Revision("policy_revision");
        var deadline=Utc("deadline_utc");var command=(C06RootGovernanceCommand)rows.GetByte(rows.GetOrdinal("command_code"));
        var resourceOwner=TenantActorId.From(Id("resource_owner_account_id"));
        C06RootGovernanceIntent intent;
        if(command==C06RootGovernanceCommand.Issue&&expected==0)
        {
            var terms=new C06RootIssueTerms(Revision("account_revision"),Revision("membership_revision"),
                Revision("entitlement_revision"),Revision("catalog_revision"),Revision("ceiling_revision"),
                Id("source_grant_id"),Revision("source_revision"),resourceOwner,Flag("may_assign"),Flag("may_revoke"),
                Utc("root_valid_until_utc"));
            intent=new(command,requestId,scope,owner,member,root,expected,policy,deadline,terms,null);
        }
        else if(command==C06RootGovernanceCommand.Withdraw&&expected==1)
        {
            var ceiling=new C06DelegationCeiling(scope,owner,member,Revision("ceiling_revision"),
                Flag("may_assign"),Flag("may_revoke"),Utc("root_valid_from_utc"),Utc("root_valid_until_utc"),null);
            var historic=new C06OwnerRootApproval(root,expected,ceiling,Revision("account_revision"),
                Revision("membership_revision"),Revision("entitlement_revision"),Id("source_grant_id"),
                Revision("source_revision"),resourceOwner,Utc("root_recorded_at_utc"),null);
            intent=new(command,requestId,scope,owner,member,root,expected,policy,deadline,null,historic);
        }
        else return null;
        return await rows.ReadAsync(ct)?null:intent;
    }
}
