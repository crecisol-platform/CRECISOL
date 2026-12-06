using System.Data;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

/// <summary>
/// Authoritative metadata-only restriction state. The caller must already
/// have resolved its own authorization and must keep this Serializable
/// transaction open through ordinary processing or restriction execution.
/// The same exact tenant/subject key range serializes the absence check with
/// INSERT; concurrent gap-lock upgrades may deadlock and MUST roll back.
/// Missing membership, malformed/partial history and lookup errors are never
/// permission to process a photo. No caller may turn a failure into revision 0.
/// </summary>
internal sealed class MySqlC06ProfilePhotoRestrictionState(MySqlConnection connection,MySqlTransaction transaction)
{
    private static byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
    private static DateTimeOffset Time(DateTime value)=>new(DateTime.SpecifyKind(value,DateTimeKind.Utc));
    private static bool Utc(DateTimeOffset value)=>value.Offset==TimeSpan.Zero&&
        value>DateTimeOffset.UnixEpoch&&value.UtcTicks%10==0;

    private MySqlCommand Command(string sql,params (string Name,object Value)[] parameters)
    {
        var cmd=new MySqlCommand(sql,connection,transaction);
        foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue("@"+name,value);
        return cmd;
    }

    internal async Task<C06LockedProfilePhotoRestriction?> ReadLockedAsync(TenantId? tenant,
        TenantActorId? subject,DateTimeOffset now,CancellationToken ct)
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable photo restriction state transaction required.");
        if(tenant is null||subject is null||!Utc(now))return null;
        var t=Key(tenant.Value);var a=Key(subject.Value);

        // Membership need not still be active: an already-applied restriction
        // must survive expiry or revocation. This is not identity authorization.
        await using(var member=Command("""
            SELECT account_id FROM c05_identity_membership
            WHERE tenant_id=@t AND account_id=@a FOR SHARE
            """,("t",t),("a",a)))
        {
            await using var row=await member.ExecuteReaderAsync(ct);
            if(!await row.ReadAsync(ct)||!((byte[])row.GetValue(0)).SequenceEqual(a)||
               await row.ReadAsync(ct))return null;
        }

        Guid request,execution,publication,audit;
        long planRevision,revision;DateTimeOffset recorded;
        await using(var cmd=Command("""
            SELECT request_id,plan_revision,restriction_revision,execution_id,publication_id,audit_id,recorded_at_utc
            FROM c06_privacy_profile_photo_restriction_execution
            WHERE tenant_id=@t AND subject_account_id=@a FOR SHARE
            """,("t",t),("a",a)))
        {
            await using var row=await cmd.ExecuteReaderAsync(ct);
            // The exact unique-key locking lookup completed successfully.
            // Only this branch can synthesize revision zero.
            if(!await row.ReadAsync(ct))return new(new(tenant,subject,0,null,null),now);
            request=new Guid((byte[])row.GetValue(0),true);planRevision=row.GetInt64(1);
            revision=row.GetInt64(2);execution=new Guid((byte[])row.GetValue(3),true);
            publication=new Guid((byte[])row.GetValue(4),true);audit=new Guid((byte[])row.GetValue(5),true);
            recorded=Time(row.GetDateTime(6));
            if(await row.ReadAsync(ct))return null;
        }
        if(request==Guid.Empty||planRevision<=0||revision!=1||execution==Guid.Empty||
           publication==Guid.Empty||audit==Guid.Empty||execution==publication||audit==execution||
           audit==publication||!Utc(recorded)||recorded>now)return null;

        // A staged row without its exact atomic publication is not a valid
        // receipt, but it also MUST NOT revive ordinary optional processing.
        // Do not check current plan/authority/recipient expiry here: the
        // restriction is durable and not dependent on their later revocation.
        await using var verify=Command("""
            SELECT x.execution_id
            FROM c06_privacy_profile_photo_restriction_execution x
            JOIN c06_privacy_profile_photo_restriction_source src ON src.tenant_id=x.tenant_id
              AND src.request_id=x.request_id AND src.plan_revision=x.plan_revision
              AND src.subject_account_id=x.subject_account_id AND src.restriction_approval_id=x.restriction_approval_id
            JOIN c06_privacy_notice_confirmation c ON c.tenant_id=x.tenant_id
              AND c.challenge_hmac=x.challenge_hmac AND c.request_id=x.request_id AND c.plan_revision=x.plan_revision
              AND c.plan_id=src.plan_id AND c.outcome_code=4 AND c.consumed_at_utc=x.recorded_at_utc
              AND c.accepted_step IS NOT NULL AND src.recorded_at_utc<=c.issued_at_utc
            JOIN c06_privacy_resolution_plan p ON p.tenant_id=c.tenant_id AND p.request_id=c.request_id
              AND p.revision=c.plan_revision AND p.plan_id=c.plan_id AND p.effect_code=5
              AND p.handler_id=UNHEX('7F060011A00140008000000000000004') AND p.handler_revision=1
            JOIN c06_privacy_request q ON q.tenant_id=x.tenant_id AND q.request_id=x.request_id
              AND q.account_id=x.subject_account_id AND q.right_code='object' AND q.category_code='profile'
            JOIN c05_identity_audit ar ON ar.tenant_id=x.tenant_id AND ar.audit_id=x.audit_id
              AND ar.actor_account_id=c.resolver_account_id AND ar.subject_account_id=x.subject_account_id
              AND ar.action_code='privacy/profile-photo-restriction/effect' AND ar.outcome_code=1
              AND ar.created_at_utc=x.recorded_at_utc
            JOIN c06_privacy_notice_event n ON n.tenant_id=x.tenant_id AND n.request_id=x.request_id
              AND n.subject_account_id=x.subject_account_id AND n.challenge_hmac=x.challenge_hmac
              AND n.category_execution_id=x.execution_id AND n.publication_id=x.publication_id
              AND n.recorded_at_utc=x.recorded_at_utc AND n.status_code=4
            WHERE x.tenant_id=@t AND x.subject_account_id=@a AND x.request_id=@q
              AND x.plan_revision=@plan AND x.restriction_revision=1 AND x.execution_id=@execution
              AND x.publication_id=@publication AND x.audit_id=@audit AND x.recorded_at_utc=@time
            LIMIT 1 FOR SHARE
            """,("t",t),("a",a),("q",Key(request)),("plan",planRevision),("execution",Key(execution)),
            ("publication",Key(publication)),("audit",Key(audit)),("time",recorded.UtcDateTime));
        await using var exact=await verify.ExecuteReaderAsync(ct);
        if(!await exact.ReadAsync(ct)||!((byte[])exact.GetValue(0)).SequenceEqual(Key(execution))||
           await exact.ReadAsync(ct))return null;
        return new(new(tenant,subject,1,request,recorded),now);
    }
}
