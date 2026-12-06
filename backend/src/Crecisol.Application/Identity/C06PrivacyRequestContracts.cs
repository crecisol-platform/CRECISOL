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

/// <summary>Laboratory receipt of an evaluation event, not fulfilment,
/// approval to access data, or legal disposition. Never project as a final outcome.</summary>
public sealed record C06PrivacyReviewReceipt(Guid RequestId,Guid EventId,long Revision,
    Crecisol.Domain.Authorization.C06PrivacyReviewOutcome Outcome)
{
    public override string ToString()=>"C06PrivacyReviewReceipt[redacted;not_fulfilment]";
}

/// <summary>Server-derived candidate for one review operation. No private
/// content, subject/reviewer identifiers, legal references or grant.</summary>
public sealed record C06PrivacyReviewInspection(Guid RequestId,string Right,string Category,DateTimeOffset SubmittedAtUtc,
    Crecisol.Domain.Authorization.C06PrivacyReviewCommand Command,long ExpectedRevision,long PolicyRevision,
    long BasisRevision,long AuthorityRevision,Crecisol.Domain.Authorization.C06PrivacyReviewOutcome Outcome)
{
    public override string ToString()=>"C06PrivacyReviewInspection[redacted;not_a_grant]";
}
public sealed record C06PrivacyReviewPage(IReadOnlyList<C06PrivacyReviewInspection> Items,string? NextCursor)
{
    public override string ToString()=>"C06PrivacyReviewPage[redacted]";
}

/// <summary>Protected structured notice record. Not a category effect,
/// legal fulfilment, external delivery or proof that the subject read it.</summary>
public sealed record C06PrivacyNoticeReceipt(Guid RequestId,Guid PublicationId,long Revision,
    Crecisol.Domain.Authorization.C06PrivacyResolutionStatus Status,DateTimeOffset RecordedAtUtc)
{
    public override string ToString()=>"C06PrivacyNoticeReceipt[redacted;not_legal_fulfilment]";
}

/// <summary>Exact current, server-verified notice preparation metadata.
/// No subject identity, authority identifiers, proof, or permission.</summary>
public sealed record C06PrivacyNoticeInspection(Guid RequestId,string Right,string Category,DateTimeOffset SubmittedAtUtc,
    long ExpectedRevision,long PlanRevision,long RecipientRevision,long AuthorityRevision,long AttestationRevision,
    Crecisol.Domain.Authorization.C06PrivacyReviewOutcome Outcome)
{
    public override string ToString()=>"C06PrivacyNoticeInspection[redacted;not_a_grant]";
}

/// <summary>Bounded, fully authorized resolver choices, not grants or totals.</summary>
public sealed record C06PrivacyNoticePage(IReadOnlyList<C06PrivacyNoticeInspection> Items,string? NextCursor)
{
    public const int PageSize=3;
    public override string ToString()=>"C06PrivacyNoticePage[redacted;not_a_grant]";
}

/// <summary>Internal access publication receipt, not legal closure.</summary>
public sealed record C06ProfileAccessPublication(Guid RequestId,Guid PublicationId,long Revision,DateTimeOffset RecordedAtUtc)
{
    public override string ToString()=>"C06ProfileAccessPublication[redacted]";
}
/// <summary>Actual subject-only projection of the exact approved profile version.</summary>
public sealed record C06ProfileAccessProjection(C06ProfileAccessPublication Publication,string DisplayName,
    string Language,string TimeZone,string? PhotoPngBase64)
{
    public override string ToString()=>"C06ProfileAccessProjection[redacted]";
}

/// <summary>Category-specific immutable receipt; contains no profile value,
/// authority, proof, or assertion of final legal disposition.</summary>
public sealed record C06ProfileRectificationPublication(Guid RequestId,Guid PublicationId,long Revision,DateTimeOffset RecordedAtUtc)
{
    public override string ToString()=>"C06ProfileRectificationPublication[redacted;not_legal_fulfilment]";
}

/// <summary>Immutable photo minimization receipt, no photo or private values,
/// no assertion of purge, legal closure, or general deletion capability.</summary>
public sealed record C06ProfilePhotoMinimizationPublication(Guid RequestId,Guid PublicationId,long Revision,DateTimeOffset RecordedAtUtc)
{
    public override string ToString()=>"C06ProfilePhotoMinimizationPublication[redacted;not_legal_fulfilment]";
}

/// <summary>Immutable optional-photo restriction receipt; no private data,
/// authorization grant, deletion claim or final legal disposition.</summary>
public sealed record C06ProfilePhotoRestrictionPublication(Guid RequestId,Guid PublicationId,long Revision,DateTimeOffset RecordedAtUtc)
{
    public override string ToString()=>"C06ProfilePhotoRestrictionPublication[redacted;not_legal_fulfilment]";
}

/// <summary>Exact identity membership access publication, not a legal closure or grant.</summary>
public sealed record C06IdentityMembershipAccessPublication(Guid RequestId,Guid PublicationId,long Revision,DateTimeOffset RecordedAtUtc)
{
    public override string ToString()=>"C06IdentityMembershipAccessPublication[redacted;not_legal_fulfilment]";
}
/// <summary>Closed subject-only metadata; no credential or other membership identifiers.</summary>
public sealed record C06IdentityMembershipAccessProjection(C06IdentityMembershipAccessPublication Publication,
    string RoleCode,int ProfileKind,DateTimeOffset GrantedAtUtc,DateTimeOffset ExpiresAtUtc,
    DateTimeOffset ChangedAtUtc,DateTimeOffset AccountCreatedAtUtc,DateTimeOffset MailboxVerifiedAtUtc)
{
    public override string ToString()=>"C06IdentityMembershipAccessProjection[redacted]";
}
