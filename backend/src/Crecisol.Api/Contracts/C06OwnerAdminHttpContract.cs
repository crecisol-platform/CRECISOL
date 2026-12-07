using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;

namespace Crecisol.Api.Contracts;

/// <summary>Closed OWNER administration laboratory transport. No normative
/// action or permission is activated. Each writer and the independent HTTP
/// gate must both be enabled; authentication and authority remain in backend.
/// </summary>
public static class C06OwnerAdminHttpContract
{
    private static readonly string[] RoleIntent=["authorityId","approvalReference","authorityRevision","entitlementRevision",
        "roleId","roleCode","command","expectedRevision"];
    private static readonly string[] CeilingIntent=["authorityId","approvalReference","authorityRevision","entitlementRevision",
        "command","expectedRevision","branchId","resourceId","membershipId","membershipRevision","accountRevision",
        "mayAssign","mayRevoke","expiresAtUtc","rootApprovalReference","sourceGrantId","sourceRevision","priorIssueEventId"];
    private static readonly IReadOnlyDictionary<string,string[]> Fields=new Dictionary<string,string[]>(StringComparer.Ordinal)
    {
        ["owner/roles/catalog"]=["roleCode"],
        ["owner/roles/prepare"]=RoleIntent,
        ["owner/roles/confirm"]=[..RoleIntent,"challenge","code"],
        ["owner/ceilings/catalog"]=["cursor"],
        ["owner/ceilings/prepare"]=CeilingIntent,
        ["owner/ceilings/confirm"]=[..CeilingIntent,"challenge","code"]
    };
    public static IReadOnlyCollection<string> Operations=>Fields.Keys.ToArray();
    public static bool EnabledFor(string operation)=>
        Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED")=="true" &&
        (operation switch
        {
            "owner/roles/catalog" or "owner/roles/prepare" or "owner/roles/confirm"=>Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED")=="true",
            "owner/ceilings/catalog" or "owner/ceilings/prepare" or "owner/ceilings/confirm"=>Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED")=="true",
            _=>false
        });
    public static bool TryFields(string operation,out string[]? fields)
    {
        fields=Fields.TryGetValue(operation,out var found)?found.ToArray():null;
        return fields is not null;
    }

    // Empty request preserves the predefined catalogue; a custom request
    // is a single exact identifier, never a prefix search or a directory.
    public static bool IsValidCatalogRequest(IReadOnlyDictionary<string,string> fields)=>
        fields.Count==0||(fields.Count==1&&fields.TryGetValue("roleCode",out var code)&&
            C06RegisteredRoleCode.IsCustom(code));

    private static bool PositiveRevision(string? value)=>
        value is not null&&long.TryParse(value,System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out var parsed)&&parsed>0&&
            value==parsed.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static bool NonEmptyKey(string? value)=>Guid.TryParseExact(value,"D",out var id)&&id!=Guid.Empty;
    private static bool CeilingCursor(string value)
    {
        if(value.Length!=112)return false;
        try
        {
            var envelope=Convert.FromBase64String(value);
            return envelope.Length==84&&Convert.ToBase64String(envelope)==value;
        }
        catch(FormatException){return false;}
    }

    public static bool TryApply(string operation,IReadOnlyDictionary<string,string> intent,
        OperationalIdentityResult result,out OperationalIdentityResult safe)
    {
        safe=new(false);
        if(!Fields.TryGetValue(operation,out var names))return false;
        if(operation=="owner/roles/catalog")
        {
            if(!IsValidCatalogRequest(intent))return false;
        }
        else if(intent.Count!=names.Length||names.Any(n=>!intent.ContainsKey(n)))return false;
        if(!result.Allowed)return true;
        if(result.SessionIdleMinutes is not (>=5 and <=120)||
           result.SessionExpiresAtUtc is not {} sessionUntil||sessionUntil.Offset!=TimeSpan.Zero)return false;
        if(operation=="owner/roles/catalog")
        {
            var requested=intent.TryGetValue("roleCode",out var code)?code:null;
            if(result.Value is not C06OwnerRoleCatalog catalog||catalog.Items is null||catalog.Items.Count>3||
               (requested is not null&&catalog.Items.Count>1))return false;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            var ids=new HashSet<Guid>();
            var items=new List<object>(catalog.Items.Count);
            foreach(var item in catalog.Items)
            {
                if(item is null||item.AuthorityId==Guid.Empty||item.ApprovalReference==Guid.Empty||
                   item.AuthorityId==item.ApprovalReference||item.RoleId==Guid.Empty||!ids.Add(item.RoleId)||
                   item.AuthorityRevision!="1"||!PositiveRevision(item.EntitlementRevision)||
                   !(requested is null?C06RegisteredRoleCode.IsBuiltIn(item.RoleCode):item.RoleCode==requested)||
                   !seen.Add(item.RoleCode)||item.Command is not ("create" or "retire")||
                   item.ExpectedRevision!=(item.Command=="create"?"0":"1"))return false;
                items.Add(new {authorityId=item.AuthorityId,approvalReference=item.ApprovalReference,
                    authorityRevision=item.AuthorityRevision,entitlementRevision=item.EntitlementRevision,
                    roleId=item.RoleId,roleCode=item.RoleCode,command=item.Command,expectedRevision=item.ExpectedRevision});
            }
            safe=new(true,new {items}){SessionExpiresAtUtc=sessionUntil,SessionIdleMinutes=result.SessionIdleMinutes};
            return true;
        }
        if(operation=="owner/ceilings/catalog")
        {
            if(result.Value is not C06OwnerCeilingCatalog catalog||catalog.Items is null||catalog.Items.Count>8||
               (catalog.NextCursor is not null&&(catalog.Items.Count!=8||!CeilingCursor(catalog.NextCursor))))return false;
            var seen=new HashSet<(Guid,Guid,Guid)>();
            var items=new List<object>(catalog.Items.Count);
            foreach(var item in catalog.Items)
            {
                if(item is null||item.AuthorityId==Guid.Empty||item.ApprovalReference==Guid.Empty||
                   item.AuthorityId==item.ApprovalReference||item.BranchId==Guid.Empty||item.ResourceId==Guid.Empty||
                   item.MembershipId==Guid.Empty||!seen.Add((item.BranchId,item.ResourceId,item.MembershipId))||
                   item.AuthorityRevision!="1"||!PositiveRevision(item.EntitlementRevision)||
                   !PositiveRevision(item.MembershipRevision)||!PositiveRevision(item.AccountRevision)||
                   item.MayAssign is not ("true" or "false")||item.MayRevoke is not ("true" or "false"))return false;
                if(item.Command=="issue")
                {
                    if(item.ExpectedRevision!="0"||(item.MayAssign=="false"&&item.MayRevoke=="false")||
                       !NonEmptyKey(item.RootApprovalReference)||!NonEmptyKey(item.SourceGrantId)||
                       !PositiveRevision(item.SourceRevision)||item.PriorIssueEventId!="none"||
                       !DateTimeOffset.TryParseExact(item.ExpiresAtUtc,"O",System.Globalization.CultureInfo.InvariantCulture,
                           System.Globalization.DateTimeStyles.None,out var expiry)||expiry.Offset!=TimeSpan.Zero||
                       expiry.Ticks%10!=0||expiry<=DateTimeOffset.UtcNow)return false;
                }
                else if(item.Command!="revoke"||item.ExpectedRevision!="1"||item.MayAssign!="false"||item.MayRevoke!="false"||
                    item.ExpiresAtUtc!="none"||item.RootApprovalReference!="none"||item.SourceGrantId!="none"||
                    item.SourceRevision!="0"||!NonEmptyKey(item.PriorIssueEventId))return false;
                items.Add(new {authorityId=item.AuthorityId,approvalReference=item.ApprovalReference,
                    authorityRevision=item.AuthorityRevision,entitlementRevision=item.EntitlementRevision,
                    command=item.Command,expectedRevision=item.ExpectedRevision,branchId=item.BranchId,resourceId=item.ResourceId,
                    membershipId=item.MembershipId,membershipRevision=item.MembershipRevision,accountRevision=item.AccountRevision,
                    mayAssign=item.MayAssign,mayRevoke=item.MayRevoke,expiresAtUtc=item.ExpiresAtUtc,
                    rootApprovalReference=item.RootApprovalReference,sourceGrantId=item.SourceGrantId,sourceRevision=item.SourceRevision,
                    priorIssueEventId=item.PriorIssueEventId});
            }
            safe=new(true,new {items,nextCursor=catalog.NextCursor}){SessionExpiresAtUtc=sessionUntil,SessionIdleMinutes=result.SessionIdleMinutes};
            return true;
        }
        object value;
        var command=intent["command"];
        bool role=operation is "owner/roles/prepare" or "owner/roles/confirm";
        if(role?command is not ("create" or "retire"):command is not ("issue" or "revoke"))return false;
        if(intent["expectedRevision"]!=(command is "create" or "issue"?"0":"1"))return false;
        if(operation is "owner/roles/prepare" or "owner/ceilings/prepare")
        {
            var now=DateTimeOffset.UtcNow;
            if(result.Value is not C06OwnerAdminPreparation proof||
               proof.Challenge is not {Length:64}||!proof.Challenge.All(Uri.IsHexDigit)||
               proof.ExpiresAtUtc.Offset!=TimeSpan.Zero||proof.ExpiresAtUtc<=now||
               proof.ExpiresAtUtc>now.AddMinutes(5)||proof.ExpiresAtUtc>sessionUntil)return false;
            value=new {challenge=proof.Challenge,expiresAtUtc=proof.ExpiresAtUtc};
        }
        else if(role)
        {
            if(result.Value is not C06OwnerRoleReceipt receipt||
               !Guid.TryParseExact(intent["roleId"],"D",out var roleId)||roleId==Guid.Empty||
               receipt.RoleId!=roleId||receipt.Revision!=(command=="create"?"1":"2")||
               receipt.Status!=(command=="create"?"created":"retired"))return false;
            value=new {roleId=receipt.RoleId,revision=receipt.Revision,status=receipt.Status};
        }
        else
        {
            if(result.Value is not C06OwnerCeilingReceipt receipt||receipt.EventId==Guid.Empty||
               receipt.Revision!=(command=="issue"?"1":"2")||
               receipt.Status!=(command=="issue"?"issued":"revoked"))return false;
            value=new {eventId=receipt.EventId,revision=receipt.Revision,status=receipt.Status};
        }
        safe=new(true,value){SessionExpiresAtUtc=sessionUntil,SessionIdleMinutes=result.SessionIdleMinutes};
        return true;
    }
}
