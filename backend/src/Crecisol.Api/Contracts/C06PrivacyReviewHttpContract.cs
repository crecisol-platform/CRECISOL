using System.Globalization;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;

namespace Crecisol.Api.Contracts;

/// <summary>Independent local review overlay; no normative grant or
/// disposition. Only projected metadata and operation-bound receipts.</summary>
public static class C06PrivacyReviewHttpContract
{
    private static readonly IReadOnlyDictionary<string,string[]> Fields=new Dictionary<string,string[]>(StringComparer.Ordinal)
    {
        ["privacy/review/catalog"]=["cursor"],
        ["privacy/review/inspect"]=["requestId"],
        ["privacy/review/prepare"]=["requestId","command","expectedRevision","policyRevision","basisRevision","authorityRevision","outcome"],
        ["privacy/review/confirm"]=["requestId","command","expectedRevision","policyRevision","basisRevision","authorityRevision","outcome","challenge","code"]
    };
    public static bool Enabled=>Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED")=="true";
    public static IReadOnlyCollection<string> Operations=>Fields.Keys.ToArray();
    public static bool TryFields(string operation,out string[]? fields)
    {
        fields=Fields.TryGetValue(operation,out var found)?found.ToArray():null;
        return fields is not null;
    }
    private static string Revision(long n)=>n.ToString(CultureInfo.InvariantCulture);
    private static string? Outcome(C06PrivacyReviewOutcome o)=>o switch
    {
        C06PrivacyReviewOutcome.NeedsEvidence=>"needs-evidence",
        C06PrivacyReviewOutcome.Deferred=>"deferred",
        C06PrivacyReviewOutcome.NotApplicable=>"not-applicable",
        C06PrivacyReviewOutcome.FurtherReview=>"further-review",_=>null
    };
    private static string? Command(C06PrivacyReviewCommand c)=>c switch
    {
        C06PrivacyReviewCommand.Assess=>"assess",C06PrivacyReviewCommand.Attest=>"attest",_=>null
    };
    private static object? Inspection(C06PrivacyReviewInspection? r)
    {
        if(r is null||r.RequestId==Guid.Empty||!C06PrivacyRequestPolicy.IsRequest(r.Right,r.Category)||
           r.SubmittedAtUtc.Offset!=TimeSpan.Zero||r.SubmittedAtUtc<=DateTimeOffset.UnixEpoch||
           r.SubmittedAtUtc>DateTimeOffset.UtcNow.AddSeconds(1)||r.ExpectedRevision<0||r.ExpectedRevision==long.MaxValue||
           r.PolicyRevision<=0||r.BasisRevision<=0||r.AuthorityRevision<=0||
           Command(r.Command) is not { } command||Outcome(r.Outcome) is not { } outcome||
           (r.Command==C06PrivacyReviewCommand.Attest&&r.ExpectedRevision==0)||
           (r.Command==C06PrivacyReviewCommand.Assess&&r.ExpectedRevision>long.MaxValue-2))return null;
        return new {requestId=r.RequestId,right=r.Right,category=r.Category,submittedAtUtc=r.SubmittedAtUtc,
            command,expectedRevision=Revision(r.ExpectedRevision),policyRevision=Revision(r.PolicyRevision),
            basisRevision=Revision(r.BasisRevision),authorityRevision=Revision(r.AuthorityRevision),outcome};
    }
    private static bool ValidCursor(string? cursor)
    {
        if(cursor is null)return true;
        if(cursor.Length!=72)return false;
        Span<byte> bytes=stackalloc byte[54];
        return Convert.TryFromBase64String(cursor,bytes,out var written)&&written==52&&
            Convert.ToBase64String(bytes[..written])==cursor;
    }
    public static bool TryApply(string operation,OperationalIdentityResult result,out OperationalIdentityResult safe)
    {
        safe=new(false);
        if(!Fields.ContainsKey(operation))return false;
        if(!result.Allowed)return true;
        if(result.SessionIdleMinutes is not (>=5 and <=120)||
           result.SessionExpiresAtUtc is not { } until||until.Offset!=TimeSpan.Zero)return false;
        object? value;
        if(operation=="privacy/review/catalog")
        {
            if(result.Value is not C06PrivacyReviewPage page||page.Items is null||page.Items.Count>8||
               !ValidCursor(page.NextCursor))return false;
            var rows=new List<object>(page.Items.Count);var seen=new HashSet<Guid>();
            foreach(var row in page.Items)
            {
                var projected=Inspection(row);
                if(projected is null||!seen.Add(row.RequestId))return false;
                rows.Add(projected);
            }
            value=new {items=rows,nextCursor=page.NextCursor};
        }
        else if(operation=="privacy/review/inspect")
        {
            value=Inspection(result.Value as C06PrivacyReviewInspection);
            if(value is null)return false;
        }
        else if(operation=="privacy/review/prepare")
        {
            if(result.Value is not C06PrivacyPreparation p||p.Challenge is not {Length:64}||!p.Challenge.All(Uri.IsHexDigit)||
               p.ExpiresAtUtc.Offset!=TimeSpan.Zero||p.ExpiresAtUtc<=DateTimeOffset.UtcNow||
               p.ExpiresAtUtc>DateTimeOffset.UtcNow.AddMinutes(5)||p.ExpiresAtUtc>until)return false;
            value=new {challenge=p.Challenge,expiresAtUtc=p.ExpiresAtUtc};
        }
        else
        {
            if(result.Value is not C06PrivacyReviewReceipt r||r.RequestId==Guid.Empty||r.EventId==Guid.Empty||
               r.Revision<=0||Outcome(r.Outcome) is not { } outcome)return false;
            value=new {requestId=r.RequestId,eventId=r.EventId,revision=Revision(r.Revision),outcome,
                status="evaluation-recorded",disposition="pending"};
        }
        safe=new(true,value){SessionIdleMinutes=result.SessionIdleMinutes,SessionExpiresAtUtc=until};
        return true;
    }
}
