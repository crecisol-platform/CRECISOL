using System.Globalization;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;

namespace Crecisol.Api.Contracts;

/// <summary>Separate local-only resolver and subject transports for exact own membership.
/// Syntax is reused, never authority. Resolver receives receipt only;
/// subject receives bounded metadata and never internal proof values.</summary>
public static class C06PrivacyIdentityMembershipAccessHttpContract
{
    private const string Prefix="privacy/identity-membership-access/";
    private static readonly string[] Commands=["catalog","inspect","prepare","confirm"];
    private const string Read=Prefix+"read";
    public static IReadOnlyCollection<string> Operations=>Commands.Select(c=>Prefix+c).Append(Read).ToArray();
    public static bool EnabledFor(string operation)=>Operations.Contains(operation,StringComparer.Ordinal)&&
        Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED")=="true"&&
        Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_ACCESS_LAB_ENABLED")=="true"&&
        Environment.GetEnvironmentVariable(operation==Read?"CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_READ_HTTP_LAB_ENABLED":"CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_RESOLVER_HTTP_LAB_ENABLED")=="true";
    private static string? SyntaxOperation(string operation)=>
        operation!=Read&&Operations.Contains(operation,StringComparer.Ordinal)?"privacy/notice/"+operation[Prefix.Length..]:null;
    public static bool TryFields(string operation,out string[]? fields)
    {
        if(operation==Read){fields=["requestId"];return true;}
        fields=null;
        return SyntaxOperation(operation) is {} syntax&&C06PrivacyNoticeWriteHttpContract.TryFields(syntax,out fields);
    }
    public static bool IsValidIntent(string operation,IReadOnlyDictionary<string,string> fields)=>
        operation==Read?fields.Count==1&&fields.TryGetValue("requestId",out var raw)&&
            Guid.TryParseExact(raw,"D",out var id)&&id!=Guid.Empty:
        SyntaxOperation(operation) is {} syntax&&C06PrivacyNoticeWriteHttpContract.IsValidIntent(syntax,fields);
    private static bool Utc(DateTimeOffset value)=>value.Offset==TimeSpan.Zero&&value>DateTimeOffset.UnixEpoch;
    private static bool ValidPublication(C06IdentityMembershipAccessPublication publication,Guid request,DateTimeOffset now)=>
        publication.RequestId==request&&publication.PublicationId!=Guid.Empty&&publication.PublicationId!=request&&
        publication.Revision>0&&Utc(publication.RecordedAtUtc)&&publication.RecordedAtUtc<=now.AddSeconds(1);
    private static object? Project(C06PrivacyNoticeInspection row,DateTimeOffset now)
    {
        if(row.RequestId==Guid.Empty||row.Right!="access"||row.Category!="identity"||
           row.Outcome!=C06PrivacyReviewOutcome.FurtherReview||row.SubmittedAtUtc.Offset!=TimeSpan.Zero||
           row.SubmittedAtUtc<=DateTimeOffset.UnixEpoch||row.SubmittedAtUtc>now.AddSeconds(1)||
           row.ExpectedRevision<0||row.ExpectedRevision==long.MaxValue||row.PlanRevision<=0||
           row.RecipientRevision<=0||row.AuthorityRevision<=0||row.AttestationRevision<=1)return null;
        return new {requestId=row.RequestId,right=row.Right,category=row.Category,submittedAtUtc=row.SubmittedAtUtc,
            expectedRevision=row.ExpectedRevision.ToString(CultureInfo.InvariantCulture),
            planRevision=row.PlanRevision.ToString(CultureInfo.InvariantCulture),
            recipientRevision=row.RecipientRevision.ToString(CultureInfo.InvariantCulture),
            authorityRevision=row.AuthorityRevision.ToString(CultureInfo.InvariantCulture),
            attestationRevision=row.AttestationRevision.ToString(CultureInfo.InvariantCulture),
            outcome="further-review",disposition="pending"};
    }
    public static bool TryApply(string operation,IReadOnlyDictionary<string,string> fields,
        OperationalIdentityResult result,out OperationalIdentityResult safe)
    {
        safe=new(false);
        if(!IsValidIntent(operation,fields))return false;
        if(!result.Allowed)return true;
        var now=DateTimeOffset.UtcNow;
        if(result.SessionIdleMinutes is not (>=5 and <=120)||result.SessionExpiresAtUtc is not {} until||
           until.Offset!=TimeSpan.Zero||until<=now)return false;
        if(operation==Prefix+"prepare")
            return C06PrivacyNoticeWriteHttpContract.TryApply("privacy/notice/prepare",fields,result,out safe);
        object projection;
        if(operation==Prefix+"catalog")
        {
            if(result.Value is not C06PrivacyNoticePage page||page.Items is null||page.Items.Count>C06PrivacyNoticePage.PageSize||
               (page.NextCursor is not null&&(page.Items.Count!=C06PrivacyNoticePage.PageSize||page.NextCursor=="start"||page.NextCursor==fields["cursor"]||
                !IsValidIntent(operation,new Dictionary<string,string>{{"cursor",page.NextCursor}}))))return false;
            var seen=new HashSet<Guid>();var items=new List<object>(page.Items.Count);
            foreach(var item in page.Items)
            {
                if(item is null||!seen.Add(item.RequestId)||Project(item,now) is not {} row)return false;
                items.Add(row);
            }
            projection=new {items,nextCursor=page.NextCursor};
        }
        else
        {
            var request=Guid.ParseExact(fields["requestId"],"D");
            if(operation==Prefix+"inspect")
            {
                if(result.Value is not C06PrivacyNoticeInspection row||row.RequestId!=request||Project(row,now) is not {} item)return false;
                projection=item;
            }
            else if(operation==Prefix+"confirm")
            {
                if(result.Value is not C06IdentityMembershipAccessPublication receipt||!ValidPublication(receipt,request,now)||
                   receipt.Revision!=long.Parse(fields["expectedRevision"],CultureInfo.InvariantCulture)+1)return false;
                projection=new {requestId=request,publicationId=receipt.PublicationId,
                    revision=receipt.Revision.ToString(CultureInfo.InvariantCulture),recordedAtUtc=receipt.RecordedAtUtc,
                    status="category-action-recorded",disposition="pending",effect="identity-membership-access"};
            }
            else if(operation==Read)
            {
                if(result.Value is not C06IdentityMembershipAccessProjection data||data.Publication is not {} published||
                   !ValidPublication(published,request,now)||data.RoleCode is not {Length:>=1 and <=64}||
                   !data.RoleCode.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.')||
                   data.ProfileKind is <1 or >3||
                   !Utc(data.GrantedAtUtc)||data.GrantedAtUtc>now||!Utc(data.ExpiresAtUtc)||data.ExpiresAtUtc<=now||
                   !Utc(data.ChangedAtUtc)||data.ChangedAtUtc>now||
                   !Utc(data.AccountCreatedAtUtc)||data.AccountCreatedAtUtc>now||
                   !Utc(data.MailboxVerifiedAtUtc)||data.MailboxVerifiedAtUtc>now)return false;
                projection=new {requestId=request,publicationId=published.PublicationId,
                    revision=published.Revision.ToString(CultureInfo.InvariantCulture),recordedAtUtc=published.RecordedAtUtc,
                    roleCode=data.RoleCode,profileKind=data.ProfileKind,grantedAtUtc=data.GrantedAtUtc,
                    expiresAtUtc=data.ExpiresAtUtc,changedAtUtc=data.ChangedAtUtc,
                    accountCreatedAtUtc=data.AccountCreatedAtUtc,mailboxVerifiedAtUtc=data.MailboxVerifiedAtUtc,
                    disposition="pending",effect="identity-membership-access"};
            }
            else return false;
        }
        safe=new(true,projection){SessionIdleMinutes=result.SessionIdleMinutes,SessionExpiresAtUtc=until};
        return true;
    }
}
