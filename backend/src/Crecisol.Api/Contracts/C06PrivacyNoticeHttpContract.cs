using System.Globalization;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;

namespace Crecisol.Api.Contracts;

/// <summary>Independent, default-off laboratory discovery of the authenticated
/// subject's latest structured notice. Never a category action or fulfilment.</summary>
public static class C06PrivacyNoticeHttpContract
{
    private static readonly IReadOnlyDictionary<string,string[]> Fields=new Dictionary<string,string[]>(StringComparer.Ordinal)
    {
        ["privacy/notice/read"]=["requestId"]
    };
    public static bool Enabled=>Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED")=="true"&&
        Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED")=="true";
    public static IReadOnlyCollection<string> Operations=>Fields.Keys.ToArray();
    public static bool TryFields(string operation,out string[]? fields)
    {
        fields=Fields.TryGetValue(operation,out var found)?found.ToArray():null;
        return fields is not null;
    }
    public static bool TryApply(string operation,string requestId,OperationalIdentityResult result,out OperationalIdentityResult safe)
    {
        safe=new(false);
        if(!Fields.ContainsKey(operation)||!Guid.TryParseExact(requestId,"D",out var selected)||selected==Guid.Empty)
            return false;
        if(!result.Allowed)return true;
        if(result.Value is not C06PrivacyNoticeReceipt r||r.RequestId!=selected||r.PublicationId==Guid.Empty||
           r.Revision<=0||r.RecordedAtUtc.Offset!=TimeSpan.Zero||r.RecordedAtUtc<=DateTimeOffset.UnixEpoch||
           r.RecordedAtUtc>DateTimeOffset.UtcNow.AddSeconds(1)||
           result.SessionIdleMinutes is not (>=5 and <=120)||result.SessionExpiresAtUtc is not { } until||
           until.Offset!=TimeSpan.Zero)return false;
        var status=r.Status switch
        {
            C06PrivacyResolutionStatus.EvidenceRequested=>"evidence-requested",
            C06PrivacyResolutionStatus.Deferred=>"deferred",
            C06PrivacyResolutionStatus.NonApplicabilityResponseRecorded=>"non-applicability-recorded",
            _=>null
        };
        if(status is null)return false;
        safe=new(true,new {requestId=r.RequestId,publicationId=r.PublicationId,
            revision=r.Revision.ToString(CultureInfo.InvariantCulture),status,recordedAtUtc=r.RecordedAtUtc,
            disposition="pending"}){SessionIdleMinutes=result.SessionIdleMinutes,SessionExpiresAtUtc=until};
        return true;
    }
}
