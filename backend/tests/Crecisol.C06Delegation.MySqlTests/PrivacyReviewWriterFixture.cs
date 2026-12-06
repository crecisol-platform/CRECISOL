using System.Data;
using System.Security.Cryptography;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using MySqlConnector;

internal static class PrivacyReviewWriterFixture
{
    // The SQL harness has already created real synthetic MFA intake receipts
    // and explicit fixture review metadata. This is a storage test, not a
    // second real MFA flow or approval of legal policy references.
    internal static async Task Run()
    {
        var dsn=Environment.GetEnvironmentVariable("C06_PRIVACY_REVIEW_WRITER_DSN")
            ??throw new InvalidOperationException("Disposable review fixture DSN required.");
        var cfg=new MySqlConnectionStringBuilder(dsn);
        if(cfg.Server!="127.0.0.1"||cfg.Port==3306||cfg.Database!="crecisol_c05"||
           cfg.UserID!="c06_privacy_review_writer_test")throw new InvalidOperationException("Only isolated review writer fixture allowed.");
        await using var db=new MySqlConnection(cfg.ConnectionString);
        await db.OpenAsync();
        int checks=0;
        void Check(bool value,string label)
        {
            if(!value)throw new InvalidOperationException("C06-11 REVIEW WRITER FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 REVIEW WRITER "+label);
        }
        var ct=CancellationToken.None;
        Guid Id(string hex)=>new(Convert.FromHexString(string.Concat(Enumerable.Repeat(hex,16))),bigEndian:true);
        byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
        var tenant=TenantId.From(Id("11"));
        var foreign=TenantId.From(Id("22"));
        await using(var weaker=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted))
        {
            try
            {
                await new MySqlC06PrivacyReviewLedger(db,weaker).CanPrepareAsync(null!,ct);
                throw new Exception("Weak isolation allowed.");
            }
            catch(InvalidOperationException ex) when(ex.Message=="Serializable privacy review transaction required.")
            {Check(true,"weak transaction isolation denied");}
            await weaker.RollbackAsync();
        }
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable);
        await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        var now=Utc((DateTime)(await clock.ExecuteScalarAsync())!);
        var t=Key(tenant.Value);
        async Task<Dictionary<string,object>> Row(string sql,params (string,object)[] ps)
        {
            await using var cmd=new MySqlCommand(sql,db,tx);
            foreach(var (name,value) in ps)cmd.Parameters.AddWithValue("@"+name,value);
            await using var rows=await cmd.ExecuteReaderAsync();
            if(!await rows.ReadAsync())throw new InvalidOperationException("Missing review fixture row.");
            var result=Enumerable.Range(0,rows.FieldCount).ToDictionary(rows.GetName,rows.GetValue,StringComparer.Ordinal);
            if(await rows.ReadAsync())throw new InvalidOperationException("Ambiguous review fixture row.");
            return result;
        }
        var intake=await Row("""
            SELECT request_id,account_id,right_code,category_code,submitted_at_utc,identity_state
            FROM c06_privacy_request WHERE tenant_id=@t AND account_id=@a
              AND right_code='erase' AND category_code='case-records'
            """,("t",t),("a",Key(Id("31"))));
        var scope=new C06PrivacyReviewScope(tenant,TenantActorId.From(GuidValue(intake,"account_id")),
            GuidValue(intake,"request_id"),(string)intake["right_code"],(string)intake["category_code"]);
        var q=new C06PrivacyReviewRequest(scope,(string)intake["identity_state"]=="mfa-verified",Time(intake,"submitted_at_utc"));
        var policyRow=await Row("""
            SELECT policy_id,revision,approval_ref,purpose_rule_ref,legal_basis_rule_ref,retention_rule_ref,
                   valid_from_utc,valid_until_utc
            FROM c06_privacy_review_policy WHERE tenant_id=@t AND right_code=@right AND category_code=@category
            ORDER BY revision DESC LIMIT 1
            """,("t",t),("right",scope.Right),("category",scope.Category));
        var policy=new C06PrivacyPolicyVersion(tenant,scope.Right,scope.Category,GuidValue(policyRow,"policy_id"),
            Long(policyRow,"revision"),GuidValue(policyRow,"approval_ref"),GuidValue(policyRow,"purpose_rule_ref"),
            GuidValue(policyRow,"legal_basis_rule_ref"),GuidValue(policyRow,"retention_rule_ref"),
            Time(policyRow,"valid_from_utc"),Time(policyRow,"valid_until_utc"),true);
        var basisRow=await Row("""
            SELECT basis_id,revision,policy_id,policy_revision,identity_ref,purpose_ref,legal_ref,retention_ref,
                   hold_ref,verification_ref,applicability,retention_state,retain_until_utc,hold_state,evaluated_at_utc
            FROM c06_privacy_review_basis WHERE tenant_id=@t AND request_id=@q ORDER BY revision DESC LIMIT 1
            """,("t",t),("q",Key(scope.RequestId)));
        var basis=new C06PrivacyAssessmentBasis(scope,GuidValue(basisRow,"basis_id"),Long(basisRow,"revision"),
            GuidValue(basisRow,"policy_id"),Long(basisRow,"policy_revision"),GuidValue(basisRow,"identity_ref"),
            GuidValue(basisRow,"purpose_ref"),GuidValue(basisRow,"legal_ref"),GuidValue(basisRow,"retention_ref"),
            GuidValue(basisRow,"hold_ref"),GuidValue(basisRow,"verification_ref"),
            (C06PrivacyApplicability)Long(basisRow,"applicability"),(C06PrivacyRetention)Long(basisRow,"retention_state"),
            basisRow["retain_until_utc"] is DBNull?null:Time(basisRow,"retain_until_utc"),
            (C06PrivacyHold)Long(basisRow,"hold_state"),Time(basisRow,"evaluated_at_utc"),true);
        async Task<C06PrivacyReviewerAuthority> Authority(Guid reviewer)
        {
            var row=await Row("""
                SELECT authority_id,revision,reviewer_membership_id,account_revision,membership_revision,
                       authority_ref,may_assess,may_attest,valid_from_utc,valid_until_utc
                FROM c06_privacy_review_authority WHERE tenant_id=@t AND request_id=@q AND reviewer_account_id=@a
                ORDER BY revision DESC LIMIT 1
                """,("t",t),("q",Key(scope.RequestId)),("a",Key(reviewer)));
            return new(scope,TenantActorId.From(reviewer),GuidValue(row,"reviewer_membership_id"),
                GuidValue(row,"authority_id"),Long(row,"revision"),Long(row,"account_revision"),Long(row,"membership_revision"),
                GuidValue(row,"authority_ref"),true,Long(row,"may_assess")==1,Long(row,"may_attest")==1,
                Time(row,"valid_from_utc"),Time(row,"valid_until_utc"),null);
        }
        var first=await Authority(Id("32"));var second=await Authority(Id("34"));
        C06OperationalMembershipContext Context(C06PrivacyReviewerAuthority a)
        {
            var factor=Guid.NewGuid();
            return C06OperationalMembershipContext.VerifyLockedServerEvidence(new C06LockedIdentityEvidence
            {
                VerifiedHostTenant=tenant,SessionTenant=tenant,MembershipTenant=tenant,
                SessionActor=a.Reviewer,AccountActor=a.Reviewer,MembershipActor=a.Reviewer,FactorActor=a.Reviewer,
                SessionMembershipId=a.MembershipId,MembershipId=a.MembershipId,SessionFactorId=factor,FactorId=factor,
                SessionRevision=1,AccountRevisionInSession=a.AccountRevision,CurrentAccountRevision=a.AccountRevision,
                MembershipRevisionInSession=a.MembershipRevision,CurrentMembershipRevision=a.MembershipRevision,
                FactorRevision=1,VerifiedHostRevision=1,TenantCatalogRevision=1,
                VerifiedHostAddressMode=TenantAddressMode.Subdomain,TenantCatalogAddressMode=TenantAddressMode.Subdomain,
                SessionNotRevoked=true,AccountActive=true,AccountMailboxVerified=true,MembershipActive=true,FactorActive=true,
                SessionIssuedAtUtc=now.AddMinutes(-2),SessionLastSeenAtUtc=now.AddMinutes(-1),
                SessionExpiresAtUtc=now.AddMinutes(20),MfaVerifiedAtUtc=now.AddMinutes(-2),
                MembershipGrantedAtUtc=now.AddMinutes(-5),MembershipExpiresAtUtc=now.AddHours(2),
                ServerNowUtc=now,ServerIdleMinutes=30
            });
        }
        var identity=Context(first);var otherIdentity=Context(second);var session=Guid.NewGuid();var secondSession=Guid.NewGuid();
        var intent=new C06PrivacyReviewIntent(scope,C06PrivacyReviewCommand.Assess,policy.PolicyId,policy.Revision,
            basis.BasisId,basis.Revision,first.AuthorityId,first.Revision,Guid.Empty,0,C06PrivacyReviewOutcome.Deferred);
        C06PrivacyReviewProof Proof(C06PrivacyReviewIntent i,C06OperationalMembershipContext c,Guid sid)=>
            new(i,c.TenantId,c.ActorId,c.MembershipId,sid,c.SessionRevision,c.AccountRevision,c.MembershipRevision,now);
        var evidence=new C06LockedPrivacyReviewEvidence
        {
            Identity=identity,SessionId=session,Intent=intent,Request=q,Policy=policy,Basis=basis,Authority=first,
            Previous=null,PreviousReviewerAuthority=null,Proof=Proof(intent,identity,session),NowUtc=now
        };
        var writer=new MySqlC06PrivacyReviewLedger(db,tx);
        var key=RandomNumberGenerator.GetBytes(32);
        try
        {
            Task<C06PrivacyReviewEvent?> Append(C06LockedPrivacyReviewEvidence e)=>writer.AppendAsync(e,e.SessionId,key,ct);
            async Task<long> Count()
            {
                await using var cmd=new MySqlCommand("SELECT COUNT(*) FROM c06_privacy_review_event",db,tx);
                return Convert.ToInt64(await cmd.ExecuteScalarAsync());
            }
            Check(await Count()==0,"empty review history");
            Check(await writer.CanPrepareAsync(evidence with {Proof=null},ct),"exact stored metadata eligible to prepare");
            Check(await Append(evidence with {Proof=null}) is null,"synthetic missing proof denies");
            Check(await writer.AppendAsync(evidence,secondSession,key,ct) is null,"wrong verified session denies");
            Check(await writer.AppendAsync(evidence,session,new byte[31],ct) is null,"invalid HMAC key denies");
            Check(await Append(evidence with {Policy=policy with {ApprovalEvidenceId=Guid.NewGuid()}}) is null,
                "forged policy approval reference denied by SQL comparison");
            Check(await Append(evidence with {Basis=basis with {VerificationEvidenceId=Guid.NewGuid()}}) is null,
                "forged verification reference denied by SQL comparison");
            Check(await Append(evidence with {Authority=first with {AuthorityEvidenceId=Guid.NewGuid()}}) is null,
                "forged authority reference denied by SQL comparison");
            var foreignScope=scope with {Tenant=foreign};
            Check(await Append(evidence with {Intent=intent with {Scope=foreignScope}}) is null,"foreign request cannot append");
            Check(await Append(evidence with {Request=q with {SubmittedAtUtc=q.SubmittedAtUtc.AddSeconds(-1)}}) is null,
                "caller cannot alter receipt chronology");
            var positiveIntent=intent with {Outcome=C06PrivacyReviewOutcome.FurtherReview};
            Check(await Append(evidence with {Intent=positiveIntent,Basis=basis with {Hold=C06PrivacyHold.Clear},
                Proof=Proof(positiveIntent,identity,session)}) is null,"falsified cleared hold denied by actual evidence");
            Check(await Count()==0,"denied decisions leave no event");
            var digest=MySqlC06PrivacyReviewLedger.Digest(evidence,session,key);
            var otherDigest=MySqlC06PrivacyReviewLedger.Digest(evidence,secondSession,key);
            var outcomeDigest=MySqlC06PrivacyReviewLedger.Digest(evidence with {Intent=positiveIntent},session,key);
            try
            {
                Check(!digest.SequenceEqual(otherDigest),"digest bound to session");
                Check(!digest.SequenceEqual(outcomeDigest),"digest bound to exact decision");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(digest);
                CryptographicOperations.ZeroMemory(otherDigest);
                CryptographicOperations.ZeroMemory(outcomeDigest);
            }
            var assessment=await Append(evidence)??throw new InvalidOperationException("Assessment denied.");
            Check(assessment.Revision==1&&assessment.EventId!=Guid.Empty&&assessment.Outcome==C06PrivacyReviewOutcome.Deferred,
                "real parameterized deferred assessment");
            Check(await Count()==1,"first event persisted within transaction");
            Check(await Append(evidence) is null,"stale absence denies replay");
            var attest=intent with {Command=C06PrivacyReviewCommand.Attest,PreviousEventId=assessment.EventId,
                ExpectedRevision=1,AuthorityId=second.AuthorityId,AuthorityRevision=second.Revision};
            var attesting=evidence with {Identity=otherIdentity,SessionId=secondSession,Intent=attest,Authority=second,
                Previous=assessment,PreviousReviewerAuthority=first,Proof=Proof(attest,otherIdentity,secondSession)};
            Check(await Append(attesting with {PreviousReviewerAuthority=first with {AuthorityEvidenceId=Guid.NewGuid()}}) is null,
                "forged original reviewer reference denied");
            Check(await Append(attesting with {Previous=assessment with {RecordedAtUtc=now.AddMilliseconds(-1)}}) is null,
                "independent latest event comparison rejects altered history");
            Check(await Append(attesting with {Proof=Proof(intent,identity,session)}) is null,"old proof cannot attest");
            var independent=await Append(attesting)??throw new InvalidOperationException("Independent attestation denied.");
            Check(independent.Revision==2&&independent.PreviousEventId==assessment.EventId&&independent.Reviewer==second.Reviewer&&
                independent.Outcome==assessment.Outcome,"independent attestation persisted");
            Check(await Append(attesting) is null,"stale attestation denied");
            Check(await Count()==2,"both immutable events remain");
            await tx.RollbackAsync();
            await using(var verify=new MySqlCommand("SELECT COUNT(*) FROM c06_privacy_review_event",db))
                Check(Convert.ToInt64(await verify.ExecuteScalarAsync())==0,"caller rollback removes all uncommitted events");
            async Task Denied(string sql,string label)
            {
                try
                {
                    await using var command=new MySqlCommand(sql,db);
                    await command.ExecuteNonQueryAsync();
                    throw new Exception("Unexpected fixture privilege: "+label);
                }
                catch(MySqlException ex) when(ex.Number is 1142 or 1143){Check(true,label);}
            }
            await Denied("SELECT protected_detail FROM c06_privacy_request","writer cannot read private request detail");
            await Denied("UPDATE c06_privacy_review_event SET outcome_code=4","writer cannot alter event");
            await Denied("DELETE FROM c06_privacy_review_event","writer cannot delete event");
            await Denied("UPDATE c06_privacy_review_policy SET withdrawn_at_utc=UTC_TIMESTAMP(6)","writer cannot administer policy");
            await Denied("UPDATE c06_privacy_review_authority SET revoked_at_utc=UTC_TIMESTAMP(6)","writer cannot administer authority");
            Console.WriteLine($"PASS C06-11 PRIVACY REVIEW WRITER MYSQL checks={checks}; synthetic proof and policy metadata only, no HTTP or fulfilment");
        }
        finally{CryptographicOperations.ZeroMemory(key);}
    }

    private static DateTimeOffset Utc(DateTime v)=>new(DateTime.SpecifyKind(v,DateTimeKind.Utc));
    private static DateTimeOffset Time(Dictionary<string,object> row,string name)=>Utc((DateTime)row[name]);
    private static long Long(Dictionary<string,object> row,string name)=>Convert.ToInt64(row[name]);
    private static Guid GuidValue(Dictionary<string,object> row,string name)=>
        row[name] is DBNull?Guid.Empty:new Guid((byte[])row[name],bigEndian:true);
}
