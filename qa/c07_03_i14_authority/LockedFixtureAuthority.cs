using System.Data;
using Crecisol.Domain.Security;
using Crecisol.Infrastructure.Security;
using MySqlConnector;

namespace Crecisol.C07LockedAuthority;

// The session key represents a SYNTHETIC already-resolved identity, NOT
// a credential, an authentication result or a new product capability.
internal sealed record FixtureCommand(C07IncidentScope Scope, Guid RequestId, Guid SessionId);

// All authority, intent, evidence and proof fields originate in independent
// persisted fixture rows. The calling code cannot pass an authority snapshot.
// This class is deliberately in QA, never DI or a production assembly.
internal sealed class LockedFixtureAuthority(string dsn)
{
    internal static readonly C07FixtureWriteResult Denied = new(C07FixtureWriteStatus.Denied, null);

    private static byte[] Bytes(Guid? id) => (id ?? Guid.Empty).ToByteArray(bigEndian: true);
    private static Guid Id(MySqlDataReader r, int i) => new((byte[])r.GetValue(i), bigEndian: true);
    private static DateTimeOffset Utc(MySqlDataReader r, int i) =>
        new(DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc));

    private static void RequireFixture(string connectionString)
    {
        var c = new MySqlConnectionStringBuilder(connectionString);
        if (c.Server != "127.0.0.1" || c.Port is 0 or 3306 ||
            c.Database != "crecisol_c07_fixture" || c.UserID != "c07_incident_writer_test")
            throw new InvalidOperationException("Only the isolated I14 fixture writer is permitted.");
    }

    private static MySqlCommand Scoped(MySqlConnection db, MySqlTransaction tx, string sql,
        C07IncidentScope scope)
    {
        var cmd = new MySqlCommand(sql, db, tx);
        cmd.Parameters.AddWithValue("@realm", (int)scope.Realm);
        cmd.Parameters.AddWithValue("@tenant", Bytes(scope.TenantId));
        cmd.Parameters.AddWithValue("@branch", Bytes(scope.BranchId));
        cmd.Parameters.AddWithValue("@incident", Bytes(scope.IncidentId));
        return cmd;
    }

    private sealed record Prepared(long Version, C07IncidentState From, C07IncidentState To,
        long PolicyRevision, Guid AuthorAuthority, long AuthorRevision, Guid AuthorSession,
        C07IncidentReason Reason, string Manifest, Guid Evidence, C07IncidentFacts Facts,
        DateTimeOffset Verified, bool ManifestVerified, Guid? AuthorProof, DateTimeOffset? AuthorAt,
        Guid? ReviewerAuthority, long? ReviewerRevision, Guid? ReviewerProof, DateTimeOffset? ReviewerAt,
        Guid? Approval, DateTimeOffset? Approved, DateTimeOffset? Expires);

    private static Guid? OptionalId(MySqlDataReader r, int i) => r.IsDBNull(i) ? null : Id(r, i);
    private static DateTimeOffset? OptionalTime(MySqlDataReader r, int i) => r.IsDBNull(i) ? null : Utc(r, i);

    private static async Task<Prepared?> ReadPrepared(MySqlConnection db, MySqlTransaction tx,
        FixtureCommand command, CancellationToken ct)
    {
        await using var q = Scoped(db, tx, """
            SELECT expected_version,from_state,to_state,policy_revision,author_authority,author_revision,
                   author_session,reason_code,manifest_sha256,evidence_id,facts,verified_at,manifest_verified,
                   author_proof,author_at,reviewer_authority,reviewer_revision,reviewer_proof,reviewer_at,
                   approval_id,approved_at,expires_at
            FROM c07_i14_prepared
            WHERE realm=@realm AND tenant_id=@tenant AND branch_id=@branch AND incident_id=@incident
              AND request_id=@request AND author_session=@session
            FOR SHARE
            """, command.Scope);
        q.Parameters.AddWithValue("@request", Bytes(command.RequestId));
        q.Parameters.AddWithValue("@session", Bytes(command.SessionId));
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new(r.GetInt64(0),(C07IncidentState)r.GetInt32(1),(C07IncidentState)r.GetInt32(2),
            r.GetInt64(3),Id(r,4),r.GetInt64(5),Id(r,6),(C07IncidentReason)r.GetInt32(7),
            Convert.ToHexString((byte[])r.GetValue(8)).ToLowerInvariant(),Id(r,9),
            (C07IncidentFacts)r.GetInt64(10),Utc(r,11),r.GetBoolean(12),
            OptionalId(r,13),OptionalTime(r,14),OptionalId(r,15),r.IsDBNull(16)?null:r.GetInt64(16),
            OptionalId(r,17),OptionalTime(r,18),OptionalId(r,19),OptionalTime(r,20),OptionalTime(r,21));
    }

    private sealed record CurrentAuthority(C07IncidentAuthority Value, DateTimeOffset SessionUntil);

    private static async Task<CurrentAuthority?> ReadAuthority(MySqlConnection db, MySqlTransaction tx,
        C07IncidentScope scope, Guid id, long revision, CancellationToken ct)
    {
        await using var q = Scoped(db, tx, """
            SELECT a.duty,a.target,a.revision,a.policy_revision,a.valid_from,a.valid_until,
                   a.active,a.revoked_at,s.actor_id,s.account_id,s.membership_id,s.session_id,
                   s.session_revision,s.account_revision,s.membership_revision,s.valid_until
            FROM c07_i14_authority a
            JOIN c07_i14_session s ON s.realm=a.realm AND s.tenant_id=a.tenant_id
              AND s.branch_id=a.branch_id AND s.session_id=a.session_id
            WHERE a.realm=@realm AND a.tenant_id=@tenant AND a.branch_id=@branch AND a.incident_id=@incident
              AND a.authority_id=@authority AND a.revision=@revision
              AND s.active=1 AND s.revoked_at IS NULL AND s.session_revision=a.session_revision
              AND s.account_revision=a.account_revision AND s.membership_revision=a.membership_revision
            FOR SHARE
            """, scope);
        q.Parameters.AddWithValue("@authority", Bytes(id));
        q.Parameters.AddWithValue("@revision", revision);
        await using var r = await q.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var principal = new C07IncidentPrincipal(scope.Realm,scope.TenantId,scope.BranchId,
            Id(r,8),Id(r,9),Id(r,10),Id(r,11),r.GetInt64(12),r.GetInt64(13),r.GetInt64(14));
        // The I02 writer refreshes the database clock before deciding; its
        // authority window must also expire with the persisted session.
        var sessionUntil=Utc(r,15);
        var authorityUntil=Utc(r,5);
        var until=sessionUntil<authorityUntil?sessionUntil:authorityUntil;
        return new(new(scope,principal,(C07IncidentDuty)r.GetInt32(0),(C07IncidentState)r.GetInt32(1),
            id,r.GetInt64(2),r.GetInt64(3),Utc(r,4),until,r.GetBoolean(6),OptionalTime(r,7)),sessionUntil);
    }

    private static async Task<C07IncidentPolicyRevision?> ReadPolicy(MySqlConnection db,MySqlTransaction tx,
        C07IncidentScope scope,long revision,CancellationToken ct)
    {
        await using var q = Scoped(db,tx,"""
            SELECT revision,mfa_seconds,approval_seconds,valid_from,valid_until,active
            FROM c07_i14_policy WHERE realm=@realm AND tenant_id=@tenant AND branch_id=@branch
              AND revision=@revision FOR SHARE
            """,scope);
        q.Parameters.AddWithValue("@revision",revision);
        await using var r=await q.ExecuteReaderAsync(ct);
        if(!await r.ReadAsync(ct)) return null;
        return new(r.GetInt64(0),TimeSpan.FromSeconds(r.GetInt32(1)),TimeSpan.FromSeconds(r.GetInt32(2)),
            Utc(r,3),Utc(r,4),r.GetBoolean(5));
    }

    internal async Task<C07FixtureWriteResult> ExecuteAsync(FixtureCommand command,CancellationToken ct=default)
    {
        RequireFixture(dsn);
        if(!command.Scope.IsValid||command.RequestId==Guid.Empty||command.SessionId==Guid.Empty) return Denied;
        await using var db=new MySqlConnection(dsn);
        await db.OpenAsync(ct);
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct);
        // Stable lock order: exact head -> prepared intent -> policy -> author -> reviewer.
        // No snapshots from a caller; all locks last through event/proof commit.
        await using(var head=Scoped(db,tx,"""
            SELECT revision FROM c07_fixture_incident_head
            WHERE realm=@realm AND tenant_id=@tenant AND branch_id=@branch AND incident_id=@incident
            FOR UPDATE
            """,command.Scope))
            if(await head.ExecuteScalarAsync(ct) is null) return Denied;
        var p=await ReadPrepared(db,tx,command,ct);
        if(p is null) return Denied;
        var policy=await ReadPolicy(db,tx,command.Scope,p.PolicyRevision,ct);
        var author=await ReadAuthority(db,tx,command.Scope,p.AuthorAuthority,p.AuthorRevision,ct);
        if(policy is null||author is null||author.Value.Principal.SessionId!=p.AuthorSession||
           p.AuthorSession!=command.SessionId) return Denied;
        var intent=new C07IncidentIntent(command.Scope,author.Value.Principal,p.From,p.To,p.Version,
            p.PolicyRevision,p.AuthorAuthority,p.AuthorRevision,command.RequestId,p.Reason,p.Manifest);
        var evidence=new C07IncidentEvidence(intent,p.Evidence,p.Facts,p.Verified,p.ManifestVerified);
        C07IncidentMfa? proof=null;
        C07IncidentApproval? approval=null;
        CurrentAuthority? reviewer=null;
        if(C07IncidentTransitionPolicy.RequiresIndependentApproval(p.To))
        {
            if(p.AuthorProof is not Guid ap||p.AuthorAt is not DateTimeOffset at||
               p.ReviewerAuthority is not Guid ra||p.ReviewerRevision is not long rr||
               p.ReviewerProof is not Guid rp||p.ReviewerAt is not DateTimeOffset rt||
               p.Approval is not Guid aid||p.Approved is not DateTimeOffset approved||
               p.Expires is not DateTimeOffset expires) return Denied;
            reviewer=await ReadAuthority(db,tx,command.Scope,ra,rr,ct);
            if(reviewer is null) return Denied;
            proof=new(intent,author.Value.Principal,ap,at);
            approval=new(intent,aid,reviewer.Value,new(intent,reviewer.Value.Principal,rp,rt),approved,expires);
        }
        else if(p.AuthorProof is not null||p.AuthorAt is not null||p.ReviewerAuthority is not null||
                p.ReviewerRevision is not null||p.ReviewerProof is not null||p.ReviewerAt is not null||
                p.Approval is not null||p.Approved is not null||p.Expires is not null) return Denied;
        await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        var raw=await clock.ExecuteScalarAsync(ct);
        if(raw is not DateTime time) return Denied;
        var now=new DateTimeOffset(DateTime.SpecifyKind(time,DateTimeKind.Utc));
        if(author.SessionUntil<=now||reviewer is not null&&reviewer.SessionUntil<=now) return Denied;
        var snapshot=new C07IncidentLockedSnapshot(new(command.Scope,p.From,p.Version),intent,policy,
            author.Value,evidence,now,proof,approval);
        var result=await new MySqlC07IncidentFixtureLedger(db,tx).AppendAsync(snapshot,ct);
        if(result.Status==C07FixtureWriteStatus.Denied) return Denied;
        // Receipt only after commit. Disposal rolls back any denied or failed command.
        await tx.CommitAsync(ct);
        return result;
    }
}
