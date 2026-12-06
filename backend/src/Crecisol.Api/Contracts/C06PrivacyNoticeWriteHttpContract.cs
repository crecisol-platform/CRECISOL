using System.Globalization;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;

namespace Crecisol.Api.Contracts;

/// <summary>
/// Default-off, isolated publication of structured notices. Separate from
/// subject discovery, review authority and any category effect. Only the
/// transactional backend may resolve current evidence and consume real MFA.
/// </summary>
public static class C06PrivacyNoticeWriteHttpContract
{
    private static readonly IReadOnlyDictionary<string,string[]> Fields=new Dictionary<string,string[]>(StringComparer.Ordinal)
    {
        ["privacy/notice/catalog"]=["cursor"],
        ["privacy/notice/inspect"]=["requestId"],
        ["privacy/notice/prepare"]=["requestId","expectedRevision","planRevision","recipientRevision","authorityRevision","attestationRevision"],
        ["privacy/notice/confirm"]=["requestId","expectedRevision","planRevision","recipientRevision","authorityRevision","attestationRevision","challenge","code"]
    };
    public static bool Enabled=>Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED")=="true"&&
        Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED")=="true";
    public static IReadOnlyCollection<string> Operations=>Fields.Keys.ToArray();
    public static bool TryFields(string operation,out string[]? fields)
    {
        fields=Fields.TryGetValue(operation,out var found)?found.ToArray():null;
        return fields is not null;
    }

    private static bool Revision(string? value,long minimum,long maximum,out long revision)=>
        long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out revision)&&
        revision>=minimum&&revision<=maximum&&value==revision.ToString(CultureInfo.InvariantCulture);

    private static bool ValidCursor(string? cursor)
    {
        if(cursor is not {Length:72})return false;
        Span<byte> bytes=stackalloc byte[54];
        return Convert.TryFromBase64String(cursor,bytes,out var written)&&written==52&&
            Convert.ToBase64String(bytes[..written])==cursor;
    }

    // The same strict parser is used before the backend call and again
    // when projecting a receipt. Infrastructure independently revalidates.
    public static bool IsValidIntent(string operation,IReadOnlyDictionary<string,string> intent)=>
        TryValidateIntent(operation,intent,out _,out _);

    private static bool TryValidateIntent(string operation,IReadOnlyDictionary<string,string> intent,
        out Guid request,out long expected)
    {
        request=Guid.Empty;
        expected=0;
        if(!Fields.TryGetValue(operation,out var names)||intent.Count!=names.Length||
           names.Any(name=>!intent.ContainsKey(name)))return false;
        if(operation=="privacy/notice/catalog")
            return intent["cursor"]=="start"||ValidCursor(intent["cursor"]);
        if(!Guid.TryParseExact(intent["requestId"],"D",out request)||request==Guid.Empty)return false;
        if(operation=="privacy/notice/inspect")return true;
        if(!Revision(intent["expectedRevision"],0,long.MaxValue-1,out expected)||
           !Revision(intent["planRevision"],1,long.MaxValue,out _)||
           !Revision(intent["recipientRevision"],1,long.MaxValue,out _)||
           !Revision(intent["authorityRevision"],1,long.MaxValue,out _)||
           !Revision(intent["attestationRevision"],2,long.MaxValue,out _))return false;
        if(operation=="privacy/notice/confirm"&&
           (intent["challenge"] is not {Length:64} challenge||!challenge.All(Uri.IsHexDigit)||
            intent["code"] is not {Length:6} code||!code.All(char.IsAsciiDigit)))return false;
        return true;
    }

    private static object? ProjectInspection(C06PrivacyNoticeInspection row,DateTimeOffset now)
    {
        if(row.RequestId==Guid.Empty||!C06PrivacyRequestPolicy.IsRequest(row.Right,row.Category)||
           row.SubmittedAtUtc.Offset!=TimeSpan.Zero||row.SubmittedAtUtc<=DateTimeOffset.UnixEpoch||
           row.SubmittedAtUtc>now.AddSeconds(1)||row.ExpectedRevision<0||row.ExpectedRevision==long.MaxValue||
           row.PlanRevision<=0||row.RecipientRevision<=0||row.AuthorityRevision<=0||row.AttestationRevision<=1)return null;
        var outcome=row.Outcome switch
        {
            C06PrivacyReviewOutcome.NeedsEvidence=>"needs-evidence",
            C06PrivacyReviewOutcome.Deferred=>"deferred",
            C06PrivacyReviewOutcome.NotApplicable=>"not-applicable",
            _=>null
        };
        if(outcome is null)return null;
        return new {requestId=row.RequestId,right=row.Right,category=row.Category,submittedAtUtc=row.SubmittedAtUtc,
            expectedRevision=row.ExpectedRevision.ToString(CultureInfo.InvariantCulture),
            planRevision=row.PlanRevision.ToString(CultureInfo.InvariantCulture),
            recipientRevision=row.RecipientRevision.ToString(CultureInfo.InvariantCulture),
            authorityRevision=row.AuthorityRevision.ToString(CultureInfo.InvariantCulture),
            attestationRevision=row.AttestationRevision.ToString(CultureInfo.InvariantCulture),outcome,disposition="pending"};
    }

    public static bool TryApply(string operation,IReadOnlyDictionary<string,string> intent,
        OperationalIdentityResult result,out OperationalIdentityResult safe)
    {
        safe=new(false);
        if(!TryValidateIntent(operation,intent,out var request,out var expected))return false;
        if(!result.Allowed)return true;
        var now=DateTimeOffset.UtcNow;
        if(result.SessionIdleMinutes is not (>=5 and <=120)||result.SessionExpiresAtUtc is not {} until||
           until.Offset!=TimeSpan.Zero||until<=now)return false;
        if(operation=="privacy/notice/catalog")
        {
            if(result.Value is not C06PrivacyNoticePage page||page.Items is null||
               page.Items.Count>C06PrivacyNoticePage.PageSize||
               (page.NextCursor is not null&&(!ValidCursor(page.NextCursor)||page.Items.Count!=C06PrivacyNoticePage.PageSize||
                page.NextCursor==intent["cursor"])))return false;
            var seen=new HashSet<Guid>();var items=new List<object>(page.Items.Count);
            foreach(var item in page.Items)
            {
                if(item is null||!seen.Add(item.RequestId)||ProjectInspection(item,now) is not {} projected)return false;
                items.Add(projected);
            }
            safe=new(true,new {items,nextCursor=page.NextCursor})
                {SessionIdleMinutes=result.SessionIdleMinutes,SessionExpiresAtUtc=until};
            return true;
        }
        if(operation=="privacy/notice/inspect")
        {
            if(result.Value is not C06PrivacyNoticeInspection row||row.RequestId!=request||
               ProjectInspection(row,now) is not {} projected)return false;
            safe=new(true,projected){SessionIdleMinutes=result.SessionIdleMinutes,SessionExpiresAtUtc=until};
            return true;
        }
        if(operation=="privacy/notice/prepare")
        {
            if(result.Value is not C06PrivacyPreparation p||p.Challenge is not {Length:64}||
               !p.Challenge.All(Uri.IsHexDigit)||p.ExpiresAtUtc.Offset!=TimeSpan.Zero||
               p.ExpiresAtUtc<=now||p.ExpiresAtUtc>now.AddMinutes(5)||p.ExpiresAtUtc>until)return false;
            safe=new(true,new {challenge=p.Challenge,expiresAtUtc=p.ExpiresAtUtc})
                {SessionIdleMinutes=result.SessionIdleMinutes,SessionExpiresAtUtc=until};
            return true;
        }
        if(result.Value is not C06PrivacyNoticeReceipt receipt||receipt.RequestId!=request||
           receipt.Revision!=expected+1||receipt.PublicationId==request)return false;
        // Reuse the closed read projection, not an arbitrary serialization.
        // The resolver receives the committed structured receipt, not subject
        // identity, recipient evidence, private payload or legal fulfilment.
        return C06PrivacyNoticeHttpContract.TryApply("privacy/notice/read",intent["requestId"],result,out safe);
    }
}
