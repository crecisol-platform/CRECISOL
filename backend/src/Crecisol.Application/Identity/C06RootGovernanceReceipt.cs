namespace Crecisol.Application.Identity;

// Closed application receipt; no bearer, factor, authority reference or
// private resource content. A terminal receipt means committed DB state.
public sealed record C06RootGovernanceReceipt(Guid? ChallengeId,bool ProposalRecorded,
    Guid? RootReference,long? RootRevision)
{
    public override string ToString()=>"C06RootGovernanceReceipt[redacted]";
}
