namespace Crecisol.Application.Identity;

// Closed, redacted internal receipts. These values are evidence of a
// completed workflow, never a grant or an independent authorization source.
public sealed record C06OwnerAdminPreparation(string Challenge,DateTimeOffset ExpiresAtUtc)
{
    public override string ToString()=>"C06OwnerAdminPreparation[redacted;not_authorization]";
}
public sealed record C06OwnerRoleReceipt(Guid RoleId,string Revision,string Status)
{
    public override string ToString()=>"C06OwnerRoleReceipt[redacted;not_authorization]";
}
public sealed record C06OwnerCeilingReceipt(Guid EventId,string Revision,string Status)
{
    public override string ToString()=>"C06OwnerCeilingReceipt[redacted;not_authorization]";
}

// Only authorized exact role intents, never a directory of approvals or
// people. References are selectors, not secrets, credentials or grants.
public sealed record C06OwnerRoleChoice(Guid AuthorityId,Guid ApprovalReference,string AuthorityRevision,
    string EntitlementRevision,Guid RoleId,string RoleCode,string Command,string ExpectedRevision)
{
    public override string ToString()=>"C06OwnerRoleChoice[redacted;not_authorization]";
}
public sealed record C06OwnerRoleCatalog(IReadOnlyList<C06OwnerRoleChoice> Items)
{
    public override string ToString()=>"C06OwnerRoleCatalog[redacted;not_authorization]";
}

// Exact authorized ceiling intent; never a standing permission. Opaque
// technical references are returned solely to an authorized owner.
public sealed record C06OwnerCeilingChoice(Guid AuthorityId,Guid ApprovalReference,string AuthorityRevision,
    string EntitlementRevision,string Command,string ExpectedRevision,Guid BranchId,Guid ResourceId,Guid MembershipId,
    string MembershipRevision,string AccountRevision,string MayAssign,string MayRevoke,string ExpiresAtUtc,
    string RootApprovalReference,string SourceGrantId,string SourceRevision,string PriorIssueEventId)
{
    public override string ToString()=>"C06OwnerCeilingChoice[redacted;not_authorization]";
}
public sealed record C06OwnerCeilingCatalog(IReadOnlyList<C06OwnerCeilingChoice> Items,string? NextCursor)
{
    public override string ToString()=>"C06OwnerCeilingCatalog[redacted;not_authorization]";
}
