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
