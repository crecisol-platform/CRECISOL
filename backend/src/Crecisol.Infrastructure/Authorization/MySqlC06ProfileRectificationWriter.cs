using System.Data;
using System.Security.Cryptography;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

// A staged mutation is not a publication or a durable legal disposition.
// No independent transaction, commit, grant, endpoint or exposed profile.
internal sealed class MySqlC06ProfileRectificationWriter(MySqlConnection connection,MySqlTransaction transaction,
    Func<byte[],string,byte[]> protect,Func<byte[],string,byte[]> unprotect)
{
    private sealed record LockedRow(byte[] Encrypted,DateTimeOffset Updated,int PhotoState,byte[] Photo)
    {
        public override string ToString()=>"LockedRow[redacted]";
    }

    private void RequireTransaction()
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable rectification writer transaction required.");
    }

    private MySqlCommand Command(string sql,params (string Name,object Value)[] args)
    {
        var cmd=new MySqlCommand(sql,connection,transaction);
        foreach(var (name,value) in args)cmd.Parameters.AddWithValue("@"+name,value);
        return cmd;
    }

    private async Task<LockedRow?> ReadLockedAsync(C06PrivacyReviewScope scope,CancellationToken ct)
    {
        await using var cmd=Command("""
            SELECT protected_profile,updated_at_utc,photo_state,photo_png
            FROM c05_identity_scoped_profile
            WHERE tenant_id=@t AND account_id=@a FOR UPDATE
            """,("t",scope.Tenant.Value.ToByteArray(true)),("a",scope.Subject.Value.ToByteArray(true)));
        await using var row=await cmd.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))return null;
        var encrypted=(byte[])row.GetValue(0);
        var updated=new DateTimeOffset(DateTime.SpecifyKind(row.GetDateTime(1),DateTimeKind.Utc));
        int photoState=Convert.ToInt32(row.GetValue(2));
        bool absent=row.IsDBNull(3);
        var photo=absent?Array.Empty<byte>():(byte[])row.GetValue(3);
        if(await row.ReadAsync(ct)||encrypted.Length is <29 or >2048||
           (photoState==0?!absent:photoState!=2||absent||photo.Length is <1 or >24576))return null;
        if(photoState==2)
        {
            byte[]? normalized=null;
            try{normalized=C06ProtectedContent.NormalizePhoto(photo);}
            catch(InvalidOperationException){return null;}
            finally{if(normalized is not null)CryptographicOperations.ZeroMemory(normalized);}
        }
        return new(encrypted,updated,photoState,photo);
    }

    private sealed record Prepared(LockedRow Old,C06ProfileRectificationSnapshot Before,
        C06ProfileRectificationSource Source,C06VerifiedProfileReplacement Verified)
    {
        public override string ToString()=>"Prepared[redacted;not_a_grant]";
    }

    private static bool SeparateIntentKey(ReadOnlySpan<byte> key,ReadOnlySpan<byte> commitment,ReadOnlySpan<byte> replacement)=>
        key.Length==32&&key.IndexOfAnyExcept((byte)0)>=0&&
        !CryptographicOperations.FixedTimeEquals(key,commitment)&&!CryptographicOperations.FixedTimeEquals(key,replacement);

    private async Task<Prepared?> LoadAsync(C06LockedPrivacyResolutionEvidence? evidence,bool afterMfa,
        long commitmentKeyVersion,ReadOnlyMemory<byte> commitmentKey,long replacementKeyVersion,
        ReadOnlyMemory<byte> replacementKey,CancellationToken ct)
    {
        RequireTransaction();
        if(evidence is null||evidence.Target is null||
           (afterMfa?!C06PrivacyResolutionPolicy.CanExecute(evidence):
             evidence.Proof is not null||!C06PrivacyResolutionPolicy.CanPrepare(evidence))||
           evidence.Intent.Effect!=C06PrivacyResolutionEffect.CategoryRectification||
           evidence.Intent.Scope.Right!="rectify"||evidence.Intent.Scope.Category!="profile"||
           evidence.Intent.Handler!=C06ProfileRectificationPolicy.Handler||
           !C06ProfileRectificationPolicy.CanOverwriteWithoutPreservation(evidence.Basis,evidence.NowUtc))return null;
        var scope=evidence.Intent.Scope;
        var old=await ReadLockedAsync(scope,ct);
        if(old is null||old.Updated>=evidence.NowUtc)return null;
        var verified=await new MySqlC06ProfileRectificationReplacementSources(connection,transaction)
            .ReadVerifiedAsync(scope,evidence.Plan,evidence.Target,evidence.NowUtc,
                commitmentKeyVersion,commitmentKey,old.Encrypted,old.Photo,ct);
        if(verified is null||verified.Binding.ProfileUpdatedAtUtc!=old.Updated||
           verified.Binding.PhotoState!=old.PhotoState)return null;
        var replacement=verified.OpenAuthorized(connection,transaction,evidence,afterMfa,commitmentKeyVersion,
            commitmentKey.Span,old.Encrypted,old.Photo,replacementKeyVersion,replacementKey.Span);
        if(replacement is null)return null;
        var before=C06ProfileRectificationProfileCodec.Decode(scope,old.Updated,old.Encrypted,old.PhotoState,old.Photo,unprotect);
        if(before is null)return null;
        var b=verified.Binding;
        var source=new C06ProfileRectificationSource(scope,b.Plan,b.Target,b.Handler,b.PlanApprovalEvidenceId,
            b.TargetVerificationEvidenceId,b.ReplacementEvidenceId,before,replacement.Value,evidence.NowUtc,true,replacement.PreferencePatch);
        return new(old,before,source,verified);
    }

    // No plaintext, capability or MFA consumption leaves preparation.
    // The caller must independently check the live sources and bind the
    // resulting HMAC to the existing one-use confirmation and factor.
    internal async Task<byte[]?> PrepareIntentAsync(C06LockedPrivacyResolutionEvidence? evidence,
        long commitmentKeyVersion,ReadOnlyMemory<byte> commitmentKey,long replacementKeyVersion,
        ReadOnlyMemory<byte> replacementKey,ReadOnlyMemory<byte> intentKey,CancellationToken ct)
    {
        if(!SeparateIntentKey(intentKey.Span,commitmentKey.Span,replacementKey.Span))return null;
        var prepared=await LoadAsync(evidence,false,commitmentKeyVersion,commitmentKey,
            replacementKeyVersion,replacementKey,ct);
        if(prepared is null||evidence is null||
           !C06ProfileRectificationPolicy.CanPrepare(evidence,prepared.Source,prepared.Before))return null;
        return prepared.Verified.ConfirmationIntent(connection,transaction,evidence,intentKey.Span);
    }

    // Caller must consume real MFA in this same transaction. The commitment
    // is reconstructed again from locked sources before the first mutation.
    // Any failure after CAS throws; caller MUST roll back the outer unit.
    internal async Task<bool> StageAfterMfaAsync(C06LockedPrivacyResolutionEvidence? evidence,
        long commitmentKeyVersion,ReadOnlyMemory<byte> commitmentKey,long replacementKeyVersion,
        ReadOnlyMemory<byte> replacementKey,ReadOnlyMemory<byte> intentKey,ReadOnlyMemory<byte> expectedIntent,CancellationToken ct)
    {
        if(!SeparateIntentKey(intentKey.Span,commitmentKey.Span,replacementKey.Span)||expectedIntent.Length!=32)return false;
        var prepared=await LoadAsync(evidence,true,commitmentKeyVersion,commitmentKey,
            replacementKeyVersion,replacementKey,ct);
        if(prepared is null||evidence is null)return false;
        var actual=prepared.Verified.ConfirmationIntent(connection,transaction,evidence,intentKey.Span);
        try{if(actual is null||!CryptographicOperations.FixedTimeEquals(actual,expectedIntent.Span))return false;}
        finally{if(actual is not null)CryptographicOperations.ZeroMemory(actual);}
        var scope=evidence.Intent.Scope;
        var old=prepared.Old;var before=prepared.Before;var source=prepared.Source;
        var mutation=C06ProfileRectificationPolicy.PlanAfterMfa(evidence,source,before);
        if(mutation is null)return false;
        var encrypted=C06ProfileRectificationProfileCodec.EncodeAfterMfa(evidence,source,before,mutation,old.Photo,protect,unprotect);
        if(encrypted is null)return false;
        try
        {
            // Exact byte equality, including NULL/bytes for photo. Never
            // update credentials, language/timezone separately, or any photo.
            await using var command=Command("""
                UPDATE c05_identity_scoped_profile
                SET protected_profile=@new,updated_at_utc=@now
                WHERE tenant_id=@t AND account_id=@a
                  AND updated_at_utc=@oldtime AND protected_profile=@old
                  AND photo_state=@state AND (photo_png <=> @photo)
                """,("new",encrypted),("now",evidence.NowUtc.UtcDateTime),
                ("t",scope.Tenant.Value.ToByteArray(true)),("a",scope.Subject.Value.ToByteArray(true)),
                ("oldtime",old.Updated.UtcDateTime),("old",old.Encrypted),("state",old.PhotoState),
                ("photo",old.PhotoState==0?DBNull.Value:(object)old.Photo));
            if(await command.ExecuteNonQueryAsync(ct)!=1)
                throw new InvalidOperationException("Exact rectification CAS denied.");
            var readback=await ReadLockedAsync(scope,ct);
            if(readback is null||readback.Updated!=mutation.After.UpdatedAtUtc||
               readback.PhotoState!=old.PhotoState||!readback.Photo.AsSpan().SequenceEqual(old.Photo)||
               !CryptographicOperations.FixedTimeEquals(readback.Encrypted,encrypted))
                throw new InvalidOperationException("Exact rectification readback unavailable.");
            var observed=C06ProfileRectificationProfileCodec.Decode(scope,readback.Updated,readback.Encrypted,
                readback.PhotoState,readback.Photo,unprotect);
            if(!C06ProfileRectificationPolicy.MatchesApplied(evidence,source,before,mutation,observed))
                throw new InvalidOperationException("Rectification protected fields changed.");
            return true;
        }
        finally{CryptographicOperations.ZeroMemory(encrypted);}
    }
}
