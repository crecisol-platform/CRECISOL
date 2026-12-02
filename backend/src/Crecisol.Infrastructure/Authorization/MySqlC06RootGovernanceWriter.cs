using System.Data;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Internal, isolated terminal writer. The caller must construct the exact
/// server-owned intent and use the real C05 bearer, protector and durable quota.
/// No HTTP/DI, registration, operational grant or independent commit.
/// Ratification proof, global counter, terminal event and 034 mutation share
/// the very same Serializable transaction. On a denial the MFA ledger rolls back.
/// </summary>
internal sealed class MySqlC06RootGovernanceWriter(MySqlConnection connection,MySqlTransaction transaction,
    IOperationalIdentityCrypto crypto,Func<byte[],string,byte[]> unprotectSeed,
    Func<TenantActorId,CancellationToken,Task<bool>> reserveAttempt,
    ReadOnlyMemory<byte> factorKey,ReadOnlyMemory<byte> intentKey)
{
    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static Guid Id(MySqlDataReader r,string n)=>new((byte[])r.GetValue(r.GetOrdinal(n)),bigEndian:true);
    private static long Number(MySqlDataReader r,string n)=>r.GetInt64(r.GetOrdinal(n));
    private static bool Flag(MySqlDataReader r,string n)=>r.GetBoolean(r.GetOrdinal(n));
    private static DateTimeOffset Utc(MySqlDataReader r,string n)=>
        new(DateTime.SpecifyKind(r.GetDateTime(r.GetOrdinal(n)),DateTimeKind.Utc));
    private static DateTimeOffset? OptionalUtc(MySqlDataReader r,string n)=>
        r.IsDBNull(r.GetOrdinal(n))?null:Utc(r,n);
    private MySqlCommand Command(string sql,params (string Name,object Value)[] parameters)
    {
        var cmd=new MySqlCommand(sql,connection,transaction);
        foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue("@"+name,value);
        return cmd;
    }

    internal async Task<C06OwnerRootApproval?> RatifyAsync(C06RootGovernanceIntent intent,
        C06RootAuthorityReference authority,Guid challengeId,ReadOnlyMemory<byte> sessionHash,
        string? code,CancellationToken ct)
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable root terminal transaction required.");
        C06OwnerRootApproval? applied=null;
        var proof=await new MySqlC06RootMfaProofLedger(connection,transaction,crypto,unprotectSeed,
            reserveAttempt,factorKey,intentKey).ConsumeAsync(intent,C06RootGovernanceStage.Ratify,
                authority,challengeId,sessionHash,code,ct,async(e,token)=>
                {
                    applied=await FinalizeAsync(intent,e,token);
                    return applied is not null;
                });
        return proof is null?null:applied;
    }

    // Both lookups include terminal rows and use the actual row scope, not
    // intent-supplied fields. Absence is locked on both unique indexes.
    private async Task<C06OwnerRootApproval?> ReadRootAsync(C06RootGovernanceIntent i,bool byReference,CancellationToken ct)
    {
        const string select="""
            SELECT tenant_id,root_approval_ref,owner_account_id,owner_membership_id,branch_id,resource_id,action_id,
                account_revision,membership_revision,entitlement_revision,ceiling_revision,source_grant_id,
                source_revision,resource_owner_account_id,may_assign,may_revoke,valid_from_utc,valid_until_utc,
                recorded_at_utc,revision,revoked_at_utc
            FROM c06_owner_root_ceiling
            WHERE tenant_id=@tenant AND
            """;
        var predicate=byReference?" root_approval_ref=@root":
            " owner_membership_id=@member AND branch_id=@branch AND resource_id=@resource AND action_id=@action";
        await using var cmd=Command(select+predicate+" LIMIT 2 FOR UPDATE",("tenant",Key(i.Scope.Tenant.Value)));
        if(byReference)cmd.Parameters.AddWithValue("@root",Key(i.RootReference));
        else
        {
            cmd.Parameters.AddWithValue("@member",Key(i.OwnerMembershipId));
            cmd.Parameters.AddWithValue("@branch",Key(i.Scope.Branch.Value));
            cmd.Parameters.AddWithValue("@resource",Key(i.Scope.Resource.Value));
            cmd.Parameters.AddWithValue("@action",i.Scope.Action.Value);
        }
        await using var rows=await cmd.ExecuteReaderAsync(ct);
        if(!await rows.ReadAsync(ct))return null;
        var scope=new C06DelegationScope(TenantId.From(Id(rows,"tenant_id")),TenantBranchId.From(Id(rows,"branch_id")),
            TenantResourceId.From(Id(rows,"resource_id")),TenantRequiredAction.FromServerPolicy(rows.GetString(rows.GetOrdinal("action_id"))));
        var approved=new C06DelegationCeiling(scope,TenantActorId.From(Id(rows,"owner_account_id")),Id(rows,"owner_membership_id"),
            Number(rows,"ceiling_revision"),Flag(rows,"may_assign"),Flag(rows,"may_revoke"),
            Utc(rows,"valid_from_utc"),Utc(rows,"valid_until_utc"),null);
        var result=new C06OwnerRootApproval(Id(rows,"root_approval_ref"),Number(rows,"revision"),approved,
            Number(rows,"account_revision"),Number(rows,"membership_revision"),Number(rows,"entitlement_revision"),
            Id(rows,"source_grant_id"),Number(rows,"source_revision"),TenantActorId.From(Id(rows,"resource_owner_account_id")),
            Utc(rows,"recorded_at_utc"),OptionalUtc(rows,"revoked_at_utc"));
        if(await rows.ReadAsync(ct))throw new InvalidOperationException("Ambiguous root approval.");
        return result;
    }

    private async Task<C06LockedRootIssueEvidence?> ReadIssueAsync(C06RootGovernanceIntent i,DateTimeOffset now,CancellationToken ct)
    {
        if(i.Issue is not { } terms)return null;
        var s=i.Scope;
        C06LockedRootIssueEvidence live;
        await using(var cmd=Command("""
            SELECT m.account_id,m.membership_id,m.approval_revision,m.role_code,m.membership_state,
                m.granted_at_utc AS member_from,m.expires_at_utc AS member_until,
                a.security_revision,a.account_state,a.mailbox_verified_at_utc IS NOT NULL AS mailbox_verified,
                t.lifecycle_state,t.catalog_revision,b.active AS branch_active,r.resource_state,r.owner_account_id AS resource_owner,
                c.revision AS ceiling_revision,c.may_assign,c.may_revoke,c.valid_from_utc AS ceiling_from,
                c.valid_until_utc AS ceiling_until,c.revoked_at_utc AS ceiling_revoked,
                e.revision AS entitlement_revision,e.enabled,e.valid_from_utc AS entitlement_from,e.valid_until_utc AS entitlement_until,
                g.grant_id,g.account_id AS source_actor,g.branch_id AS source_branch,g.resource_id AS source_resource,
                g.grant_revision,g.permission_code,g.scope_kind,g.granted_at_utc AS source_from,
                g.expires_at_utc AS source_until,g.revoked_at_utc AS source_revoked
            FROM c06_delegation_ceiling c
            JOIN c05_identity_membership m ON m.tenant_id=c.tenant_id AND m.membership_id=c.actor_membership_id
            JOIN c05_identity_account a ON a.account_id=m.account_id
            JOIN c04_tenant_catalog t ON t.tenant_id=c.tenant_id
            JOIN c06_delegation_lab_entitlement e ON e.tenant_id=c.tenant_id
            JOIN c05_identity_private_resource r ON r.tenant_id=c.tenant_id AND r.branch_id=c.branch_id AND r.resource_id=c.resource_id
            JOIN c05_identity_branch b ON b.tenant_id=r.tenant_id AND b.branch_id=r.branch_id
            JOIN c05_identity_resource_grant g ON g.tenant_id=c.tenant_id AND g.grant_id=@source
            WHERE c.tenant_id=@tenant AND c.actor_membership_id=@member AND m.account_id=@owner
              AND c.branch_id=@branch AND c.resource_id=@resource AND c.action_id=@action
            LIMIT 2 FOR SHARE
            """,("source",Key(terms.SourceGrantId)),("tenant",Key(s.Tenant.Value)),("member",Key(i.OwnerMembershipId)),
            ("owner",Key(i.Owner.Value)),("branch",Key(s.Branch.Value)),("resource",Key(s.Resource.Value)),("action",s.Action.Value)))
        await using(var row=await cmd.ExecuteReaderAsync(ct))
        {
            if(!await row.ReadAsync(ct))return null;
            var owner=new C06CeilingRecipient(s.Tenant,TenantActorId.From(Id(row,"account_id")),Id(row,"membership_id"),
                Number(row,"approval_revision"),Number(row,"security_revision"),row.GetString(row.GetOrdinal("role_code")),
                Number(row,"membership_state")==1,Number(row,"account_state")==1,Flag(row,"mailbox_verified"),
                Utc(row,"member_from"),Utc(row,"member_until"));
            var raw=new C06DelegationCeiling(s,owner.Actor,owner.MembershipId,Number(row,"ceiling_revision"),
                Flag(row,"may_assign"),Flag(row,"may_revoke"),Utc(row,"ceiling_from"),Utc(row,"ceiling_until"),OptionalUtc(row,"ceiling_revoked"));
            var ent=new C06OwnerAdminEntitlement(s.Tenant,Number(row,"entitlement_revision"),Flag(row,"enabled"),
                Utc(row,"entitlement_from"),Utc(row,"entitlement_until"));
            var direct=new C06OwnerReadSource(s.Tenant,TenantActorId.From(Id(row,"source_actor")),TenantBranchId.From(Id(row,"source_branch")),
                row.IsDBNull(row.GetOrdinal("source_resource"))?null:TenantResourceId.From(Id(row,"source_resource")),
                Id(row,"grant_id"),Number(row,"grant_revision"),row.GetString(row.GetOrdinal("permission_code")),
                row.GetInt32(row.GetOrdinal("scope_kind")),0,Utc(row,"source_from"),Utc(row,"source_until"),OptionalUtc(row,"source_revoked"));
            live=new C06LockedRootIssueEvidence(owner,raw,direct,ent,TenantActorId.From(Id(row,"resource_owner")),
                Number(row,"lifecycle_state")==3,Number(row,"catalog_revision"),Flag(row,"branch_active"),Number(row,"resource_state")==1);
            if(await row.ReadAsync(ct))return null;
        }
        // Count all current overlapping read grants, not only the requested
        // grant ID. The second row is sufficient to deny ambiguity.
        await using var matches=Command("""
            SELECT grant_id FROM c05_identity_resource_grant
            WHERE tenant_id=@tenant AND account_id=@owner AND branch_id=@branch
              AND permission_code='RESOURCE_READ' AND revoked_at_utc IS NULL
              AND granted_at_utc<=@now AND expires_at_utc>@now
              AND ((scope_kind=1 AND resource_id=@resource) OR (scope_kind=2 AND resource_id IS NULL))
            LIMIT 2 FOR SHARE
            """,("tenant",Key(s.Tenant.Value)),("owner",Key(i.Owner.Value)),("branch",Key(s.Branch.Value)),
            ("resource",Key(s.Resource.Value)),("now",now.UtcDateTime));
        await using var grants=await matches.ExecuteReaderAsync(ct);
        int count=0;
        while(await grants.ReadAsync(ct))count++;
        return live with { Source=live.Source with { MatchingGrantCount=count } };
    }

    private async Task<C06OwnerRootApproval?> FinalizeAsync(C06RootGovernanceIntent i,C06RootMfaRatificationEvidence proofs,CancellationToken ct)
    {
        // The domain requires the very timestamp at which this operation's
        // ratification was consumed; subsequent SQL guards use actual UTC too.
        var now=proofs.Ratification.ConsumedAtUtc;
        var policy=await new MySqlC06RootPolicySource(connection,transaction)
            .ReadCurrentAsync(i.Scope.Tenant,i.Command,i.PolicyRevision,now,ct);
        if(policy is null)return null;
        bool finalized;
        await using(var cmd=Command("""
            SELECT request_id FROM c06_root_governance_event
            WHERE tenant_id=@tenant AND request_id=@request FOR UPDATE
            """,("tenant",Key(i.Scope.Tenant.Value)),("request",Key(i.RequestId))))
            finalized=await cmd.ExecuteScalarAsync(ct) is not null;
        if(finalized)return null;
        var byReference=await ReadRootAsync(i,true,ct);
        var byScope=await ReadRootAsync(i,false,ct);
        var issue=i.Command==C06RootGovernanceCommand.Issue?await ReadIssueAsync(i,now,ct):null;
        var evidence=new C06LockedRootGovernanceEvidence(i,proofs.Ratifier.Scope,policy.Revision,
            proofs.Proposer,proofs.Ratifier,proofs.Proposal,proofs.Ratification,byReference,byScope,finalized,issue,now);
        var decision=C06RootGovernancePolicy.Decide(evidence);
        if(decision is null)return null;
        var c=decision.ApprovedCeiling;
        // One terminal INSERT; the SQL trigger applies the exact 034 mutation.
        // No direct INSERT/UPDATE privilege on 034 is needed by this writer.
        await using var write=Command("""
            INSERT INTO c06_root_governance_event(tenant_id,request_id,root_approval_ref,command_code,root_revision,
              policy_revision,proposal_proof_id,ratification_proof_id,owner_account_id,owner_membership_id,
              branch_id,resource_id,action_id,account_revision,membership_revision,entitlement_revision,ceiling_revision,
              catalog_revision,source_grant_id,source_revision,resource_owner_account_id,may_assign,may_revoke,
              root_valid_from_utc,root_valid_until_utc,root_recorded_at_utc,recorded_at_utc)
            VALUES(@tenant,@request,@root,@command,@revision,@policy,@proposal,@ratification,@owner,@member,
              @branch,@resource,@action,@accountRevision,@membershipRevision,@entitlementRevision,@ceilingRevision,
              @catalogRevision,@source,@sourceRevision,@resourceOwner,@assign,@revoke,@from,@until,@rootRecorded,@now)
            """,("tenant",Key(c.Scope.Tenant.Value)),("request",Key(i.RequestId)),("root",Key(decision.Reference)),
            ("command",(byte)i.Command),("revision",decision.Revision),("policy",policy.Revision),
            ("proposal",Key(proofs.Proposal.ProofId)),("ratification",Key(proofs.Ratification.ProofId)),
            ("owner",Key(c.Actor.Value)),("member",Key(c.ActorMembershipId)),("branch",Key(c.Scope.Branch.Value)),
            ("resource",Key(c.Scope.Resource.Value)),("action",c.Scope.Action.Value),("accountRevision",decision.OwnerAccountRevision),
            ("membershipRevision",decision.OwnerMembershipRevision),("entitlementRevision",decision.EntitlementRevision),
            ("ceilingRevision",c.Revision),("catalogRevision",i.Issue is { } t?(object)t.CatalogRevision:DBNull.Value),
            ("source",Key(decision.SourceGrantId)),("sourceRevision",decision.SourceGrantRevision),("resourceOwner",Key(decision.ResourceOwner.Value)),
            ("assign",c.MayAssign),("revoke",c.MayRevoke),("from",c.FromUtc.UtcDateTime),("until",c.UntilUtc.UtcDateTime),
            ("rootRecorded",decision.RecordedAtUtc.UtcDateTime),("now",now.UtcDateTime));
        if(await write.ExecuteNonQueryAsync(ct)!=1)return null;
        // Verify both keys after the SQL transition. The MFA finalizer returns
        // false on mismatch, rolling back all four state changes together.
        var actual=await ReadRootAsync(i,true,ct);
        var exact=await ReadRootAsync(i,false,ct);
        return actual==decision&&exact==decision?actual:null;
    }
}
