using System.Data;
using System.Security.Cryptography;
using Crecisol.Application.Identity;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

internal sealed record C06RootMfaRatificationEvidence(C06RootGovernanceAuthority Proposer,
    C06RootGovernanceAuthority Ratifier,C06RootGovernanceProof Proposal,C06RootGovernanceProof Ratification)
{
    public override string ToString()=>"RootMfaRatificationEvidence[redacted;not_authorization]";
}

/// <summary>
/// Isolated, internal C06 root MFA adapter. No HTTP/DI, no root writer.
/// Call only from a trusted C05 server adapter: sessionHash is the existing
/// platform-session HMAC derived from the actual bearer, never a client hash;
/// unprotectSeed is the C05 authenticated envelope protector and reserveAttempt
/// must durably reserve the operator quota outside the caller transaction.
/// Factor and intent keys are dedicated, server-only and distinct. The caller
/// owns their lifetime. An accepted ratifier proof MUST be finalized with the
/// exact 034 change and terminal event in the SAME transaction, or rolled back.
/// This adapter alone never authorizes private reads or changes a root.
/// </summary>
internal sealed class MySqlC06RootMfaProofLedger(MySqlConnection connection,MySqlTransaction transaction,
    IOperationalIdentityCrypto crypto,Func<byte[],string,byte[]> unprotectSeed,
    Func<TenantActorId,CancellationToken,Task<bool>> reserveAttempt,
    ReadOnlyMemory<byte> factorKey,ReadOnlyMemory<byte> intentKey)
{
    private sealed record SessionData(TenantActorId Actor,Guid SessionId,long AccountRevision,long PreviousStep,
        byte[] ProtectedSeed,DateTimeOffset Created,DateTimeOffset Expires,DateTimeOffset LastSeen,int IdleMinutes)
    {
        public override string ToString()=>"RootMfaSession[redacted]";
        internal bool IsLive(DateTimeOffset now)=>Created<=now&&LastSeen<=now&&now<Expires&&
            LastSeen>now.AddMinutes(-IdleMinutes);
    }
    private sealed record BoundSession(SessionData Session,C06PolicyBoundRootAuthority Bound,byte[] Seed):IDisposable
    {
        public void Dispose()=>CryptographicOperations.ZeroMemory(Seed);
        public override string ToString()=>"RootMfaBinding[redacted]";
    }

    private void RequireTransaction()
    {
        if(connection.State!=ConnectionState.Open||transaction.Connection!=connection||
           transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable root MFA transaction required.");
        if(factorKey.Length!=32||intentKey.Length!=32||factorKey.Span.IndexOfAnyExcept((byte)0)<0||
           intentKey.Span.IndexOfAnyExcept((byte)0)<0||
           CryptographicOperations.FixedTimeEquals(factorKey.Span,intentKey.Span))
            throw new InvalidOperationException("Independent protected root MFA keys required.");
        ArgumentNullException.ThrowIfNull(crypto);
        ArgumentNullException.ThrowIfNull(unprotectSeed);
        ArgumentNullException.ThrowIfNull(reserveAttempt);
    }
    private static byte[] Key(Guid value)=>value.ToByteArray(bigEndian:true);
    private static Guid Id(MySqlDataReader row,string field)=>new((byte[])row.GetValue(row.GetOrdinal(field)),bigEndian:true);
    private static DateTimeOffset Utc(MySqlDataReader row,string field)=>
        new(DateTime.SpecifyKind(row.GetDateTime(row.GetOrdinal(field)),DateTimeKind.Utc));
    private MySqlCommand Command(string sql,params (string Name,object Value)[] parameters)
    {
        var cmd=new MySqlCommand(sql,connection,transaction);
        foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue("@"+name,value);
        return cmd;
    }
    private async Task<DateTimeOffset> Clock(CancellationToken ct)
    {
        await using var cmd=Command("SELECT UTC_TIMESTAMP(6)");
        var value=await cmd.ExecuteScalarAsync(ct);
        return new DateTimeOffset(DateTime.SpecifyKind((DateTime)value!,DateTimeKind.Utc));
    }

    private async Task<BoundSession?> Bind(C06RootGovernanceIntent intent,C06RootGovernanceStage stage,
        C06RootAuthorityReference reference,ReadOnlyMemory<byte> sessionHash,CancellationToken ct)
    {
        if(sessionHash.Length!=32||sessionHash.Span.IndexOfAnyExcept((byte)0)<0||
           !Enum.IsDefined(stage)||intent.DeadlineUtc.UtcTicks%10!=0)return null;
        // The same tenant/policy lock is acquired before the C05 operator lock.
        var now=await Clock(ct);
        var policy=await new MySqlC06RootPolicySource(connection,transaction)
            .ReadCurrentAsync(intent.Scope.Tenant,intent.Command,intent.PolicyRevision,now,ct);
        if(policy is null||now>=intent.DeadlineUtc||intent.DeadlineUtc>policy.UntilUtc)return null;
        SessionData session;
        await using(var cmd=Command("""
            SELECT o.operator_id,o.security_revision,o.last_totp_step,o.protected_seed,
                   s.session_id,s.created_at_utc,s.expires_at_utc,s.last_seen_at_utc,idle.idle_minutes
            FROM c05_platform_session s
            JOIN c05_platform_operator o ON o.operator_id=s.operator_id
            JOIN c05_session_idle_policy idle ON idle.policy_id=1
            JOIN c05_totp_sha1_policy alg ON alg.policy_id=1 AND alg.status=1
            WHERE s.token_hmac=@token AND s.revoked_at_utc IS NULL AND s.auth_method='TOTP'
              AND s.security_revision=o.security_revision AND o.security_revision=@revision
              AND o.active=1 AND o.recovery_pending=0
              AND s.created_at_utc<=UTC_TIMESTAMP(6) AND s.mfa_at_utc<=UTC_TIMESTAMP(6)
              AND s.expires_at_utc>UTC_TIMESTAMP(6)
              AND s.last_seen_at_utc>UTC_TIMESTAMP(6)-INTERVAL idle.idle_minutes MINUTE
            LIMIT 2 FOR UPDATE OF o FOR SHARE OF s,idle,alg
            """,("token",sessionHash.ToArray()),("revision",reference.AccountRevision)))
        await using(var rows=await cmd.ExecuteReaderAsync(ct))
        {
            if(!await rows.ReadAsync(ct))return null;
            int prior=rows.GetOrdinal("last_totp_step");
            session=new SessionData(TenantActorId.From(Id(rows,"operator_id")),Id(rows,"session_id"),
                rows.GetInt64(rows.GetOrdinal("security_revision")),rows.IsDBNull(prior)?-1:rows.GetInt64(prior),
                (byte[])rows.GetValue(rows.GetOrdinal("protected_seed")),Utc(rows,"created_at_utc"),
                Utc(rows,"expires_at_utc"),Utc(rows,"last_seen_at_utc"),rows.GetInt32(rows.GetOrdinal("idle_minutes")));
            if(await rows.ReadAsync(ct))return null;
        }
        now=await Clock(ct);
        if(session.IdleMinutes is <5 or >120||session.SessionId==Guid.Empty||
           !session.IsLive(now)||session.AccountRevision!=reference.AccountRevision||
           now>=intent.DeadlineUtc)return null;
        byte[] seed;
        try { seed=unprotectSeed(session.ProtectedSeed,"platform-factor:"+Convert.ToHexString(Key(session.Actor.Value))); }
        catch(CryptographicException){return null;}
        catch(ArgumentException){return null;}
        bool transferred=false;
        try
        {
            if(seed.Length!=20||seed.AsSpan().IndexOfAnyExcept((byte)0)<0)return null;
            var mac=C06RootFactorCommitment.Compute(factorKey.Span,seed);
            try
            {
                var source=await new MySqlC06RootGovernanceSources(connection,transaction)
                    .ReadPolicyBoundAuthorityAsync(intent,stage,session.Actor,reference,now,mac,ct);
                if(source is null||source.Policy!=policy||intent.DeadlineUtc>source.Source.Authority.UntilUtc)return null;
                var authority=source.Source.Authority;
                if(intent.Command==C06RootGovernanceCommand.Issue)
                {
                    if(intent.Issue is not { } terms||(terms.MayAssign&&!authority.MayAssign)||
                       (terms.MayRevoke&&!authority.MayRevoke))return null;
                }
                else if(authority.MayAssign||authority.MayRevoke)return null;
                transferred=true;return new BoundSession(session,source,seed);
            }
            finally { CryptographicOperations.ZeroMemory(mac); }
        }
        finally { if(!transferred)CryptographicOperations.ZeroMemory(seed); }
    }

    private sealed record ConsumedProposal(C06RootGovernanceAuthority Authority,C06RootGovernanceProof Proof)
    {
        public override string ToString()=>"RootConsumedProposal[redacted]";
    }

    // Reconstruct historical session evidence from the immutable proof, not
    // from the ratifier or a still-live proposer cookie. Revalidate the actual
    // current proposer account, factor commitment and 038/039 authority.
    private async Task<ConsumedProposal?> ReadConsumedProposal(C06RootGovernanceIntent intent,
        ReadOnlyMemory<byte> digest,DateTimeOffset now,CancellationToken ct)
    {
        TenantActorId actor;C06RootAuthorityReference reference;Guid sessionId,proofId;
        DateTimeOffset issued,consumed,authenticated,expires;byte[] protectedSeed;
        await using(var cmd=Command("""
            SELECT c.operator_id,c.authority_id,c.approval_ref,c.authority_revision,c.factor_id,
                   c.factor_revision,c.account_revision,c.session_id,c.issued_at_utc,c.intent_digest,
                   pr.proof_id,pr.consumed_at_utc,pr.session_authenticated_at_utc,
                   pr.session_expires_at_utc,o.protected_seed
            FROM c06_root_mfa_challenge c
            JOIN c06_root_mfa_proof pr ON pr.tenant_id=c.tenant_id AND pr.request_id=c.request_id
                AND pr.stage_code=c.stage_code AND pr.proof_id=c.challenge_id AND pr.operator_id=c.operator_id
            JOIN c05_platform_operator o ON o.operator_id=c.operator_id
                AND o.security_revision=c.account_revision AND o.active=1 AND o.recovery_pending=0
            WHERE c.tenant_id=@tenant AND c.request_id=@request AND c.stage_code=1
              AND c.root_reference=@root AND c.command_code=@command AND c.policy_revision=@policy
              AND c.deadline_utc=@deadline AND c.deadline_utc>UTC_TIMESTAMP(6)
            LIMIT 2 FOR SHARE
            """,("tenant",Key(intent.Scope.Tenant.Value)),("request",Key(intent.RequestId)),
            ("root",Key(intent.RootReference)),("command",(byte)intent.Command),
            ("policy",intent.PolicyRevision),("deadline",intent.DeadlineUtc.UtcDateTime)))
        await using(var rows=await cmd.ExecuteReaderAsync(ct))
        {
            if(!await rows.ReadAsync(ct))return null;
            var expected=(byte[])rows.GetValue(rows.GetOrdinal("intent_digest"));
            try { if(!CryptographicOperations.FixedTimeEquals(expected,digest.Span))return null; }
            finally { CryptographicOperations.ZeroMemory(expected); }
            actor=TenantActorId.From(Id(rows,"operator_id"));
            reference=new C06RootAuthorityReference(Id(rows,"authority_id"),Id(rows,"approval_ref"),
                rows.GetInt64(rows.GetOrdinal("authority_revision")),Id(rows,"factor_id"),
                rows.GetInt64(rows.GetOrdinal("factor_revision")),rows.GetInt64(rows.GetOrdinal("account_revision")));
            sessionId=Id(rows,"session_id");proofId=Id(rows,"proof_id");
            issued=Utc(rows,"issued_at_utc");consumed=Utc(rows,"consumed_at_utc");
            authenticated=Utc(rows,"session_authenticated_at_utc");expires=Utc(rows,"session_expires_at_utc");
            protectedSeed=(byte[])rows.GetValue(rows.GetOrdinal("protected_seed"));
            if(await rows.ReadAsync(ct))return null;
        }
        if(proofId==Guid.Empty||sessionId==Guid.Empty||authenticated>issued||issued>consumed||
           consumed>=expires||consumed>=now||now>=intent.DeadlineUtc||
           intent.DeadlineUtc-consumed>TimeSpan.FromMinutes(5))return null;
        byte[] seed;
        try { seed=unprotectSeed(protectedSeed,"platform-factor:"+Convert.ToHexString(Key(actor.Value))); }
        catch(CryptographicException){return null;}
        catch(ArgumentException){return null;}
        try
        {
            if(seed.Length!=20||seed.AsSpan().IndexOfAnyExcept((byte)0)<0)return null;
            var mac=C06RootFactorCommitment.Compute(factorKey.Span,seed);
            try
            {
                var bound=await new MySqlC06RootGovernanceSources(connection,transaction)
                    .ReadPolicyBoundAuthorityAsync(intent,C06RootGovernanceStage.Propose,actor,reference,now,mac,ct);
                if(bound is null||intent.DeadlineUtc>bound.Source.Authority.UntilUtc||
                   consumed<bound.Source.Authority.FromUtc||consumed>=bound.Source.Authority.UntilUtc)return null;
                var authority=bound.Source.Authority;
                var snapshot=TrustedActorSessionSnapshot.RestoreFromTrustedIdentityProvider(actor,
                    ActorSessionState.Active,reference.AccountRevision,authenticated,consumed,expires);
                var proof=new C06RootGovernanceProof(proofId,intent,C06RootGovernanceStage.Propose,reference.AuthorityId,
                    reference.AuthorityRevision,reference.AccountRevision,sessionId,snapshot,
                    reference.FactorId,reference.FactorRevision,issued,consumed);
                return new ConsumedProposal(authority,proof);
            }
            finally { CryptographicOperations.ZeroMemory(mac); }
        }
        finally { CryptographicOperations.ZeroMemory(seed); }
    }

    private async Task<bool> Independent(ConsumedProposal p,BoundSession r,CancellationToken ct)
    {
        if(!(p.Authority.Actor!=r.Session.Actor&&p.Authority.AuthorityId!=r.Bound.Source.Authority.AuthorityId&&
             p.Proof.SessionId!=r.Session.SessionId&&p.Proof.FactorId!=r.Bound.Source.Authority.FactorId))return false;
        // Separate operator records are not separate login identities. Compare
        // the protected canonical conflict HMAC in the same transaction;
        // never return the HMAC or accept it from a client.
        await using var cmd=Command("""
            SELECT 1 FROM c05_platform_operator proposer
            JOIN c05_platform_operator ratifier ON ratifier.operator_id=@ratifier
            WHERE proposer.operator_id=@proposer
              AND proposer.conflict_login_hmac<>ratifier.conflict_login_hmac
            LIMIT 1 FOR SHARE
            """,("proposer",Key(p.Authority.Actor.Value)),("ratifier",Key(r.Session.Actor.Value)));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct))==1;
    }

    internal async Task<Guid?> PrepareAsync(C06RootGovernanceIntent intent,C06RootGovernanceStage stage,
        C06RootAuthorityReference reference,ReadOnlyMemory<byte> sessionHash,CancellationToken ct)
    {
        RequireTransaction();
        var digest=C06RootIntentCommitment.Compute(intentKey.Span,intent);
        if(digest is null)return null;
        try
        {
            using var bound=await Bind(intent,stage,reference,sessionHash,ct);
            if(bound is null)return null;
            var now=await Clock(ct);
            if(!bound.Session.IsLive(now)||now>=intent.DeadlineUtc||
               intent.DeadlineUtc>now.AddMinutes(5))return null;
            if(stage==C06RootGovernanceStage.Ratify)
            {
                var proposal=await ReadConsumedProposal(intent,digest,now,ct);
                if(proposal is null||!await Independent(proposal,bound,ct))return null;
            }
            var id=Guid.NewGuid();var s=bound.Session;
            await using var cmd=Command("""
                INSERT INTO c06_root_mfa_challenge(tenant_id,request_id,stage_code,challenge_id,
                    root_reference,command_code,policy_revision,intent_digest,authority_id,approval_ref,
                    authority_revision,operator_id,account_revision,factor_id,factor_revision,session_id,
                    issued_at_utc,deadline_utc)
                VALUES(@tenant,@request,@stage,@challenge,@root,@command,@policy,@digest,@authority,@approval,
                    @authorityRevision,@actor,@account,@factor,@factorRevision,@session,@now,@deadline)
                """,("tenant",Key(intent.Scope.Tenant.Value)),("request",Key(intent.RequestId)),("stage",(byte)stage),
                ("challenge",Key(id)),("root",Key(intent.RootReference)),("command",(byte)intent.Command),
                ("policy",intent.PolicyRevision),("digest",digest),("authority",Key(reference.AuthorityId)),
                ("approval",Key(reference.ApprovalReference)),("authorityRevision",reference.AuthorityRevision),
                ("actor",Key(s.Actor.Value)),("account",s.AccountRevision),("factor",Key(reference.FactorId)),
                ("factorRevision",reference.FactorRevision),("session",Key(s.SessionId)),
                ("now",now.UtcDateTime),("deadline",intent.DeadlineUtc.UtcDateTime));
            try { return await cmd.ExecuteNonQueryAsync(ct)==1?id:null; }
            catch(MySqlException ex) when(ex.Number is 1062 or 1644){return null;}
        }
        finally { CryptographicOperations.ZeroMemory(digest); }
    }

    internal async Task<C06RootGovernanceProof?> ConsumeAsync(C06RootGovernanceIntent intent,
        C06RootGovernanceStage stage,C06RootAuthorityReference reference,Guid challengeId,
        ReadOnlyMemory<byte> sessionHash,string? code,CancellationToken ct,
        Func<C06RootMfaRatificationEvidence,CancellationToken,Task<bool>>? finalizeRatification=null)
    {
        RequireTransaction();
        // Ratification cannot be consumed as a standalone operation. Only
        // the eventual trusted root writer may supply the finalizer.
        if((stage==C06RootGovernanceStage.Ratify)!=(finalizeRatification is not null)||
           challengeId==Guid.Empty||code is null||code.Length!=6||code.Any(ch=>ch is <'0' or >'9'))return null;
        var digest=C06RootIntentCommitment.Compute(intentKey.Span,intent);
        if(digest is null)return null;
        try
        {
            using var bound=await Bind(intent,stage,reference,sessionHash,ct);
            if(bound is null)return null;
            var s=bound.Session;DateTimeOffset issued;
            await using(var cmd=Command("""
                SELECT c.issued_at_utc,c.intent_digest FROM c06_root_mfa_challenge c
                WHERE c.tenant_id=@tenant AND c.request_id=@request AND c.stage_code=@stage
                  AND c.challenge_id=@challenge AND c.root_reference=@root AND c.command_code=@command
                  AND c.policy_revision=@policy AND c.authority_id=@authority AND c.approval_ref=@approval
                  AND c.authority_revision=@authorityRevision AND c.operator_id=@actor
                  AND c.account_revision=@account AND c.factor_id=@factor AND c.factor_revision=@factorRevision
                  AND c.session_id=@session AND c.deadline_utc=@deadline AND c.deadline_utc>UTC_TIMESTAMP(6)
                  AND NOT EXISTS(SELECT 1 FROM c06_root_mfa_proof pr
                    WHERE pr.tenant_id=c.tenant_id AND pr.request_id=c.request_id AND pr.stage_code=c.stage_code)
                LIMIT 2 FOR SHARE
                """,("tenant",Key(intent.Scope.Tenant.Value)),("request",Key(intent.RequestId)),("stage",(byte)stage),
                ("challenge",Key(challengeId)),("root",Key(intent.RootReference)),("command",(byte)intent.Command),
                ("policy",intent.PolicyRevision),("authority",Key(reference.AuthorityId)),("approval",Key(reference.ApprovalReference)),
                ("authorityRevision",reference.AuthorityRevision),("actor",Key(s.Actor.Value)),("account",s.AccountRevision),
                ("factor",Key(reference.FactorId)),("factorRevision",reference.FactorRevision),
                ("session",Key(s.SessionId)),("deadline",intent.DeadlineUtc.UtcDateTime)))
            await using(var rows=await cmd.ExecuteReaderAsync(ct))
            {
                if(!await rows.ReadAsync(ct))return null;
                issued=Utc(rows,"issued_at_utc");var expected=(byte[])rows.GetValue(rows.GetOrdinal("intent_digest"));
                try { if(!CryptographicOperations.FixedTimeEquals(expected,digest))return null; }
                finally { CryptographicOperations.ZeroMemory(expected); }
                if(await rows.ReadAsync(ct))return null;
            }
            ConsumedProposal? proposal=null;
            if(stage==C06RootGovernanceStage.Ratify)
            {
                proposal=await ReadConsumedProposal(intent,digest,await Clock(ct),ct);
                if(proposal is null||!await Independent(proposal,bound,ct)||proposal.Proof.ProofId==challengeId||
                   proposal.Proof.ConsumedAtUtc>issued)return null;
            }
            // Mandatory independently committed quota; rollback cannot erase
            // attempts. No verification (including backup codes) before quota.
            if(!await reserveAttempt(s.Actor,ct))return null;
            var now=await Clock(ct);
            if(!s.IsLive(now)||issued<s.Created||issued>now||now>=intent.DeadlineUtc||
               now-issued>TimeSpan.FromMinutes(5)||now>=bound.Bound.Policy.UntilUtc||
               now>=bound.Bound.Source.Authority.UntilUtc)return null;
            if(!crypto.VerifyTotp(bound.Seed,code,now,s.PreviousStep,out var step)||
               step<=s.PreviousStep||step<=0)return null;
            try
            {
                // The same locked C05 operator counter is shared by all
                // platform MFA purposes, not reset or shadowed per tenant.
                await using(var advance=Command("""
                    UPDATE c05_platform_operator SET last_totp_step=@step
                    WHERE operator_id=@actor AND security_revision=@revision AND active=1 AND recovery_pending=0
                      AND (last_totp_step IS NULL OR last_totp_step<@step)
                    """,("step",step),("actor",Key(s.Actor.Value)),("revision",s.AccountRevision)))
                {
                    if(await advance.ExecuteNonQueryAsync(ct)!=1)
                        throw new InvalidOperationException("Root MFA counter transition denied.");
                }
                await using(var save=Command("""
                    INSERT INTO c06_root_mfa_proof(tenant_id,request_id,stage_code,proof_id,operator_id,
                        accepted_step,consumed_at_utc,session_authenticated_at_utc,session_expires_at_utc)
                    VALUES(@tenant,@request,@stage,@proof,@actor,@step,@now,@authenticated,@expires)
                    """,("tenant",Key(intent.Scope.Tenant.Value)),("request",Key(intent.RequestId)),
                    ("stage",(byte)stage),("proof",Key(challengeId)),("actor",Key(s.Actor.Value)),("step",step),
                    ("now",now.UtcDateTime),("authenticated",s.Created.UtcDateTime),("expires",s.Expires.UtcDateTime)))
                {
                    if(await save.ExecuteNonQueryAsync(ct)!=1)
                        throw new InvalidOperationException("Root MFA proof persistence denied.");
                }
                var snapshot=TrustedActorSessionSnapshot.RestoreFromTrustedIdentityProvider(s.Actor,ActorSessionState.Active,
                    s.AccountRevision,s.Created,now,s.Expires);
                var proof=new C06RootGovernanceProof(challengeId,intent,stage,reference.AuthorityId,reference.AuthorityRevision,
                    s.AccountRevision,s.SessionId,snapshot,reference.FactorId,reference.FactorRevision,issued,now);
                if(stage==C06RootGovernanceStage.Ratify)
                {
                    // Must run the trusted final root decision/write in THIS
                    // transaction. No successful result if it declines.
                    var evidence=new C06RootMfaRatificationEvidence(proposal!.Authority,bound.Bound.Source.Authority,
                        proposal.Proof,proof);
                    if(!await finalizeRatification!(evidence,ct))
                    {
                        await transaction.RollbackAsync(CancellationToken.None);
                        return null;
                    }
                }
                return proof;
            }
            catch
            {
                // No caller can commit a counter update without its proof.
                if(transaction.Connection==connection)await transaction.RollbackAsync(CancellationToken.None);
                throw;
            }
        }
        finally { CryptographicOperations.ZeroMemory(digest); }
    }
}
