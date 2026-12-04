using System.Security.Cryptography;
using System.Text.Json;
using Crecisol.Domain.Authorization;

namespace Crecisol.Infrastructure.Authorization;

// Existing C05 scoped-profile envelope: do not create another key format.
// The caller supplies the operational protector/unprotector and authenticates
// the exact prior ciphertext by the independent source commitment first.
internal static class C06ProfileRectificationProfileCodec
{
    private sealed record ProfilePayload(string DisplayName,string Language,string TimeZone)
    {
        public override string ToString()=>"ProfilePayload[redacted]";
    }

    private static string Purpose(C06PrivacyReviewScope scope)=>"scoped-profile:"+
        Convert.ToHexString(scope.Tenant.Value.ToByteArray(true))+
        Convert.ToHexString(scope.Subject.Value.ToByteArray(true));

    private static bool ValidScope(C06PrivacyReviewScope? scope)=>scope is not null&&
        scope.Tenant is not null&&scope.Subject is not null&&scope.Tenant.Value!=Guid.Empty&&
        scope.Subject.Value!=Guid.Empty&&scope.RequestId!=Guid.Empty&&
        scope.Right=="rectify"&&scope.Category=="profile";

    private static bool Utc(DateTimeOffset time)=>time.Offset==TimeSpan.Zero&&
        time>DateTimeOffset.UnixEpoch&&time.UtcTicks%10==0;

    internal static C06ProfileRectificationSnapshot? Decode(C06PrivacyReviewScope? scope,DateTimeOffset updated,
        byte[] encrypted,int photoState,byte[] photo,Func<byte[],string,byte[]> unprotect)
    {
        if(!ValidScope(scope)||!Utc(updated)||encrypted.Length is <29 or >2048||
           (photoState==0?photo.Length!=0:photoState!=2||photo.Length is <1 or >24576))return null;
        byte[]? plain=null;
        try
        {
            plain=unprotect(encrypted,Purpose(scope!));
            // Closed schema; do not silently discard unknown/duplicate private
            // fields when reconstructing the payload for a narrow correction.
            if(plain.Length is <2 or >2020)return null;
            using var json=JsonDocument.Parse(plain,new JsonDocumentOptions{MaxDepth=2});
            if(json.RootElement.ValueKind!=JsonValueKind.Object)return null;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            string? name=null,language=null,zone=null;
            foreach(var property in json.RootElement.EnumerateObject())
            {
                if(!seen.Add(property.Name)||property.Value.ValueKind!=JsonValueKind.String)return null;
                switch(property.Name)
                {
                    case "DisplayName": name=property.Value.GetString();break;
                    case "Language": language=property.Value.GetString();break;
                    case "TimeZone": zone=property.Value.GetString();break;
                    default:return null;
                }
            }
            if(seen.Count!=3||name is null||name.Length>80||name.Any(char.IsControl)||
               language is not ("es-HN" or "es" or "en")||
               zone is not {Length:>=1 and <=64}||
               zone.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c is '/' or '_' or '+' or '-'))||
               !TimeZoneInfo.TryFindSystemTimeZoneById(zone,out _))return null;
            return new(scope!,updated,name,language,zone,photoState,
                photoState==0?null:Convert.ToHexString(SHA256.HashData(photo)));
        }
        catch(Exception ex) when(ex is CryptographicException or JsonException or InvalidOperationException or ArgumentException)
        {return null;}
        finally{if(plain is not null)CryptographicOperations.ZeroMemory(plain);}
    }

    // Must be called with an independently authenticated prior snapshot,
    // approved name, and exact consumed MFA. This is not a receipt or CAS.
    internal static byte[]? EncodeAfterMfa(C06LockedPrivacyResolutionEvidence? evidence,
        C06ProfileRectificationSource? source,C06ProfileRectificationSnapshot? before,
        C06ProfileRectificationMutation? mutation,byte[] photo,Func<byte[],string,byte[]> protect,
        Func<byte[],string,byte[]> unprotect)
    {
        var expected=C06ProfileRectificationPolicy.PlanAfterMfa(evidence,source,before);
        if(expected is null||expected!=mutation)return null;
        var after=expected.After;
        if(!ValidScope(after.Scope))return null;
        byte[]? plain=null;
        try
        {
            plain=JsonSerializer.SerializeToUtf8Bytes(new ProfilePayload(after.DisplayName,after.Language,after.TimeZone));
            if(plain.Length is <2 or >2020)return null;
            var encrypted=protect(plain,Purpose(after.Scope));
            if(encrypted.Length is <29 or >2048)return null;
            var decoded=Decode(after.Scope,after.UpdatedAtUtc,encrypted,after.PhotoState,photo,unprotect);
            if(C06ProfileRectificationPolicy.MatchesApplied(evidence,source,before,mutation,decoded))return encrypted;
            CryptographicOperations.ZeroMemory(encrypted);return null;
        }
        catch(Exception ex) when(ex is CryptographicException or JsonException or InvalidOperationException or ArgumentException)
        {return null;}
        finally{if(plain is not null)CryptographicOperations.ZeroMemory(plain);}
    }
}
