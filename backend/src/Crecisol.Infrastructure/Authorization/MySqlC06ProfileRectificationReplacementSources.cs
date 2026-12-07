using System.Data;
using System.Security.Cryptography;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Identity;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

// No payload or key is exposed by this handle. A new read is required in
// every prepare/confirm transaction. This is neither a grant nor a receipt.
internal sealed class C06VerifiedProfileReplacement
{
    private readonly C06ProfileRectificationStoredSource source;
    private readonly byte[] envelope;
    private readonly long encryptionKeyVersion;
    private readonly DateTimeOffset checkedAtUtc;
    private readonly MySqlConnection connection;
    private readonly MySqlTransaction transaction;

    internal C06VerifiedProfileReplacement(C06ProfileRectificationStoredSource source,byte[] envelope,
        long encryptionKeyVersion,DateTimeOffset checkedAtUtc,MySqlConnection connection,MySqlTransaction transaction)
    {
        this.source=source;this.envelope=(byte[])envelope.Clone();
        this.encryptionKeyVersion=encryptionKeyVersion;this.checkedAtUtc=checkedAtUtc;
        this.connection=connection;this.transaction=transaction;
    }

    internal C06ProfileRectificationBinding Binding=>source.Binding;

    // The handle cannot survive commit/rollback or be transferred to a
    // different connection or transaction, even with identical evidence.
    internal bool IsActiveIn(MySqlConnection callerConnection,MySqlTransaction callerTransaction)=>
        ReferenceEquals(connection,callerConnection)&&ReferenceEquals(transaction,callerTransaction)&&
        connection.State==ConnectionState.Open&&ReferenceEquals(transaction.Connection,connection)&&
        transaction.IsolationLevel==IsolationLevel.Serializable;

    // Re-check the HMAC against the exact current locked ciphertext and
    // independently resolved keys; then authenticate AES-GCM and live domain
    // evidence. Prepare must have no consumed proof; confirm must have one.
    // The caller must still verify the old plaintext, apply CAS and commit
    // MFA, effect, audit and publication atomically. Never return to HTTP.
    internal C06ApprovedProfileReplacement? OpenAuthorized(MySqlConnection callerConnection,MySqlTransaction callerTransaction,
        C06LockedPrivacyResolutionEvidence? evidence,bool afterMfa,long commitmentKeyVersion,
        ReadOnlySpan<byte> commitmentKey,ReadOnlySpan<byte> currentProfile,
        ReadOnlySpan<byte> currentPhoto,long replacementKeyVersion,ReadOnlySpan<byte> replacementKey)
    {
        if(!IsActiveIn(callerConnection,callerTransaction)||evidence is null||
           evidence.NowUtc!=checkedAtUtc||replacementKeyVersion!=encryptionKeyVersion||
           commitmentKey.Length!=32||replacementKey.Length!=32||
           commitmentKey.IndexOfAnyExcept((byte)0)<0||replacementKey.IndexOfAnyExcept((byte)0)<0||
           CryptographicOperations.FixedTimeEquals(commitmentKey,replacementKey)||
           !source.MatchesCiphertexts(commitmentKeyVersion,commitmentKey,currentProfile,currentPhoto,envelope))return null;
        return C06ProfileRectificationReplacementEnvelope.OpenAuthorized(evidence,source.Binding,checkedAtUtc,
            afterMfa,replacementKeyVersion,replacementKey,envelope);
    }
    internal byte[]? ConfirmationIntent(MySqlConnection callerConnection,MySqlTransaction callerTransaction,
        C06LockedPrivacyResolutionEvidence evidence,ReadOnlySpan<byte> intentKey)=>
        IsActiveIn(callerConnection,callerTransaction)&&evidence.NowUtc==checkedAtUtc?
            source.ConfirmationIntent(intentKey,evidence,encryptionKeyVersion):null;

    public override string ToString()=>"C06VerifiedProfileReplacement[redacted;not_a_grant]";
}

/// <summary>
/// Separate encrypted-source reader in the caller's serializable transaction.
/// The metadata reader never selects the replacement. This reader receives
/// no plaintext, no browser-selected replacement ID and no write privileges.
/// It locks exact current sources and verifies HMAC before creating a handle.
/// </summary>
internal sealed class MySqlC06ProfileRectificationReplacementSources(MySqlConnection connection,MySqlTransaction transaction)
{
    internal async Task<C06VerifiedProfileReplacement?> ReadVerifiedAsync(C06PrivacyReviewScope? scope,
        C06PrivacyResolutionPlan? plan,C06PrivacyResolutionTarget? target,DateTimeOffset now,
        long commitmentKeyVersion,ReadOnlyMemory<byte> commitmentKey,ReadOnlyMemory<byte> currentProfile,
        ReadOnlyMemory<byte> currentPhoto,CancellationToken ct)
    {
        if(transaction.Connection!=connection||transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable rectification replacement transaction required.");
        if(commitmentKeyVersion<=0||commitmentKey.Length!=32||commitmentKey.Span.IndexOfAnyExcept((byte)0)<0)return null;
        var source=await new MySqlC06ProfileRectificationSources(connection,transaction)
            .ReadExactAsync(scope,plan,target,now,ct);
        if(source is null||source.CommitmentKeyVersion!=commitmentKeyVersion)return null;
        var b=source.Binding;
        await using var cmd=new MySqlCommand("""
            SELECT r.encryption_key_version,r.replacement_envelope,r.recorded_at_utc
            FROM c06_privacy_profile_rectification_replacement r
            JOIN c06_privacy_profile_rectification_source s ON s.tenant_id=r.tenant_id
              AND s.request_id=r.request_id AND s.plan_revision=r.plan_revision
              AND s.replacement_evidence_id=r.replacement_evidence_id
            WHERE r.tenant_id=@t AND r.request_id=@q AND r.plan_revision=@rev
              AND r.replacement_evidence_id=@replacement AND s.plan_id=@plan AND s.target_id=@target
              AND s.target_revision=@tr AND s.subject_account_id=@subject
              AND r.recorded_at_utc>=s.recorded_at_utc AND r.recorded_at_utc<=@now
            LIMIT 1 FOR SHARE
            """,connection,transaction);
        foreach(var (name,value) in new (string,object)[]{
            ("t",b.Scope.Tenant.Value.ToByteArray(true)),("q",b.Scope.RequestId.ToByteArray(true)),
            ("rev",b.Plan.Revision),("replacement",b.ReplacementEvidenceId.ToByteArray(true)),
            ("plan",b.Plan.Id.ToByteArray(true)),("target",b.Target.Id.ToByteArray(true)),("tr",b.Target.Revision),
            ("subject",b.Scope.Subject.Value.ToByteArray(true)),("now",now.UtcDateTime)})
            cmd.Parameters.AddWithValue("@"+name,value);
        await using var row=await cmd.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))return null;
        var keyVersion=row.GetInt64(0);var envelope=(byte[])row.GetValue(1);
        var recorded=new DateTimeOffset(DateTime.SpecifyKind(row.GetDateTime(2),DateTimeKind.Utc));
        if(keyVersion<=0||envelope.Length!=C06ProfileRectificationReplacementEnvelope.EnvelopeLength||envelope[0] is not (1 or 2)||
           recorded<source.RecordedAtUtc||recorded>now||await row.ReadAsync(ct)||
           !source.MatchesCiphertexts(commitmentKeyVersion,commitmentKey.Span,currentProfile.Span,currentPhoto.Span,envelope))return null;
        return new(source,envelope,keyVersion,now,connection,transaction);
    }
}
