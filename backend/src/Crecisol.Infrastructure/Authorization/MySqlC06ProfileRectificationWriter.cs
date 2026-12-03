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

    // Caller must hold live resolver/assessor/attester evidence and consume
    // MFA in this same transaction before calling. The operation is NOT wired
    // to runtime until the terminal publication/audit transaction is complete.
    // Any failure after CAS throws; the caller MUST roll back the outer unit.
    internal async Task<bool> StageAfterMfaAsync(C06LockedPrivacyResolutionEvidence? evidence,
        long commitmentKeyVersion,ReadOnlyMemory<byte> commitmentKey,long replacementKeyVersion,
        ReadOnlyMemory<byte> replacementKey,CancellationToken ct)
    {
        RequireTransaction();
        if(!C06PrivacyResolutionPolicy.CanExecute(evidence)||evidence is null||evidence.Target is null||
           evidence.Intent.Effect!=C06PrivacyResolutionEffect.CategoryRectification||
           evidence.Intent.Scope.Right!="rectify"||evidence.Intent.Scope.Category!="profile"||
           evidence.Intent.Handler!=C06ProfileRectificationPolicy.Handler||
           !C06ProfileRectificationPolicy.CanOverwriteWithoutPreservation(evidence.Basis,evidence.NowUtc))return false;
        var scope=evidence.Intent.Scope;
        var old=await ReadLockedAsync(scope,ct);
        if(old is null||old.Updated>=evidence.NowUtc)return false;

        // Resolve by independently approved plan, never an HTTP value.
        var verified=await new MySqlC06ProfileRectificationReplacementSources(connection,transaction)
            .ReadVerifiedAsync(scope,evidence.Plan,evidence.Target,evidence.NowUtc,
                commitmentKeyVersion,commitmentKey,old.Encrypted,old.Photo,ct);
        if(verified is null||verified.Binding.ProfileUpdatedAtUtc!=old.Updated||
           verified.Binding.PhotoState!=old.PhotoState)return false;
        var replacement=verified.OpenAuthorized(connection,transaction,evidence,true,commitmentKeyVersion,
            commitmentKey.Span,old.Encrypted,old.Photo,replacementKeyVersion,replacementKey.Span);
        if(replacement is null)return false;
        var before=C06ProfileRectificationProfileCodec.Decode(scope,old.Updated,old.Encrypted,old.PhotoState,old.Photo,unprotect);
        if(before is null)return false;
        var b=verified.Binding;
        var source=new C06ProfileRectificationSource(scope,b.Plan,b.Target,b.Handler,b.PlanApprovalEvidenceId,
            b.TargetVerificationEvidenceId,b.ReplacementEvidenceId,before,replacement.Value,evidence.NowUtc,true);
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
