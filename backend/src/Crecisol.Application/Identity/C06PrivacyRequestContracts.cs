namespace Crecisol.Application.Identity;

public sealed record C06PrivacyPreparation(string Challenge,DateTimeOffset ExpiresAtUtc)
{
    public override string ToString()=>"C06PrivacyPreparation[redacted]";
}
/// <summary>Own request receipt only. No subject ID, reason, legal conclusion,
/// underlying record, export, deletion capability or third-party information.</summary>
public sealed record C06PrivacyReceipt(Guid RequestId,string Right,string Category,DateTimeOffset SubmittedAtUtc)
{
    public override string ToString()=>"C06PrivacyReceipt[redacted]";
}
public sealed record C06PrivacyRequestPage(IReadOnlyList<C06PrivacyReceipt> Items,string? NextCursor)
{
    public override string ToString()=>"C06PrivacyRequestPage[redacted]";
}

/// <summary>Internal laboratory receipt of an evaluation event, not fulfilment,
/// approval to access data, or legal disposition. Never project as a final outcome.</summary>
public sealed record C06PrivacyReviewReceipt(Guid RequestId,Guid EventId,long Revision,
    Crecisol.Domain.Authorization.C06PrivacyReviewOutcome Outcome)
{
    public override string ToString()=>"C06PrivacyReviewReceipt[redacted;not_fulfilment]";
}
