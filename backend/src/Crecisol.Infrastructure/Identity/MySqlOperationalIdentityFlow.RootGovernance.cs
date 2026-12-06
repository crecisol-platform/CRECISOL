using System.Net;
using System.Security.Cryptography;
using Crecisol.Application.Identity;
using Crecisol.Infrastructure.Authorization;
using MySqlConnector;

namespace Crecisol.Infrastructure.Identity;

public sealed partial class MySqlOperationalIdentityFlow
{
    private readonly byte[][]? rootGovernanceKeys;

    private MySqlOperationalIdentityFlow(string trustedDsn,byte[] tokenKey,byte[] encryptionKey,byte[] loginKey,
        IOperationalIdentityCrypto crypto,IOperationalPasskeyCrypto passkeys,byte[] mailboxHmacKey,
        byte[] factorCommitmentKey,byte[] rootIntentKey)
        :this(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey)
    {
        try
        {
            var cfg=new MySqlConnectionStringBuilder(trustedDsn);
            if(cfg.Server!="127.0.0.1"||cfg.Port is 0 or 3306||cfg.Database!="crecisol_c05"||
               cfg.UserID!="c06_root_mfa_test")
                throw new InvalidOperationException("Disposable root governance laboratory principal required.");
            byte[][] all=[this.tokenKey,this.encryptionKey,this.loginKey,this.mailboxHmacKey,factorCommitmentKey,rootIntentKey];
            if(all.Any(k=>k is not {Length:32}||k.AsSpan().IndexOfAnyExcept((byte)0)<0))
                throw new InvalidOperationException("Protected root governance keys required.");
            for(int i=0;i<all.Length;i++)
                for(int j=0;j<i;j++)
                    if(CryptographicOperations.FixedTimeEquals(all[i],all[j]))
                        throw new InvalidOperationException("Root governance key purposes must be independent.");
            rootGovernanceKeys=[factorCommitmentKey.ToArray(),rootIntentKey.ToArray()];
        }
        catch{Dispose();throw;}
    }

    // Explicit laboratory composition; no default DI or production principal.
    public static MySqlOperationalIdentityFlow CreateRootGovernanceLab(string trustedDsn,byte[] tokenKey,
        byte[] encryptionKey,byte[] loginKey,IOperationalIdentityCrypto crypto,IOperationalPasskeyCrypto passkeys,
        byte[] mailboxHmacKey,byte[] factorCommitmentKey,byte[] rootIntentKey)=>
        new(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey,factorCommitmentKey,rootIntentKey);

    private void DisposeRootGovernanceKeys()
    {
        if(rootGovernanceKeys is not null)
            foreach(var key in rootGovernanceKeys)CryptographicOperations.ZeroMemory(key);
    }

    private async Task<OperationalIdentityResult> C06RootGovernance(OperationalIdentityRequest r,CancellationToken ct)
    {
        if(rootGovernanceKeys is not {Length:2} keys||r.Host!="platform-admin.example.test"||
           !IPAddress.TryParse(r.Peer,out var peer)||
           !IPAddress.IsLoopback(peer.IsIPv4MappedToIPv6?peer.MapToIPv4():peer)||
           r.Bearer is not {Length:64} bearer||!bearer.All(Uri.IsHexDigit))return new(false);
        var operation=r.Operation switch
        {
            "platform/root-governance/proposal/prepare"=>C06RootFlowOperation.PrepareProposal,
            "platform/root-governance/proposal/confirm"=>C06RootFlowOperation.ConfirmProposal,
            "platform/root-governance/ratification/prepare"=>C06RootFlowOperation.PrepareRatification,
            "platform/root-governance/ratification/confirm"=>C06RootFlowOperation.ConfirmRatification,
            _=>(C06RootFlowOperation)0
        };
        if(!Enum.IsDefined(operation)||!r.Fields.TryGetValue("requestId",out var requestText)||
           !Guid.TryParseExact(requestText,"D",out var requestId)||requestId==Guid.Empty)return new(false);
        bool prepare=operation is C06RootFlowOperation.PrepareProposal or C06RootFlowOperation.PrepareRatification;
        Guid challenge=Guid.Empty;string? code=null;
        if(prepare)
        {
            if(r.Fields.Count!=1)return new(false);
        }
        else if(r.Fields.Count!=3||!r.Fields.TryGetValue("challenge",out var challengeText)||
            !Guid.TryParseExact(challengeText,"D",out challenge)||challenge==Guid.Empty||
            !r.Fields.TryGetValue("code",out code)||code is not {Length:6}||!code.All(char.IsAsciiDigit))
            return new(false);
        if(!await PlatformQuota("root-peer:"+peer,40,ct))return new(false);
        // Same actual C05 bearer HMAC, AES-GCM factor protector and durable
        // platform quota implementation, not a caller-provided hash/callback.
        var sessionHash=Digest("platform-session",bearer);
        try
        {
            var flow=new MySqlC06RootGovernanceFlow(dsn,crypto,Unprotect,
                (actor,token)=>PlatformQuota("root-mfa:"+Hex(actor.Value.ToByteArray(bigEndian:true)),5,token),
                keys[0],keys[1]);
            var result=await flow.ExecuteAsync(requestId,operation,sessionHash,challenge,code,ct);
            return result is null?new(false):new(true,new C06RootGovernanceReceipt(
                result.ChallengeId,result.ProposalRecorded,result.RootReference,result.RootRevision));
        }
        finally{CryptographicOperations.ZeroMemory(sessionHash);}
    }
}
