using System.Globalization;
using Crecisol.Application.Identity;

namespace Crecisol.Api.Contracts;

/// <summary>Local-only subject discovery of an already authorized exact profile
/// publication. No resolver action, policy grant, or legal closure.</summary>
public static class C06PrivacyProfileAccessHttpContract
{
    private const string Read="privacy/profile-access/read";
    public static bool Enabled=>
        Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_ACCESS_HTTP_LAB_ENABLED")=="true"&&
        Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED")=="true"&&
        Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED")=="true";
    public static IReadOnlyCollection<string> Operations=>new[]{Read};
    public static bool TryFields(string operation,out string[]? fields)
    {
        fields=operation==Read?new[]{"requestId"}:null;
        return fields is not null;
    }
    private static bool TrySelect(string operation,IReadOnlyDictionary<string,string> fields,out Guid request)
    {
        request=Guid.Empty;
        return operation==Read&&fields.Count==1&&fields.TryGetValue("requestId",out var raw)&&
            Guid.TryParseExact(raw,"D",out request)&&request!=Guid.Empty;
    }
    public static bool IsValidIntent(string operation,IReadOnlyDictionary<string,string> fields)=>
        TrySelect(operation,fields,out _);

    public static bool TryApply(string operation,IReadOnlyDictionary<string,string> fields,
        OperationalIdentityResult result,out OperationalIdentityResult safe)
    {
        safe=new(false);
        if(!TrySelect(operation,fields,out var selected))return false;
        if(!result.Allowed)return true;
        var now=DateTimeOffset.UtcNow;
        if(result.Value is not C06ProfileAccessProjection p||p.Publication is not {} publication||
           publication.RequestId!=selected||publication.PublicationId==Guid.Empty||publication.PublicationId==selected||
           publication.Revision<=0||publication.RecordedAtUtc.Offset!=TimeSpan.Zero||
           publication.RecordedAtUtc<=DateTimeOffset.UnixEpoch||publication.RecordedAtUtc>now.AddSeconds(1)||
           result.SessionIdleMinutes is not (>=5 and <=120)||result.SessionExpiresAtUtc is not {} expires||
           expires.Offset!=TimeSpan.Zero||expires<=now||p.DisplayName is null||p.DisplayName.Length>80||
           p.DisplayName.Any(char.IsControl)||p.DisplayName.Trim()!=p.DisplayName||
           p.Language is not ("es-HN" or "es" or "en")||p.TimeZone is not {Length:>=1 and <=64}||
           p.TimeZone.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c is '/' or '_' or '+' or '-'))||
           !TimeZoneInfo.TryFindSystemTimeZoneById(p.TimeZone,out _))return false;
        string? photo=null;
        try
        {
            if(p.PhotoPngBase64 is not null)
                photo=C06ProtectedContent.NormalizePhotoBase64(p.PhotoPngBase64);
        }
        catch(InvalidOperationException){return false;}
        // Explicit property allowlist. Never serialize the infrastructure
        // object, internal target, approval, HMAC, identity or legal evidence.
        safe=new(true,new {requestId=publication.RequestId,publicationId=publication.PublicationId,
            revision=publication.Revision.ToString(CultureInfo.InvariantCulture),
            recordedAtUtc=publication.RecordedAtUtc,displayName=p.DisplayName,
            language=p.Language,timeZone=p.TimeZone,photoPngBase64=photo,disposition="pending"})
            {SessionIdleMinutes=result.SessionIdleMinutes,SessionExpiresAtUtc=expires};
        return true;
    }
}
