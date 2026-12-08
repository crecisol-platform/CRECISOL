using Crecisol.Domain.Security;
using static Crecisol.Domain.Security.C07IncidentTransitionPolicy;

int checks=0;
var now=new DateTimeOffset(2026,12,8,11,0,0,TimeSpan.Zero);
Guid G(int n)=>new(n,0,0,new byte[8]);
void Need(bool value,string name)
{
    if(!value) throw new InvalidOperationException("C07 incident contract failed: "+name);
    checks++;
}
C07IncidentLockedSnapshot Build(C07IncidentState from,C07IncidentState to,
    C07IncidentRealm realm=C07IncidentRealm.Tenant,long version=7,
    C07IncidentScope? providedScope=null,C07IncidentReason reason=C07IncidentReason.Credential,
    string? hash=null,Guid? idempotency=null)
{
    var scope=providedScope??(realm==C07IncidentRealm.Tenant
        ?new C07IncidentScope(realm,G(1),G(2),G(3)):new C07IncidentScope(realm,null,null,G(3)));
    C07IncidentPrincipal Principal(int offset)=>new(scope.Realm,scope.TenantId,scope.BranchId,
        G(offset),G(offset+1),G(offset+2),G(offset+3),3,4,5);
    var author=Principal(10);
    var reviewer=Principal(20);
    var intent=new C07IncidentIntent(scope,author,from,to,version,2,G(30),8,idempotency??G(31),
        reason,hash??new string('a',64));
    var policy=new C07IncidentPolicyRevision(2,TimeSpan.FromMinutes(5),TimeSpan.FromMinutes(3),
        now.AddHours(-1),now.AddHours(1),true);
    C07IncidentAuthority Authority(C07IncidentPrincipal principal,C07IncidentDuty duty,Guid id,long rev)=>
        new(scope,principal,duty,to,id,rev,2,now.AddHours(-1),now.AddHours(1),true,null);
    var evidence=new C07IncidentEvidence(intent,G(40),RequiredFacts(to),now.AddSeconds(-90),true);
    var a=Authority(author,C07IncidentDuty.Author,G(30),8);
    if(!RequiresIndependentApproval(to))
        return new(new(scope,from,version),intent,policy,a,evidence,now,null,null);
    var proof=new C07IncidentMfa(intent,author,G(41),now.AddSeconds(-40));
    var reviewProof=new C07IncidentMfa(intent,reviewer,G(42),now.AddSeconds(-60));
    var approval=new C07IncidentApproval(intent,G(43),
        Authority(reviewer,C07IncidentDuty.IndependentReviewer,G(44),9),
        reviewProof,now.AddSeconds(-30),now.AddSeconds(60));
    return new(new(scope,from,version),intent,policy,a,evidence,now,proof,approval);
}
void Accept(C07IncidentLockedSnapshot s,string name)
{
    var result=Evaluate(s);
    Need(result is not null && result.Next==s.Intent.To && result.NextVersion==s.Head.Version+1,name);
}
void Reject(C07IncidentLockedSnapshot? s,string name)=>Need(Evaluate(s) is null,name);
var states=Enum.GetValues<C07IncidentState>();
foreach(var realm in Enum.GetValues<C07IncidentRealm>())
{
    for(int x=0;x<states.Length;x++)
    for(int y=0;y<states.Length;y++)
    {
        var s=Build(states[x],states[y],realm);
        if(y==x+1) Accept(s,"legal transition "+realm+" "+x);
        else Reject(s,"illegal transition "+realm+" "+x+" "+y);
    }
}
// Every fact required by each transition is individually indispensable.
for(int i=0;i<states.Length-1;i++)
{
    var s=Build(states[i],states[i+1]);
    var facts=RequiredFacts(s.Intent.To);
    for(int bit=0;bit<14;bit++)
    {
        var f=(C07IncidentFacts)(1L<<bit);
        if((facts&f)!=0) Reject(s with {Evidence=s.Evidence with {Facts=facts&~f}},
            "missing required fact "+s.Intent.To+" "+bit);
    }
}
var valid=Build(C07IncidentState.Reviewed,C07IncidentState.Closed);
var approval=valid.Approval!;
var proof=valid.AuthorProof!;
var intent=valid.Intent;
var authority=valid.AuthorAuthority;
var evidence=valid.Evidence;
var policy=valid.Policy;
var scope=intent.Scope;
var reviewer=approval.Reviewer;
var rp=approval.ReviewerProof;
Accept(valid,"valid close");
Reject(null,"null snapshot");
Reject(valid with {Head=null!},"missing head");
Reject(valid with {Intent=null!},"missing intent");
Reject(valid with {Policy=null!},"missing policy");
Reject(valid with {AuthorAuthority=null!},"missing authority");
Reject(valid with {Evidence=null!},"missing evidence");
Reject(valid with {Head=valid.Head with {Scope=scope with {TenantId=G(90)}}},"other tenant");
Reject(valid with {Head=valid.Head with {Scope=scope with {BranchId=G(90)}}},"other branch");
Reject(valid with {Head=valid.Head with {Scope=scope with {IncidentId=G(90)}}},"other incident");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,providedScope:scope with {BranchId=null}),"no branch fallback");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,providedScope:scope with {TenantId=null}),"no tenant fallback");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,providedScope:scope with {IncidentId=Guid.Empty}),"empty resource");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,providedScope:scope with {Realm=C07IncidentRealm.Platform}),"platform cannot claim tenant");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,providedScope:scope with {Realm=(C07IncidentRealm)99}),"unknown realm");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,version:0),"zero version");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,version:long.MaxValue),"version overflow");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,reason:(C07IncidentReason)99),"unknown reason");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,hash:new string('0',64)),"empty hash");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,hash:new string('A',64)),"noncanonical digest");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,hash:"not a digest"),"bad digest");
Reject(Build(C07IncidentState.Received,C07IncidentState.Triaged,idempotency:Guid.Empty),"missing idempotency key");
Reject(valid with {Head=valid.Head with {Version=6}},"stale version");
Reject(valid with {DatabaseUtc=now.ToOffset(TimeSpan.FromHours(1))},"non UTC clock");
Reject(valid with {Policy=policy with {Active=false}},"inactive policy");
Reject(valid with {Policy=policy with {Revision=3}},"stale policy revision");
Reject(valid with {Policy=policy with {UntilUtc=now}},"expired policy");
Reject(valid with {Policy=policy with {MfaMaxAge=TimeSpan.FromMinutes(6)}},"unsafe MFA window");
Reject(valid with {Policy=policy with {ApprovalMaxAge=TimeSpan.Zero}},"empty approval window");
Reject(valid with {AuthorAuthority=authority with {Active=false}},"inactive authority");
Reject(valid with {AuthorAuthority=authority with {RevokedAtUtc=now.AddMinutes(-1)}},"revoked authority");
Reject(valid with {AuthorAuthority=authority with {UntilUtc=now}},"expired authority");
Reject(valid with {AuthorAuthority=authority with {FromUtc=now.AddSeconds(1)}},"future authority");
Reject(valid with {AuthorAuthority=authority with {Revision=9}},"stale authority");
Reject(valid with {AuthorAuthority=authority with {Duty=C07IncidentDuty.IndependentReviewer}},"wrong duty");
Reject(valid with {AuthorAuthority=authority with {Target=C07IncidentState.Recovered}},"wrong target");
Reject(valid with {AuthorAuthority=authority with {Principal=intent.Author with {SessionRevision=4}}},"stale session");
Reject(valid with {AuthorAuthority=authority with {Principal=intent.Author with {AccountRevision=5}}},"stale account");
Reject(valid with {AuthorAuthority=authority with {Principal=intent.Author with {MembershipRevision=6}}},"stale membership");
Reject(valid with {Evidence=evidence with {ManifestVerified=false}},"manifest not verified");
Reject(valid with {Evidence=evidence with {EvidenceId=Guid.Empty}},"empty evidence");
Reject(valid with {Evidence=evidence with {Intent=intent with {ManifestSha256=new string('b',64)}}},"changed manifest binding");
Reject(valid with {Evidence=evidence with {VerifiedAtUtc=now.AddSeconds(1)}},"future evidence");
Reject(valid with {Evidence=evidence with {VerifiedAtUtc=now.AddHours(-2)}},"obsolete evidence");
Reject(valid with {Evidence=evidence with {Facts=evidence.Facts|(C07IncidentFacts)(1L<<50)}},"unknown evidence bit");
Reject(valid with {AuthorProof=null},"no MFA");
Reject(valid with {AuthorProof=proof with {ProofId=Guid.Empty}},"empty proof");
Reject(valid with {AuthorProof=proof with {ConsumedAtUtc=now.AddMinutes(-6)}},"expired MFA");
Reject(valid with {AuthorProof=proof with {ConsumedAtUtc=now.AddSeconds(1)}},"future MFA");
Reject(valid with {AuthorAuthority=authority with {FromUtc=now.AddSeconds(-30)}},"MFA before author authority");
Reject(valid with {Policy=policy with {FromUtc=now.AddSeconds(-20)}},"evidence and MFA before policy");
Reject(valid with {Approval=approval with {Reviewer=reviewer with {FromUtc=now.AddSeconds(-40)}}},"MFA before reviewer authority");
Reject(valid with {AuthorProof=proof with {Intent=intent with {IdempotencyKey=G(90)}}},"proof wrong intent");
Reject(valid with {AuthorProof=proof with {Principal=intent.Author with {SessionId=G(90)}}},"proof wrong session");
Reject(valid with {Approval=null},"no review");
Reject(valid with {Approval=approval with {ApprovalId=Guid.Empty}},"no approval id");
Reject(valid with {Approval=approval with {Intent=intent with {ExpectedVersion=6}}},"approval stale intent");
Reject(valid with {Approval=approval with {ExpiresAtUtc=now}},"approval expired");
Reject(valid with {Approval=approval with {ApprovedAtUtc=now.AddSeconds(1)}},"approval future");
Reject(valid with {Approval=approval with {ApprovedAtUtc=now.AddMinutes(-4)}},"old approval");
Reject(valid with {Approval=approval with {ExpiresAtUtc=now.AddHours(1)}},"oversized approval window");
Reject(valid with {Approval=approval with {ApprovedAtUtc=now.AddSeconds(-100)}},"approval before evidence");
Reject(valid with {Approval=approval with {Reviewer=reviewer with {RevokedAtUtc=now}}},"reviewer revoked");
Reject(valid with {Approval=approval with {Reviewer=reviewer with {Duty=C07IncidentDuty.Author}}},"reviewer wrong duty");
Reject(valid with {Approval=approval with {Reviewer=reviewer with {Scope=scope with {TenantId=G(90)}}}},"reviewer other tenant");
Reject(valid with {Approval=approval with {Reviewer=reviewer with {AuthorityId=authority.AuthorityId}}},"shared authority");
Reject(valid with {Approval=approval with {ReviewerProof=rp with {ProofId=proof.ProofId}}},"same MFA proof");
Reject(valid with {Approval=approval with {ReviewerProof=rp with {ConsumedAtUtc=now.AddMinutes(-6)}}},"reviewer old MFA");
Reject(valid with {Approval=approval with {ReviewerProof=rp with {ConsumedAtUtc=now.AddSeconds(-10)}}},"approval precedes proof");
// Even coherently re-bound reviewer proofs must never permit the same human/account/session.
foreach(var principal in new[]{
    reviewer.Principal with {ActorId=intent.Author.ActorId},
    reviewer.Principal with {AccountId=intent.Author.AccountId},
    reviewer.Principal with {MembershipId=intent.Author.MembershipId},
    reviewer.Principal with {SessionId=intent.Author.SessionId}})
{
    Reject(valid with {Approval=approval with {Reviewer=reviewer with {Principal=principal},
        ReviewerProof=rp with {Principal=principal}}},"reviewer aliases author");
}
var triage=Build(C07IncidentState.Received,C07IncidentState.Triaged);
Reject(triage with {Approval=approval},"unexpected approval");
Reject(triage with {AuthorProof=proof},"unexpected proof");
Need(!intent.ToString().Contains(intent.ManifestSha256,StringComparison.Ordinal),"intent redacted");
Need(!valid.ToString().Contains(intent.Author.ActorId.ToString(),StringComparison.Ordinal),"snapshot redacted");
Need(!authority.ToString().Contains(authority.AuthorityId.ToString(),StringComparison.Ordinal),"authority redacted");
Need(!approval.ToString().Contains(approval.ApprovalId.ToString(),StringComparison.Ordinal),"approval redacted");
Console.WriteLine($"PASS C07-03 incident policy: {checks} real .NET checks, 12 legal realm-specific transitions, no runtime authority or persistence claim.");
