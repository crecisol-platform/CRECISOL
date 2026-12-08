using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Security;
using MySqlConnector;

namespace Crecisol.Infrastructure.Security;

internal enum C07FixtureWriteStatus { Denied=0, Appended=1, ExactReplay=2 }
internal sealed record C07FixtureWriteResult(C07FixtureWriteStatus Status,long? Version)
{
    public override string ToString() => "C07FixtureWriteResult[not_a_commit]";
}

/// <summary>
/// Disposable MySQL fixture writer only. There is no production schema,
/// registration, authority reader or HTTP route. The caller owns the
/// transaction and must roll back on any exception. Synthetic snapshots
/// are NEVER proof of real identity or authority.
/// </summary>
internal sealed class MySqlC07IncidentFixtureLedger(MySqlConnection connection,MySqlTransaction transaction)
{
    private const string FixtureDatabase="crecisol_c07_fixture";
    private static readonly C07FixtureWriteResult Denied=new(C07FixtureWriteStatus.Denied,null);

    private void RequireFixture()
    {
        var config=new MySqlConnectionStringBuilder(connection.ConnectionString);
        if(transaction.Connection!=connection || connection.Database!=FixtureDatabase ||
           config.Database!=FixtureDatabase || config.Server!="127.0.0.1" ||
           config.UserID!="c07_incident_writer_test" || config.Port is 0 or 3306)
            throw new InvalidOperationException("Only the disposable incident fixture is permitted.");
    }

    private static byte[] Bytes(Guid value)=>value.ToByteArray(bigEndian:true);
    private static byte[] Bytes(Guid? value)=>Bytes(value??Guid.Empty);
    private MySqlCommand Scoped(string sql,C07IncidentScope scope)
    {
        var command=new MySqlCommand(sql,connection,transaction);
        command.Parameters.AddWithValue("@realm",(int)scope.Realm);
        command.Parameters.AddWithValue("@tenant",Bytes(scope.TenantId));
        command.Parameters.AddWithValue("@branch",Bytes(scope.BranchId));
        command.Parameters.AddWithValue("@incident",Bytes(scope.IncidentId));
        return command;
    }

    private static byte[] IntentDigest(C07IncidentIntent intent)
    {
        // Versioned, typed, deterministic binary encoding; no concatenated
        // ambiguous strings or browser-supplied commitment.
        using var stream=new MemoryStream();
        using(var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
        {
            writer.Write("CRECISOL:C07:FIXTURE:INTENT:1");
            writer.Write((int)intent.Scope.Realm);
            writer.Write(Bytes(intent.Scope.TenantId)); writer.Write(Bytes(intent.Scope.BranchId));
            writer.Write(Bytes(intent.Scope.IncidentId));
            var actor=intent.Author;
            writer.Write(Bytes(actor.ActorId)); writer.Write(Bytes(actor.AccountId));
            writer.Write(Bytes(actor.MembershipId)); writer.Write(Bytes(actor.SessionId));
            writer.Write(actor.SessionRevision); writer.Write(actor.AccountRevision);
            writer.Write(actor.MembershipRevision);
            writer.Write((int)intent.From); writer.Write((int)intent.To);
            writer.Write(intent.ExpectedVersion); writer.Write(intent.PolicyRevision);
            writer.Write(Bytes(intent.AuthorityId)); writer.Write(intent.AuthorityRevision);
            writer.Write(Bytes(intent.IdempotencyKey)); writer.Write((int)intent.Reason);
            writer.Write(Convert.FromHexString(intent.ManifestSha256));
        }
        return SHA256.HashData(stream.ToArray());
    }

    private async Task<C07IncidentHead?> ReadHeadAsync(C07IncidentScope scope,CancellationToken ct)
    {
        await using var cmd=Scoped("""
            SELECT state,revision FROM c07_fixture_incident_head
            WHERE realm=@realm AND tenant_id=@tenant AND branch_id=@branch AND incident_id=@incident
            FOR UPDATE
            """,scope);
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct)) return null;
        return new(scope,(C07IncidentState)reader.GetInt32(0),reader.GetInt64(1));
    }

    private async Task<DateTimeOffset> DatabaseUtcAsync(CancellationToken ct)
    {
        await using var cmd=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",connection,transaction);
        var value=await cmd.ExecuteScalarAsync(ct);
        if(value is not DateTime time) throw new InvalidOperationException("Fixture clock unavailable.");
        return new DateTimeOffset(DateTime.SpecifyKind(time,DateTimeKind.Utc));
    }

    private async Task<C07FixtureWriteResult?> ReplayAsync(C07IncidentIntent intent,byte[] digest,
        C07IncidentHead head,CancellationToken ct)
    {
        await using var cmd=Scoped("""
            SELECT intent_digest,revision,to_state FROM c07_fixture_incident_event
            WHERE realm=@realm AND tenant_id=@tenant AND branch_id=@branch AND incident_id=@incident
              AND request_key=@request
            """,intent.Scope);
        cmd.Parameters.AddWithValue("@request",Bytes(intent.IdempotencyKey));
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct)) return null;
        var recorded=(byte[])reader.GetValue(0);
        var revision=reader.GetInt64(1);
        return CryptographicOperations.FixedTimeEquals(digest,recorded) &&
               revision==intent.ExpectedVersion+1 && head.Version>=revision &&
               reader.GetInt32(2)==(int)intent.To
            ?new(C07FixtureWriteStatus.ExactReplay,revision):Denied;
    }

    internal async Task<C07FixtureWriteResult> AppendAsync(C07IncidentLockedSnapshot? snapshot,CancellationToken ct=default)
    {
        RequireFixture();
        if(snapshot?.Intent?.Scope is not { IsValid:true } scope) return Denied;
        // Lock the exact scope first. Refresh the DB clock after lock wait.
        var head=await ReadHeadAsync(scope,ct);
        if(head is null) return Denied;
        var fresh=snapshot with {DatabaseUtc=await DatabaseUtcAsync(ct)};
        var decision=C07IncidentTransitionPolicy.Evaluate(fresh);
        if(decision is null) return Denied;
        var intent=fresh.Intent;
        var digest=IntentDigest(intent);
        var replay=await ReplayAsync(intent,digest,head,ct);
        if(replay is not null) return replay;
        if(head!=fresh.Head) return Denied;

        await using(var cas=Scoped("""
            UPDATE c07_fixture_incident_head SET state=@next,revision=@next_revision
            WHERE realm=@realm AND tenant_id=@tenant AND branch_id=@branch AND incident_id=@incident
              AND state=@previous AND revision=@expected
            """,scope))
        {
            cas.Parameters.AddWithValue("@next",(int)decision.Next);
            cas.Parameters.AddWithValue("@next_revision",decision.NextVersion);
            cas.Parameters.AddWithValue("@previous",(int)intent.From);
            cas.Parameters.AddWithValue("@expected",intent.ExpectedVersion);
            if(await cas.ExecuteNonQueryAsync(ct)!=1)
                throw new InvalidOperationException("Fixture CAS lost after lock.");
        }

        // The immutable event is also the minimal replay receipt. No
        // uncommitted result is an external success. Any SQL failure requires
        // caller rollback, including a proof/approval uniqueness violation.
        await using(var append=Scoped("""
            INSERT INTO c07_fixture_incident_event
            (realm,tenant_id,branch_id,incident_id,revision,from_state,to_state,request_key,intent_digest,
             actor_id,reviewer_id,approval_id,evidence_id,manifest_sha256,reason_code,recorded_at_utc)
            VALUES(@realm,@tenant,@branch,@incident,@revision,@from,@to,@request,@digest,
                   @actor,@reviewer,@approval,@evidence,@manifest,@reason,UTC_TIMESTAMP(6))
            """,scope))
        {
            append.Parameters.AddWithValue("@revision",decision.NextVersion);
            append.Parameters.AddWithValue("@from",(int)intent.From);
            append.Parameters.AddWithValue("@to",(int)intent.To);
            append.Parameters.AddWithValue("@request",Bytes(intent.IdempotencyKey));
            append.Parameters.AddWithValue("@digest",digest);
            append.Parameters.AddWithValue("@actor",Bytes(intent.Author.ActorId));
            append.Parameters.AddWithValue("@reviewer",fresh.Approval is null?DBNull.Value:Bytes(fresh.Approval.Reviewer.Principal.ActorId));
            append.Parameters.AddWithValue("@approval",fresh.Approval is null?DBNull.Value:Bytes(fresh.Approval.ApprovalId));
            append.Parameters.AddWithValue("@evidence",Bytes(fresh.Evidence.EvidenceId));
            append.Parameters.AddWithValue("@manifest",Convert.FromHexString(intent.ManifestSha256));
            append.Parameters.AddWithValue("@reason",(int)intent.Reason);
            if(await append.ExecuteNonQueryAsync(ct)!=1)
                throw new InvalidOperationException("Fixture event append failed.");
        }
        if(fresh.AuthorProof is not null)
        {
            await ConsumeAsync(scope,decision.NextVersion,fresh.AuthorProof.ProofId,1,ct);
            await ConsumeAsync(scope,decision.NextVersion,fresh.Approval!.ReviewerProof.ProofId,2,ct);
        }
        return new(C07FixtureWriteStatus.Appended,decision.NextVersion);
    }

    private async Task ConsumeAsync(C07IncidentScope scope,long revision,Guid proofId,int duty,CancellationToken ct)
    {
        await using var cmd=Scoped("""
            INSERT INTO c07_fixture_consumed_proof
            (proof_id,realm,tenant_id,branch_id,incident_id,revision,duty)
            VALUES(@proof,@realm,@tenant,@branch,@incident,@revision,@duty)
            """,scope);
        cmd.Parameters.AddWithValue("@proof",Bytes(proofId));
        cmd.Parameters.AddWithValue("@revision",revision);
        cmd.Parameters.AddWithValue("@duty",duty);
        if(await cmd.ExecuteNonQueryAsync(ct)!=1)
            throw new InvalidOperationException("Fixture proof consumption failed.");
    }
}
