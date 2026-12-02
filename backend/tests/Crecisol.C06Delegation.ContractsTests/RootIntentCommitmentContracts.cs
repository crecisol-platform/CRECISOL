using System.Security.Cryptography;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;

internal static class RootIntentCommitmentContracts
{
    internal static void Run(Action<bool,string> check)
    {
        Guid Id(byte n)=>new(Enumerable.Repeat(n,16).ToArray(),bigEndian:true);
        TenantActorId Actor(byte n)=>TenantActorId.From(Id(n));
        var now=new DateTimeOffset(2026,12,2,12,0,0,TimeSpan.Zero);
        var scope=new C06DelegationScope(TenantId.From(Id(0x11)),TenantBranchId.From(Id(0x22)),
            TenantResourceId.From(Id(0x33)),TenantRequiredAction.FromServerPolicy("identity.private.read"));
        var owner=Actor(0x44);
        var terms=new C06RootIssueTerms(2,3,4,5,1,Id(0x88),6,Actor(0x99),true,false,now.AddMinutes(30));
        var issue=new C06RootGovernanceIntent(C06RootGovernanceCommand.Issue,Id(0x66),scope,
            owner,Id(0x55),Id(0x77),0,7,now.AddMinutes(4),terms,null);
        var ceiling=new C06DelegationCeiling(scope,owner,Id(0x55),1,true,false,
            now.AddHours(-2),now.AddHours(-1),null);
        var prior=new C06OwnerRootApproval(issue.RootReference,1,ceiling,2,3,4,Id(0x88),6,
            Actor(0x99),ceiling.FromUtc,null);
        var withdraw=issue with {Command=C06RootGovernanceCommand.Withdraw,RequestId=Id(0xaa),
            ExpectedRevision=1,Issue=null,WithdrawalTarget=prior};
        var key=Enumerable.Repeat((byte)0xab,32).ToArray();
        var otherKey=Enumerable.Repeat((byte)0xac,32).ToArray();
        var issueMac=C06RootIntentCommitment.Compute(key,issue)!;
        var withdrawalMac=C06RootIntentCommitment.Compute(key,withdraw)!;
        try
        {
            // Independent Python struct + hmac vectors from synthetic fixed
            // UTC inputs; this checks the bytes, not merely determinism.
            check(Convert.ToHexString(issueMac)=="91EFDDB7D0442F60E1E9ACC2A54DB17835F6D77A3D77F178D57C331700A1F5D7",
                "root intent canonical issue HMAC vector");
            check(Convert.ToHexString(withdrawalMac)=="C16C4AFC8AF6F5B5965EA09D5D0760B0A2BDBFC732B2E4EAC8A9FD943B15F673",
                "root intent canonical withdrawal HMAC vector");
            check(!CryptographicOperations.FixedTimeEquals(issueMac,withdrawalMac),"root intent command domain separation");
            void Different(C06RootGovernanceIntent changed,byte[] baseline,string label)
            {
                var actual=C06RootIntentCommitment.Compute(key,changed);
                try{check(actual is not null&&!CryptographicOperations.FixedTimeEquals(actual,baseline),"root intent "+label);}
                finally{if(actual is not null)CryptographicOperations.ZeroMemory(actual);}
            }
            void Deny(C06RootGovernanceIntent? invalid,string label)
            {
                var actual=C06RootIntentCommitment.Compute(key,invalid);
                try{check(actual is null,"root intent invalid "+label);}
                finally{if(actual is not null)CryptographicOperations.ZeroMemory(actual);}
            }
            var stable=C06RootIntentCommitment.Compute(key,issue with {Issue=terms with {}});
            var keyed=C06RootIntentCommitment.Compute(otherKey,issue);
            try
            {
                check(stable is not null&&CryptographicOperations.FixedTimeEquals(stable,issueMac),"root intent deterministic copy");
                check(keyed is not null&&!CryptographicOperations.FixedTimeEquals(keyed,issueMac),"root intent dedicated key binding");
            }
            finally
            {
                if(stable is not null)CryptographicOperations.ZeroMemory(stable);
                if(keyed is not null)CryptographicOperations.ZeroMemory(keyed);
            }
            var issueMutations=new (C06RootGovernanceIntent Value,string Name)[]
            {
                (issue with {RequestId=Id(0x10)},"request ID"),
                (issue with {Scope=scope with {Tenant=TenantId.From(Id(0x12))}},"tenant"),
                (issue with {Scope=scope with {Branch=TenantBranchId.From(Id(0x23))}},"branch"),
                (issue with {Scope=scope with {Resource=TenantResourceId.From(Id(0x34))}},"resource"),
                (issue with {Owner=Actor(0x45)},"owner"),
                (issue with {OwnerMembershipId=Id(0x56)},"membership"),
                (issue with {RootReference=Id(0x78)},"root reference"),
                (issue with {PolicyRevision=8},"policy revision"),
                (issue with {DeadlineUtc=issue.DeadlineUtc.AddTicks(10)},"deadline microsecond"),
                (issue with {Issue=terms with {OwnerAccountRevision=3}},"owner account revision"),
                (issue with {Issue=terms with {OwnerMembershipRevision=4}},"owner membership revision"),
                (issue with {Issue=terms with {EntitlementRevision=5}},"entitlement revision"),
                (issue with {Issue=terms with {CatalogRevision=6}},"catalog revision"),
                (issue with {Issue=terms with {SourceGrantId=Id(0x89)}},"source grant"),
                (issue with {Issue=terms with {SourceGrantRevision=7}},"source grant revision"),
                (issue with {Issue=terms with {ResourceOwner=Actor(0x98)}},"resource owner"),
                (issue with {Issue=terms with {MayRevoke=true}},"revocation faculty"),
                (issue with {Issue=terms with {MayAssign=false,MayRevoke=true}},"assignment faculty"),
                (issue with {Issue=terms with {UntilUtc=terms.UntilUtc.AddTicks(10)}},"issue expiration")
            };
            foreach(var change in issueMutations)Different(change.Value,issueMac,change.Name);
            var withdrawalMutations=new (C06OwnerRootApproval Value,string Name)[]
            {
                (prior with {OwnerAccountRevision=3},"historic account revision"),
                (prior with {OwnerMembershipRevision=4},"historic membership revision"),
                (prior with {EntitlementRevision=5},"historic entitlement revision"),
                (prior with {SourceGrantId=Id(0x89)},"historic source grant"),
                (prior with {SourceGrantRevision=7},"historic source revision"),
                (prior with {ResourceOwner=Actor(0x98)},"historic resource owner"),
                (prior with {RecordedAtUtc=prior.RecordedAtUtc.AddSeconds(1)},"historic record time"),
                (prior with {ApprovedCeiling=ceiling with {MayRevoke=true}},"historic revoke faculty"),
                (prior with {ApprovedCeiling=ceiling with {MayAssign=false,MayRevoke=true}},"historic assign faculty"),
                (prior with {ApprovedCeiling=ceiling with {FromUtc=ceiling.FromUtc.AddSeconds(-1)}},"historic valid from"),
                (prior with {ApprovedCeiling=ceiling with {UntilUtc=ceiling.UntilUtc.AddSeconds(1)}},"historic valid until")
            };
            foreach(var change in withdrawalMutations)Different(withdraw with {WithdrawalTarget=change.Value},withdrawalMac,change.Name);
            var newRoot=Id(0x78);
            Different(withdraw with {RootReference=newRoot,WithdrawalTarget=prior with {Reference=newRoot}},withdrawalMac,"complete historic reference");
            var newScope=scope with {Tenant=TenantId.From(Id(0x12))};
            Different(withdraw with {Scope=newScope,WithdrawalTarget=prior with {ApprovedCeiling=ceiling with {Scope=newScope}}},
                withdrawalMac,"complete historic scope");
            Deny(null,"missing intent");
            Deny(issue with {Command=(C06RootGovernanceCommand)99},"command");
            Deny(issue with {Scope=scope with {Action=TenantRequiredAction.FromServerPolicy("cases.read")}},"unregistered action");
            Deny(issue with {RequestId=Guid.Empty},"empty request");
            Deny(issue with {RootReference=Guid.Empty},"empty root");
            Deny(issue with {OwnerMembershipId=Guid.Empty},"empty membership");
            Deny(issue with {DeadlineUtc=issue.DeadlineUtc.ToOffset(TimeSpan.FromHours(-6))},"non-UTC deadline");
            Deny(issue with {PolicyRevision=0},"zero policy revision");
            Deny(issue with {ExpectedRevision=1},"issue revision");
            Deny(issue with {WithdrawalTarget=prior},"mixed shape");
            Deny(issue with {Issue=null},"missing issuance terms");
            Deny(issue with {Issue=terms with {CeilingRevision=2}},"terminal raw ceiling");
            Deny(issue with {Issue=terms with {SourceGrantId=Guid.Empty}},"empty source");
            Deny(issue with {Issue=terms with {MayAssign=false}},"empty faculties");
            Deny(issue with {Issue=terms with {UntilUtc=default}},"missing expiry");
            Deny(withdraw with {ExpectedRevision=0},"withdrawal revision");
            Deny(withdraw with {Issue=terms},"withdrawal with issuance");
            Deny(withdraw with {WithdrawalTarget=null},"missing historic root");
            Deny(withdraw with {WithdrawalTarget=prior with {Reference=Id(0x78)}},"historic reference mismatch");
            Deny(withdraw with {WithdrawalTarget=prior with {Revision=2,WithdrawnAtUtc=now}},"terminal historic root");
            Deny(withdraw with {WithdrawalTarget=prior with {ApprovedCeiling=ceiling with {RevokedAtUtc=now}}},"revoked historic ceiling");
            Deny(withdraw with {WithdrawalTarget=prior with {ApprovedCeiling=ceiling with {Actor=Actor(0x45)}}},"historic owner mismatch");
            Deny(withdraw with {WithdrawalTarget=prior with {ApprovedCeiling=ceiling with {ActorMembershipId=Id(0x56)}}},"historic membership mismatch");
            Deny(withdraw with {WithdrawalTarget=prior with {RecordedAtUtc=ceiling.UntilUtc}},"historic time outside window");
            foreach(var badKey in new[]{new byte[32],new byte[31]})
            {
                try
                {
                    C06RootIntentCommitment.Compute(badKey,issue);
                    throw new InvalidOperationException("Unexpected root intent key accepted.");
                }
                catch(InvalidOperationException ex) when(ex.Message=="Dedicated root intent key required.")
                {check(true,"root intent invalid key rejected");}
            }
        }
        finally
        {
            foreach(var b in new[]{key,otherKey,issueMac,withdrawalMac})CryptographicOperations.ZeroMemory(b);
        }
    }
}
