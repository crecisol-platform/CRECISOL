using System.Data;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Application.Identity;
using Crecisol.CredentialSecurity;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using Crecisol.Infrastructure.Identity;
using MySqlConnector;

internal static class RootMfaProofFixture
{
    internal static async Task Run(string phase)
    {
        if(phase is not ("consume" or "revoked" or "proposer-withdrawn" or "identity-conflict" or "terminal-prepare" or "terminal-issue" or "terminal-withdraw"))throw new InvalidOperationException("Unknown root MFA fixture phase.");
        var cfg=new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("C06_ROOT_MFA_PROOF_DSN")
            ??throw new InvalidOperationException("Disposable root MFA fixture DSN required."));
        if(cfg.Server!="127.0.0.1"||cfg.Database!="crecisol_c05"||cfg.Port==3306||cfg.UserID!="c06_root_mfa_test")
            throw new InvalidOperationException("Only disposable root MFA database allowed.");
        var ct=CancellationToken.None;int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 ROOT MFA FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 ROOT MFA "+label);
        }
        byte[] Bytes(byte n,int length)=>Enumerable.Repeat(n,length).ToArray();
        Guid Id(byte n)=>new(Bytes(n,16),bigEndian:true);
        byte[] Key(Guid value)=>value.ToByteArray(bigEndian:true);
        TenantActorId Actor(byte n)=>TenantActorId.From(Id(n));
        var factorKey=Bytes(0x11,32);var intentKey=Bytes(0x12,32);var encryptionKey=Bytes(0x22,32);
        var tokenKey=Bytes(0x33,32);var seedA=Bytes(1,20);var seedB=Bytes(2,20);
        byte[] Hash(string purpose,string value)=>HMACSHA256.HashData(tokenKey,Encoding.UTF8.GetBytes("C05/"+purpose+":"+value));
        var hashA=Hash("platform-session",new string('A',64));
        var hashB=Hash("platform-session",new string('B',64));
        byte[] Unprotect(byte[] envelope,string purpose)
        {
            var result=new byte[envelope.Length-28];
            try
            {
                using var aes=new AesGcm(encryptionKey,16);
                aes.Decrypt(envelope.AsSpan(0,12),envelope.AsSpan(28),envelope.AsSpan(12,16),result,
                    Encoding.UTF8.GetBytes("C05/operational/v1/"+purpose));
                return result;
            }
            catch { CryptographicOperations.ZeroMemory(result);throw; }
        }
        async Task<bool> Reserve(TenantActorId actor,CancellationToken token)
        {
            // Same durable C05 quota table, purpose-scoped, independent
            // transaction. This fixture never uses the real deployment keys.
            await using var quota=new MySqlConnection(cfg.ConnectionString);await quota.OpenAsync(token);
            await using var tx=await quota.BeginTransactionAsync(token);
            var h=Hash("platform-quota","root-mfa:"+Convert.ToHexString(Key(actor.Value)));
            try
            {
                await using var clock=new MySqlCommand(
                    "SELECT TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',UTC_TIMESTAMP(6)) DIV 60",quota,tx);
                long window=Convert.ToInt64(await clock.ExecuteScalarAsync(token));
                await using var cmd=new MySqlCommand("""
                    INSERT INTO c05_platform_attempt_quota(bucket_hmac,window_utc,attempts)
                    VALUES(@h,@window,1)
                    ON DUPLICATE KEY UPDATE attempts=LEAST(attempts+1,1000)
                    """,quota,tx);
                cmd.Parameters.AddWithValue("@h",h);cmd.Parameters.AddWithValue("@window",window);
                await cmd.ExecuteNonQueryAsync(token);
                await using var read=new MySqlCommand("""
                    SELECT attempts FROM c05_platform_attempt_quota WHERE bucket_hmac=@h AND window_utc=@window
                    """,quota,tx);
                read.Parameters.AddWithValue("@h",h);read.Parameters.AddWithValue("@window",window);
                int count=Convert.ToInt32(await read.ExecuteScalarAsync(token));
                await tx.CommitAsync(token);return count>0&&count<=5;
            }
            finally{CryptographicOperations.ZeroMemory(h);}
        }
        var crypto=new OperationalIdentityCrypto(new Argon2idPasswordHasher(
            PasswordHashingPolicy.Default,new KnownCompromisedPasswordScreen()));
        await using var db=new MySqlConnection(cfg.ConnectionString);await db.OpenAsync(ct);
        async Task<T> InTransaction<T>(Func<MySqlC06RootMfaProofLedger,Task<T>> action,bool commit=true)
        {
            await using var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            var ledger=new MySqlC06RootMfaProofLedger(db,tx,crypto,Unprotect,Reserve,factorKey,intentKey);
            var result=await action(ledger);
            if(tx.Connection is not null)
            {
                if(commit)await tx.CommitAsync(ct);else await tx.RollbackAsync(ct);
            }
            return result;
        }
        async Task<object?> Scalar(string sql,params (string Name,object Value)[] values)
        {
            await using var cmd=new MySqlCommand(sql,db);
            foreach(var (name,value) in values)cmd.Parameters.AddWithValue("@"+name,value);
            return await cmd.ExecuteScalarAsync(ct);
        }
        async Task<DateTimeOffset> Now()=>new(DateTime.SpecifyKind(
            (DateTime)(await Scalar("SELECT UTC_TIMESTAMP(6)"))!,DateTimeKind.Utc));
        // Read the database clock before constructing a span for the verifier.
        async Task<string> CurrentCode(byte[] seed)
        {
            var now = await Now();
            return TotpSha1Verifier.ComputeCode(seed, TotpSha1Verifier.StepAt(now));
        }

        async Task<long> Counter(byte actor)
        {
            var value=await Scalar("SELECT last_totp_step FROM c05_platform_operator WHERE operator_id=@actor",("actor",Key(Id(actor))));
            return value is DBNull or null?-1:Convert.ToInt64(value);
        }
        async Task<long> Count(int stage)=>Convert.ToInt64(await Scalar(
            "SELECT COUNT(*) FROM c06_root_mfa_proof WHERE stage_code=@stage",("stage",stage)));
        var scope=new C06DelegationScope(TenantId.From(Id(0x11)),TenantBranchId.From(Id(0x71)),
            TenantResourceId.From(Id(0x73)),TenantRequiredAction.FromServerPolicy("identity.private.read"));
        async Task<DateTimeOffset> ApprovedDeadline(byte request)=>new(DateTime.SpecifyKind((DateTime)(await Scalar(
            "SELECT deadline_utc FROM c06_root_approved_request WHERE request_id=@request",
            ("request",Key(Id(request)))))!,DateTimeKind.Utc));
        DateTimeOffset deadline=phase is "terminal-prepare" or "terminal-issue" or "terminal-withdraw"?await ApprovedDeadline(0x66):
            phase=="consume"?(await Now()).AddMinutes(4):
            new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await Scalar(
                "SELECT deadline_utc FROM c06_root_mfa_challenge WHERE tenant_id=@tenant AND request_id=@request AND stage_code=1",
                ("tenant",Key(Id(0x11))),("request",Key(Id(0x66)))))!,DateTimeKind.Utc));
        var issue=new C06RootGovernanceIntent(C06RootGovernanceCommand.Issue,Id(0x66),scope,Actor(0x31),Id(0x41),
            Id(0x77),0,1,deadline,new(1,1,1,1,1,Id(0x81),1,Actor(0x32),true,false,deadline.AddMinutes(1)),null);
        var propose=C06RootGovernanceStage.Propose;var ratify=C06RootGovernanceStage.Ratify;
        var first=new C06RootAuthorityReference(Id(0xe1),Id(0xf1),1,Id(0xb1),1,1);
        var second=new C06RootAuthorityReference(Id(0xe2),Id(0xf2),1,Id(0xb2),1,1);
        async Task<C06OwnerRootApproval?> ApplyTerminal(C06RootGovernanceIntent intent,C06RootAuthorityReference authority,
            Guid challenge,string code,bool commit)
        {
            await using var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            var writer=new MySqlC06RootGovernanceWriter(db,tx,crypto,Unprotect,Reserve,factorKey,intentKey);
            var result=await writer.RatifyAsync(intent,authority,challenge,hashB,code,ct);
            if(tx.Connection is not null)
            {
                if(commit)await tx.CommitAsync(ct);else await tx.RollbackAsync(ct);
            }
            return result;
        }
        async Task<long> TerminalEvents()=>Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c06_root_governance_event"));
        async Task<long> RootRevision()
        {
            var value=await Scalar("SELECT revision FROM c06_owner_root_ceiling WHERE tenant_id=@tenant AND root_approval_ref=@root",
                ("tenant",Key(scope.Tenant.Value)),("root",Key(Id(0x77))));
            return value is null or DBNull?0:Convert.ToInt64(value);
        }
        async Task<DateTimeOffset> RootUtc(string column)
        {
            // Fixed fixture allowlist only; never interpolate a request value.
            var sql=column switch
            {
                "from"=>"SELECT valid_from_utc FROM c06_owner_root_ceiling WHERE tenant_id=@tenant AND root_approval_ref=@root",
                "until"=>"SELECT valid_until_utc FROM c06_owner_root_ceiling WHERE tenant_id=@tenant AND root_approval_ref=@root",
                "recorded"=>"SELECT recorded_at_utc FROM c06_owner_root_ceiling WHERE tenant_id=@tenant AND root_approval_ref=@root",
                _=>throw new InvalidOperationException("Unknown root fixture timestamp.")
            };
            return new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await Scalar(sql,
                ("tenant",Key(scope.Tenant.Value)),("root",Key(Id(0x77)))))!,DateTimeKind.Utc));
        }
        async Task RunTerminal()
        {
            bool withdrawing=phase=="terminal-withdraw";
            long beforeA=await Counter(0xa1),beforeB=await Counter(0xa2);
            var intent=issue;var ratifierRef=second;
            var loginKey=Bytes(0x34,32);var mailboxKey=Bytes(0x35,32);
            using var flow=MySqlOperationalIdentityFlow.CreateRootGovernanceLab(cfg.ConnectionString,tokenKey,
                encryptionKey,loginKey,crypto,new OperationalPasskeyCrypto(),mailboxKey,factorKey,intentKey);
            CryptographicOperations.ZeroMemory(loginKey);CryptographicOperations.ZeroMemory(mailboxKey);
            async Task<C06RootGovernanceReceipt?> ExecuteRoot(Guid request,C06RootFlowOperation op,string bearer,
                Guid challenge,string? code,string host="platform-admin.example.test",bool extra=false)
            {
                string operation=op switch
                {
                    C06RootFlowOperation.PrepareProposal=>"platform/root-governance/proposal/prepare",
                    C06RootFlowOperation.ConfirmProposal=>"platform/root-governance/proposal/confirm",
                    C06RootFlowOperation.PrepareRatification=>"platform/root-governance/ratification/prepare",
                    C06RootFlowOperation.ConfirmRatification=>"platform/root-governance/ratification/confirm",
                    _=>"platform/root-governance/unknown"
                };
                var fields=new Dictionary<string,string>{{"requestId",request.ToString("D")}};
                if(challenge!=Guid.Empty)fields["challenge"]=challenge.ToString("D");
                if(code is not null)fields["code"]=code;
                if(extra)fields["authorityId"]=Guid.NewGuid().ToString("D");
                var result=await flow.ExecuteAsync(new(host,"127.0.0.1",operation,fields,bearer),ct);
                return result.Allowed?result.Value as C06RootGovernanceReceipt:null;
            }
            var bearerA=new string('A',64);var bearerB=new string('B',64);
            if(withdrawing)
            {
                Check(await RootRevision()==1&&await TerminalEvents()==1&&await Count(2)==1,
                    "terminal withdrawal starts with exactly one committed issued root");
                Check(Convert.ToInt64(await Scalar("SELECT COUNT(*) FROM c05_identity_resource_grant WHERE tenant_id=@tenant AND grant_id=@source AND revoked_at_utc IS NOT NULL",
                    ("tenant",Key(scope.Tenant.Value)),("source",Key(Id(0x81)))))==1,
                    "terminal withdrawal fixture has revoked direct read source");
                var timer=System.Diagnostics.Stopwatch.StartNew();
                while(TotpSha1Verifier.StepAt(await Now())<=Math.Max(beforeA,beforeB)&&timer.Elapsed<TimeSpan.FromSeconds(40))
                    await Task.Delay(200,ct);
                Check(TotpSha1Verifier.StepAt(await Now())>Math.Max(beforeA,beforeB),"withdrawal uses a new global TOTP step");
                var historic=new C06OwnerRootApproval(Id(0x77),1,new C06DelegationCeiling(scope,Actor(0x31),Id(0x41),1,
                    true,false,await RootUtc("from"),await RootUtc("until"),null),1,1,1,Id(0x81),1,Actor(0x32),
                    await RootUtc("recorded"),null);
                intent=new C06RootGovernanceIntent(C06RootGovernanceCommand.Withdraw,Id(0x69),scope,Actor(0x31),Id(0x41),
                    Id(0x77),1,1,await ApprovedDeadline(0x69),null,historic);
                ratifierRef=new C06RootAuthorityReference(Id(0xe4),Id(0xf4),1,Id(0xb2),1,1);
            }
            else Check(await RootRevision()==0&&await TerminalEvents()==0&&await Count(2)==0,"terminal issuance starts empty");
            long previousRevision=withdrawing?1:0,previousEvents=withdrawing?1:0;
            Guid ratifier;
            if(phase=="terminal-issue")
            {
                Check(await Count(1)==1,"terminal writer resumes exact previously consumed proposal");
                var prepared=await Scalar(
                    "SELECT challenge_id FROM c06_root_mfa_challenge WHERE tenant_id=@tenant AND request_id=@request AND stage_code=2",
                    ("tenant",Key(scope.Tenant.Value)),("request",Key(intent.RequestId)));
                Check(prepared is byte[],"terminal writer resumes exact prepared ratifier");
                ratifier=new Guid((byte[])prepared!,bigEndian:true);
            }
            else
            {
                Check(await ExecuteRoot(intent.RequestId,(C06RootFlowOperation)99,bearerA,Guid.Empty,null) is null,
                    "root flow rejects unknown operation");
                Check(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.PrepareProposal,bearerA,Guid.Empty,null,
                    "foreign.example.test") is null,"root flow denies tenant realm");
                Check(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.PrepareProposal,bearerA,Guid.Empty,null,
                    extra:true) is null,"root flow rejects client authority selector");
                Check(await ExecuteRoot(Id(0x6a),C06RootFlowOperation.PrepareProposal,bearerA,Guid.Empty,null) is null,
                    "root flow denies cancelled approved request");
                Check(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.PrepareProposal,new string('C',64),Guid.Empty,null) is null,
                    "root flow denies fabricated bearer");
                Check(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.PrepareProposal,bearerB,Guid.Empty,null) is null,
                    "root flow rejects ratifier acting as proposer");
                Check(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.PrepareRatification,bearerB,Guid.Empty,null) is null,
                    "root flow rejects ratification before proposal");
                Check(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.PrepareProposal,bearerA,Guid.NewGuid(),null) is null,
                    "root flow rejects challenge on prepare");
                var proposal=(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.PrepareProposal,bearerA,Guid.Empty,null))?.ChallengeId
                    ??throw new InvalidOperationException("Terminal proposal preparation failed.");
                string proposerCode=await CurrentCode(seedA);
                Check(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.ConfirmProposal,bearerA,proposal,proposerCode)
                    is {ProposalRecorded:true,ChallengeId:null,RootReference:null,RootRevision:null},
                    "terminal proposal consumes real TOTP");
                ratifier=(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.PrepareRatification,bearerB,Guid.Empty,null))?.ChallengeId
                    ??throw new InvalidOperationException("Terminal ratifier preparation failed.");
                if(phase=="terminal-prepare")
                {
                    Check(await Count(1)==1&&await Count(2)==0&&await TerminalEvents()==0&&await RootRevision()==0,
                        "terminal SQL oracle starts with real proposal and prepared ratifier only");
                    Console.WriteLine($"PASS C06-11 ROOT TERMINAL MYSQL phase={phase} checks={checks}; real proposal, no terminal mutation");
                    return;
                }
            }
            string code=await CurrentCode(seedB);
            Check(await ApplyTerminal(intent with {RootReference=Id(0x79)},ratifierRef,ratifier,code,true) is null,
                "terminal writer denies changed committed root intent");
            Check(await RootRevision()==previousRevision&&await TerminalEvents()==previousEvents&&await Count(2)==previousEvents,
                "terminal denial preserves root and event");
            code=await CurrentCode(seedB);
            var rolled=await ApplyTerminal(intent,ratifierRef,ratifier,code,false);
            Check(rolled is not null&&rolled.Revision==previousRevision+1,"terminal writer stages exact decision");
            Check(await RootRevision()==previousRevision&&await TerminalEvents()==previousEvents&&await Count(2)==previousEvents&&await Counter(0xa2)==beforeB,
                "terminal rollback preserves root event proof and global ratifier counter");
            code=await CurrentCode(seedB);
            Check(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.ConfirmRatification,bearerA,ratifier,code) is null,
                "root flow rejects proposer acting as ratifier");
            Check(await ExecuteRoot(Guid.NewGuid(),C06RootFlowOperation.ConfirmRatification,bearerB,ratifier,code) is null,
                "root flow denies unknown approved request");
            var committed=await ExecuteRoot(intent.RequestId,C06RootFlowOperation.ConfirmRatification,bearerB,ratifier,code);
            Check(committed is not null&&committed.RootRevision==previousRevision+1&&committed.RootReference==intent.RootReference,
                withdrawing?"terminal withdrawal commits despite revoked source":"terminal issue commits exact root");
            Check(await RootRevision()==previousRevision+1&&await TerminalEvents()==previousEvents+1&&await Count(2)==previousEvents+1&&await Counter(0xa2)>beforeB,
                "terminal root event proof and global counter commit atomically");
            Check(await ExecuteRoot(intent.RequestId,C06RootFlowOperation.ConfirmRatification,bearerB,ratifier,code) is null&&await TerminalEvents()==previousEvents+1,
                "terminal replay cannot mutate root or append a second event");
            Console.WriteLine($"PASS C06-11 ROOT TERMINAL MYSQL phase={phase} checks={checks}; real TOTP and atomic root event");
        }
        try
        {
            if(phase is "terminal-prepare" or "terminal-issue" or "terminal-withdraw")
            {
                await RunTerminal();
                return;
            }
            if(phase!="consume")
            {
                var challenge=new Guid((byte[])(await Scalar(
                    "SELECT challenge_id FROM c06_root_mfa_challenge WHERE tenant_id=@tenant AND request_id=@request AND stage_code=2",
                    ("tenant",Key(Id(0x11))),("request",Key(Id(0x66)))))!,bigEndian:true);
                string code=await CurrentCode(seedB);
                bool finalized=false;
                Check(await InTransaction(l=>l.ConsumeAsync(issue,ratify,second,challenge,hashB,code,ct,
                    (_,_)=>{finalized=true;return Task.FromResult(false);})) is null&&!finalized,
                    phase=="revoked"?"revoked current ratifier session denied":phase=="identity-conflict"?
                    "shared canonical login identity denies prepared ratification":"withdrawn proposer authority denies prepared ratification");
                Check(await Counter(0xa2)==-1&&await Count(2)==0,"invalidated authority or session leaves counter and ratification unchanged");
            }
            else
            {
                Check(await InTransaction(l=>l.PrepareAsync(issue,ratify,second,hashB,ct)) is null,
                    "ratification preparation requires consumed independent proposal");
                Check(await InTransaction(l=>l.PrepareAsync(issue,propose,first,hashB,ct)) is null,
                    "session cannot borrow another operator authority");
                Check(await InTransaction(l=>l.PrepareAsync(issue with {PolicyRevision=99},propose,first,hashA,ct)) is null,
                    "invented policy denied before preparation");
                var prepared=await InTransaction(l=>l.PrepareAsync(issue,propose,first,hashA,ct));
                Check(prepared.HasValue,"prepare exact proposer under policy and real encrypted factor");
                var challenge=prepared!.Value;
                Check(await InTransaction(l=>l.PrepareAsync(issue,propose,first,hashA,ct)) is null,
                    "one challenge per request stage");
                string real=await CurrentCode(seedA);
                Check(await InTransaction(l=>l.ConsumeAsync(issue,propose,first,Guid.NewGuid(),hashA,real,ct)) is null,
                    "invented challenge denied");
                Check(await InTransaction(l=>l.ConsumeAsync(issue,propose,first,challenge,hashB,real,ct)) is null,
                    "foreign live session cannot consume challenge");
                Check(await InTransaction(l=>l.ConsumeAsync(issue with {Issue=issue.Issue! with {UntilUtc=issue.Issue!.UntilUtc.AddSeconds(1)}},
                    propose,first,challenge,hashA,real,ct)) is null,"changed exact intent commitment denied");
                Check(await InTransaction(l=>l.ConsumeAsync(issue,propose,first,challenge,hashA,new string('A',32),ct)) is null,
                    "backup code cannot substitute real TOTP");
                var step=TotpSha1Verifier.StepAt(await Now());
                string wrong=Enumerable.Range(0,100).Select(n=>n.ToString("D6")).First(c=>
                    Enumerable.Range(-2,5).All(d=>c!=TotpSha1Verifier.ComputeCode(seedA,step+d)));
                Check(await InTransaction(l=>l.ConsumeAsync(issue,propose,first,challenge,hashA,wrong,ct)) is null,
                    "incorrect six digit TOTP denied");
                Check(await Counter(0xa1)==-1&&await Count(1)==0,"negative proofs do not advance C05 counter");
                real=await CurrentCode(seedA);
                var rolled=await InTransaction(l=>l.ConsumeAsync(issue,propose,first,challenge,hashA,real,ct),false);
                Check(rolled is not null,"real TOTP proof accepted inside transaction");
                Check(await Counter(0xa1)==-1&&await Count(1)==0,"rollback reverts proof and global counter together");
                real=await CurrentCode(seedA);
                var committed=await InTransaction(l=>l.ConsumeAsync(issue,propose,first,challenge,hashA,real,ct));
                Check(committed is not null&&committed.ProofId==challenge&&committed.Intent==issue&&
                    committed.Session.ActorId==Actor(0xa1)&&committed.FactorId==Id(0xb1)&&
                    committed.Session.LastValidatedAtUtc==committed.ConsumedAtUtc,"exact persisted proposal proof returned");
                Check(await Counter(0xa1)>=0&&await Count(1)==1,"proof and C05 global counter committed atomically");
                Check(await InTransaction(l=>l.ConsumeAsync(issue,propose,first,challenge,hashA,real,ct)) is null,
                    "consumed challenge cannot replay");
                var other=issue with {RequestId=Id(0x67)};
                var newChallenge=await InTransaction(l=>l.PrepareAsync(other,propose,first,hashA,ct));
                Check(newChallenge.HasValue,"new request can prepare separately");
                Check(await InTransaction(l=>l.ConsumeAsync(other,propose,first,newChallenge!.Value,hashA,real,ct)) is null,
                    "C05 accepted step cannot replay on new root request");
                var foreign=issue with {RequestId=Id(0x68),Scope=scope with {Tenant=TenantId.From(Id(0x22))},
                    Owner=Actor(0x33),OwnerMembershipId=Id(0x43),Issue=issue.Issue! with {ResourceOwner=Actor(0x33)}};
                var foreignChallenge=await InTransaction(l=>l.PrepareAsync(foreign,propose,first,hashA,ct));
                Check(foreignChallenge.HasValue,"separately authorized tenant challenge prepared");
                Check(await InTransaction(l=>l.ConsumeAsync(foreign,propose,first,foreignChallenge!.Value,hashA,real,ct)) is null,
                    "C05 accepted step cannot replay across authorized tenants");
                Check(await Count(1)==1,"replay leaves proof history unchanged");
                Check(await InTransaction(l=>l.PrepareAsync(issue with {Issue=issue.Issue! with {UntilUtc=issue.Issue!.UntilUtc.AddSeconds(1)}},
                    ratify,second,hashB,ct)) is null,"ratification cannot change proposed intent");
                var ratifier=await InTransaction(l=>l.PrepareAsync(issue,ratify,second,hashB,ct));
                Check(ratifier.HasValue,"independent ratifier prepares same exact intent");
                string secondCode=await CurrentCode(seedB);
                Check(await InTransaction(l=>l.ConsumeAsync(issue,ratify,second,ratifier!.Value,hashB,secondCode,ct)) is null,
                    "ratifier cannot consume without transactional finalizer");
                C06RootMfaRatificationEvidence? evidence=null;
                var confirmation=await InTransaction(l=>l.ConsumeAsync(issue,ratify,second,ratifier!.Value,hashB,secondCode,ct,
                    (e,_)=>{evidence=e;return Task.FromResult(false);}));
                Check(confirmation is null&&evidence is not null&&evidence.Ratification.Stage==ratify&&
                    evidence.Ratification.Session.ActorId==Actor(0xa2)&&evidence.Ratification.ProofId!=challenge&&
                    evidence.Ratification.FactorId!=committed!.FactorId&&evidence.Ratification.SessionId!=committed.SessionId&&
                    evidence.Proposal==committed,"independent real ratifier and reconstructed proposer staged");
                Check(await Counter(0xa2)==-1&&await Count(2)==0,"ratifier rolled back until exact root finalizer exists");
            }
            Console.WriteLine($"PASS C06-11 ROOT MFA MYSQL phase={phase} checks={checks}; real TOTP, no root activation");
        }
        finally
        {
            foreach(var data in new[]{factorKey,intentKey,encryptionKey,tokenKey,seedA,seedB,hashA,hashB})
                CryptographicOperations.ZeroMemory(data);
        }
    }
}
