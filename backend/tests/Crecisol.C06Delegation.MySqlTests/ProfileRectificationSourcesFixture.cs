using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using MySqlConnector;

internal static class ProfileRectificationSourcesFixture
{
    // Disposable fixture only, before any SQL write. No actual user content
    // or production key. Stdout is captured by the shell as the sealed hex.
    internal static void SealSynthetic()
    {
        if(Environment.GetEnvironmentVariable("C06_RECTIFICATION_SEAL_FIXTURE")!="synthetic-only")
            throw new InvalidOperationException("Disposable synthetic sealing fixture required.");
        string Arg(string name)=>Environment.GetEnvironmentVariable("C06_RECT_SEAL_"+name)??
            throw new InvalidOperationException("Missing synthetic fixture value.");
        Guid Id(string name)=>new(Convert.FromHexString(Arg(name)),bigEndian:true);
        var scope=new C06PrivacyReviewScope(TenantId.From(Id("TENANT")),TenantActorId.From(Id("SUBJECT")),Id("REQUEST"),"rectify","profile");
        var updated=DateTimeOffset.ParseExact(Arg("UPDATED"),"yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'",
            CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal);
        var binding=new C06ProfileRectificationBinding(scope,new(Id("PLAN"),3),new(Id("TARGET"),3),
            C06ProfileRectificationPolicy.Handler,Id("APPROVAL"),Id("VERIFICATION"),Id("REPLACEMENT"),updated,
            int.Parse(Arg("PHOTO"),CultureInfo.InvariantCulture));
        var key=Convert.FromHexString(Arg("KEY"));
        try
        {
            var sealedName=C06ProfileRectificationReplacementEnvelope.Seal(key,4,binding,"Nombre corregido de prueba")??
                throw new InvalidOperationException("Synthetic replacement sealing denied.");
            Console.WriteLine(Convert.ToHexString(sealedName));
            CryptographicOperations.ZeroMemory(sealedName);
        }
        finally{CryptographicOperations.ZeroMemory(key);}
    }

    internal static async Task Run(string phase)
    {
        if(phase is not ("current" or "withdrawn" or "replacement-missing" or "replacement-current" or "replacement-withdrawn" or "replacement-terminal"))
            throw new InvalidOperationException("Unknown rectification source phase.");
        bool replacementPhase=phase.StartsWith("replacement-",StringComparison.Ordinal);
        var cfg=new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("C06_RECTIFICATION_SOURCE_DSN")??
            throw new InvalidOperationException("Disposable rectification source DSN required."));
        if(cfg.Server!="127.0.0.1"||cfg.Port is 0 or 3306||cfg.Database!="crecisol_c05"||
           cfg.UserID!=(replacementPhase?"c06_rect_replacement_test":"c06_rectification_source_test"))
            throw new InvalidOperationException("Only isolated rectification source fixture allowed.");
        await using var db=new MySqlConnection(cfg.ConnectionString);await db.OpenAsync();
        var ct=CancellationToken.None;int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 RECTIFICATION SOURCE FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 RECTIFICATION SOURCE "+label);
        }
        async Task NoPrivilege(string sql,string label)
        {
            await using var cmd=new MySqlCommand(sql,db);
            try
            {
                await cmd.ExecuteNonQueryAsync(ct);
                throw new InvalidOperationException("Unexpected rectification source privilege.");
            }
            catch(MySqlException ex) when(ex.Number is 1142 or 1143){Check(true,label);}
        }
        await NoPrivilege("SELECT protected_profile FROM c05_identity_scoped_profile LIMIT 1","no protected profile payload");
        await NoPrivilege("SELECT photo_png FROM c05_identity_scoped_profile LIMIT 1","no original photo payload");
        await NoPrivilege("SELECT protected_detail FROM c06_privacy_request LIMIT 1","no request payload");
        await NoPrivilege("UPDATE c06_privacy_profile_rectification_source SET commitment_key_version=2 WHERE 1=0","no source update privilege");
        await NoPrivilege("UPDATE c06_privacy_profile_rectification_replacement SET encryption_key_version=2 WHERE 1=0","no replacement update privilege");
        if(!replacementPhase)await NoPrivilege("SELECT replacement_envelope FROM c06_privacy_profile_rectification_replacement LIMIT 1",
            "metadata principal cannot read replacement envelope");
        if(phase=="replacement-terminal")
        {
            // Compile/run the exact terminal source with the established
            // read-only fixture principal. No fake proof or content.
            byte[] RejectProtector(byte[] data,string purpose)=>throw new InvalidOperationException("Protector must not be called.");
            async Task DenyTerminal(IsolationLevel isolation,string expected,string label)
            {
                await using var terminalTx=await db.BeginTransactionAsync(isolation,ct);
                try
                {
                    await new MySqlC06ProfileRectificationTerminal(db,terminalTx,RejectProtector,RejectProtector)
                        .StageAndPublishAsync(null,ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,
                            ReadOnlyMemory<byte>.Empty,0,ReadOnlyMemory<byte>.Empty,0,
                            ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,ct);
                    throw new InvalidOperationException("Unexpected terminal success.");
                }
                catch(InvalidOperationException ex) when(ex.Message==expected){Check(true,label);}
                await terminalTx.RollbackAsync(ct);
            }
            await NoPrivilege("SELECT execution_id FROM c06_privacy_profile_rectification_execution LIMIT 1",
                "replacement principal cannot read terminal evidence");
            await NoPrivilege("INSERT INTO c06_privacy_profile_rectification_execution(tenant_id) SELECT tenant_id FROM c06_privacy_profile_rectification_source WHERE 1=0",
                "replacement principal cannot append terminal evidence");
            await DenyTerminal(IsolationLevel.ReadCommitted,"Serializable rectification terminal transaction required.",
                "rectification terminal weak isolation denied");
            await DenyTerminal(IsolationLevel.Serializable,"Exact rectification terminal denied.",
                "rectification terminal missing consumed proof denied");
            async Task DenyPhotoWriter(IsolationLevel isolation,string expected,string label)
            {
                await using var photoTx=await db.BeginTransactionAsync(isolation,ct);
                try
                {
                    await new MySqlC06ProfilePhotoMinimizationWriter(db,photoTx).StageAfterMfaAsync(null,
                        ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,
                        0,ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,ct);
                    throw new InvalidOperationException("Unexpected photo writer success.");
                }
                catch(InvalidOperationException ex) when(ex.Message==expected){Check(true,label);}
                await photoTx.RollbackAsync(ct);
            }
            await DenyPhotoWriter(IsolationLevel.ReadCommitted,"Serializable photo minimization writer transaction required.",
                "photo minimization writer weak isolation denied");
            await DenyPhotoWriter(IsolationLevel.Serializable,"Exact photo minimization stage denied.",
                "photo minimization writer missing consumed proof denied");
            async Task DenyPhotoTerminal(IsolationLevel isolation,string expected,string label)
            {
                await using var photoTx=await db.BeginTransactionAsync(isolation,ct);
                try
                {
                    await new MySqlC06ProfilePhotoMinimizationTerminal(db,photoTx).StageAndPublishAsync(null,
                        ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,
                        0,ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,ct);
                    throw new InvalidOperationException("Unexpected photo terminal success.");
                }
                catch(InvalidOperationException ex) when(ex.Message==expected){Check(true,label);}
                await photoTx.RollbackAsync(ct);
            }
            await DenyPhotoTerminal(IsolationLevel.ReadCommitted,"Serializable photo minimization terminal transaction required.",
                "photo minimization terminal weak isolation denied");
            await DenyPhotoTerminal(IsolationLevel.Serializable,"Exact photo minimization terminal denied.",
                "photo minimization terminal missing consumed proof denied");
            Console.WriteLine($"PASS C06-11 PROFILE RECTIFICATION TERMINAL NEGATIVE MYSQL checks={checks}; no effect");
            return;
        }
        await using(var weak=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct))
        {
            try
            {
                await new MySqlC06ProfileRectificationSources(db,weak).ReadExactAsync(null,null,null,default,ct);
                throw new InvalidOperationException("Weak rectification source isolation allowed.");
            }
            catch(InvalidOperationException ex) when(ex.Message=="Serializable rectification source transaction required.")
            {Check(true,"weak isolation denied");}
            if(replacementPhase)
            {
                try
                {
                    await new MySqlC06ProfileRectificationReplacementSources(db,weak)
                        .ReadVerifiedAsync(null,null,null,default,0,ReadOnlyMemory<byte>.Empty,ReadOnlyMemory<byte>.Empty,
                            ReadOnlyMemory<byte>.Empty,ct);
                    throw new InvalidOperationException("Weak replacement isolation allowed.");
                }
                catch(InvalidOperationException ex) when(ex.Message=="Serializable rectification replacement transaction required.")
                {Check(true,"weak replacement isolation denied");}
            }
            await weak.RollbackAsync(ct);
        }
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        var now=Time((DateTime)(await clock.ExecuteScalarAsync(ct))!);
        Guid Id(string hex)=>new(Convert.FromHexString(string.Concat(Enumerable.Repeat(hex,16))),bigEndian:true);
        byte[] Key(Guid id)=>id.ToByteArray(bigEndian:true);
        var tenant=TenantId.From(Id("11"));var subject=TenantActorId.From(Id("31"));
        async Task<Dictionary<string,object>> Row(string sql,params (string,object)[] ps)
        {
            await using var cmd=new MySqlCommand(sql,db,tx);
            foreach(var (name,value) in ps)cmd.Parameters.AddWithValue("@"+name,value);
            await using var row=await cmd.ExecuteReaderAsync(ct);
            if(!await row.ReadAsync(ct))throw new InvalidOperationException("Missing rectification fixture row.");
            var values=Enumerable.Range(0,row.FieldCount).ToDictionary(row.GetName,row.GetValue,StringComparer.Ordinal);
            if(await row.ReadAsync(ct))throw new InvalidOperationException("Ambiguous rectification fixture row.");
            return values;
        }
        Guid G(Dictionary<string,object> r,string col)=>new((byte[])r[col],bigEndian:true);
        long L(Dictionary<string,object> r,string col)=>Convert.ToInt64(r[col]);
        C06PrivacyVersionRef V(Dictionary<string,object> r,string id,string revision)=>new(G(r,id),L(r,revision));
        var request=await Row("""
            SELECT request_id FROM c06_privacy_request
            WHERE tenant_id=@t AND account_id=@a AND right_code='rectify' AND category_code='profile'
            """,("t",Key(tenant.Value)),("a",Key(subject.Value)));
        var scope=new C06PrivacyReviewScope(tenant,subject,G(request,"request_id"),"rectify","profile");
        var t=Key(tenant.Value);var q=Key(scope.RequestId);
        var p=await Row("""
            SELECT plan_id,revision,attestation_id,attestation_revision,policy_id,policy_revision,basis_id,basis_revision,
              response_template_id,response_template_revision,handler_id,handler_revision,target_id,target_revision,
              effect_code,approval_ref,valid_from_utc,valid_until_utc,protected_records_excluded
            FROM c06_privacy_resolution_plan WHERE tenant_id=@t AND request_id=@q AND revision=3
            """,("t",t),("q",q));
        var x=await Row("""
            SELECT target_id,revision,handler_id,handler_revision,verification_ref,protected_records_excluded
            FROM c06_privacy_resolution_target WHERE tenant_id=@t AND request_id=@q AND revision=3
            """,("t",t),("q",q));
        // Assertions about approval are deliberately kept true in both phases.
        // A revoked DB row must deny even if the caller asserts it is current.
        var plan=new C06PrivacyResolutionPlan(scope,V(p,"plan_id","revision"),V(p,"attestation_id","attestation_revision"),
            V(p,"policy_id","policy_revision"),V(p,"basis_id","basis_revision"),V(p,"response_template_id","response_template_revision"),
            V(p,"handler_id","handler_revision"),V(p,"target_id","target_revision"),(C06PrivacyResolutionEffect)L(p,"effect_code"),
            G(p,"approval_ref"),Time((DateTime)p["valid_from_utc"]),Time((DateTime)p["valid_until_utc"]),true,
            L(p,"protected_records_excluded")==1);
        var target=new C06PrivacyResolutionTarget(scope,V(x,"target_id","revision"),V(x,"handler_id","handler_revision"),
            G(x,"verification_ref"),now,true,L(x,"protected_records_excluded")==1);
        var store=new MySqlC06ProfileRectificationSources(db,tx);
        Task<C06ProfileRectificationStoredSource?> Read(C06PrivacyReviewScope s,C06PrivacyResolutionPlan? pl,C06PrivacyResolutionTarget? tg)=>
            store.ReadExactAsync(s,pl,tg,now,ct);
        if(replacementPhase)
        {
            byte[] FixtureBytes(string name)=>Convert.FromHexString(Environment.GetEnvironmentVariable(name)??
                throw new InvalidOperationException("Disposable replacement vector required."));
            var key=FixtureBytes("C06_RECTIFICATION_VECTOR_KEY");
            var profile=FixtureBytes("C06_RECTIFICATION_VECTOR_PROFILE");
            var photo=FixtureBytes("C06_RECTIFICATION_VECTOR_PHOTO");
            var replacement=FixtureBytes("C06_RECTIFICATION_VECTOR_REPLACEMENT");
            var encryptionKey=FixtureBytes("C06_RECTIFICATION_VECTOR_ENCRYPTION_KEY");
            C06VerifiedProfileReplacement? retained=null;
            byte[] Alter(byte[] data)=>data.Length==0?new byte[]{1}:data.Select((b,i)=>i==0?(byte)(b^1):b).ToArray();
            try
            {
                var reader=new MySqlC06ProfileRectificationReplacementSources(db,tx);
                Task<C06VerifiedProfileReplacement?> Verified(C06PrivacyReviewScope s,C06PrivacyResolutionPlan p,
                    C06PrivacyResolutionTarget x,long version,byte[] k,byte[] old,byte[] png)=>
                    reader.ReadVerifiedAsync(s,p,x,now,version,k,old,png,ct);
                var found=await Verified(scope,plan,target,1,key,profile,photo);
                if(phase=="replacement-current")
                {
                    Check(found is not null&&found.Binding.ReplacementEvidenceId==Id("da"),"replacement exact database envelope committed");
                    var stored=found!;retained=stored;
                    Check(stored.IsActiveIn(db,tx),"replacement handle bound to active source transaction");
                    await using(var otherConnection=new MySqlConnection(cfg.ConnectionString))
                    {
                        await otherConnection.OpenAsync(ct);
                        await using var otherTransaction=await otherConnection.BeginTransactionAsync(IsolationLevel.Serializable,ct);
                        Check(!stored.IsActiveIn(otherConnection,otherTransaction),"replacement handle cannot transfer transaction");
                        await otherTransaction.RollbackAsync(ct);
                    }
                    var actual=await Row("""
                        SELECT replacement_envelope,encryption_key_version FROM c06_privacy_profile_rectification_replacement
                        WHERE tenant_id=@t AND request_id=@q AND plan_revision=3
                        """,("t",t),("q",q));
                    Check(((byte[])actual["replacement_envelope"]).SequenceEqual(replacement)&&L(actual,"encryption_key_version")==4&&
                        C06ProfileRectificationReplacementEnvelope.Open(encryptionKey,4,stored.Binding,(byte[])actual["replacement_envelope"])?.Value==
                            "Nombre corregido de prueba","replacement real persisted AES-GCM roundtrip");
                    Check(stored.OpenAuthorized(db,tx,null,true,1,key,profile,photo,4,encryptionKey) is null,
                        "replacement verified handle is not authorization");
                    Check(!stored.ToString().Contains(scope.RequestId.ToString(),StringComparison.OrdinalIgnoreCase),
                        "replacement handle diagnostic redacted");
                    Check(await Verified(scope,plan,target,2,key,profile,photo) is null,"replacement wrong commitment version denied");
                    Check(await Verified(scope,plan,target,1,Alter(key),profile,photo) is null,"replacement wrong commitment key denied");
                    Check(await Verified(scope,plan,target,1,key,Alter(profile),photo) is null,"replacement changed profile denied");
                    Check(await Verified(scope,plan,target,1,key,profile,Alter(photo)) is null,"replacement changed photo denied");
                    Check(await Verified(scope,plan with {ApprovalEvidenceId=Guid.NewGuid()},target,1,key,profile,photo) is null,
                        "replacement substituted plan approval denied");
                    Check(await Verified(scope,plan,target with {VerificationEvidenceId=Guid.NewGuid()},1,key,profile,photo) is null,
                        "replacement substituted target approval denied");
                    var foreign=scope with {Tenant=TenantId.From(Id("22"))};
                    Check(await Verified(foreign,plan with {Scope=foreign},target with {Scope=foreign},1,key,profile,photo) is null,
                        "replacement foreign tenant denied");
                }
                else Check(found is null,phase=="replacement-missing"?"replacement absent payload denied":"replacement withdrawn plan denied");
            }
            finally
            {
                foreach(var bytes in new[]{key,profile,photo,replacement,encryptionKey})CryptographicOperations.ZeroMemory(bytes);
            }
            await tx.RollbackAsync(ct);
            if(retained is not null)Check(!retained.IsActiveIn(db,tx),"replacement handle invalid after rollback");
            Console.WriteLine($"PASS C06-11 PROFILE RECTIFICATION REPLACEMENT MYSQL phase={phase} checks={checks}; authenticated ciphertext only, no effect");
            return;
        }
        if(phase=="current")
        {
            var source=await Read(scope,plan,target)??throw new InvalidOperationException("Expected exact rectification source metadata.");
            Check(source.Binding.Scope==scope&&source.Binding.Plan==plan.Version&&source.Binding.Target==target.Version&&
                source.Binding.ReplacementEvidenceId==Id("da")&&source.CommitmentKeyVersion==1&&source.RecordedAtUtc<=now,
                "current exact source metadata");
            // Binary fixtures only. Independent Python HMAC covers the exact
            // prior disposable row bytes and synthetic replacement; this
            // does NOT assert successful decryption or legal authorization.
            byte[] FixtureBytes(string name)=>Convert.FromHexString(Environment.GetEnvironmentVariable(name)??
                throw new InvalidOperationException("Disposable rectification vector required."));
            var key=FixtureBytes("C06_RECTIFICATION_VECTOR_KEY");
            var profile=FixtureBytes("C06_RECTIFICATION_VECTOR_PROFILE");
            var photo=FixtureBytes("C06_RECTIFICATION_VECTOR_PHOTO");
            var replacement=FixtureBytes("C06_RECTIFICATION_VECTOR_REPLACEMENT");
            byte[] Alter(byte[] b)=>b.Length==0?new byte[]{1}:b.Select((v,i)=>i==0?(byte)(v^1):v).ToArray();
            try
            {
                Check(source.MatchesCiphertexts(1,key,profile,photo,replacement),"exact independent source commitment");
                Check(!source.MatchesCiphertexts(2,key,profile,photo,replacement),"wrong commitment key version");
                Check(!source.MatchesCiphertexts(1,Alter(key),profile,photo,replacement),"wrong dedicated key");
                Check(!source.MatchesCiphertexts(1,key,Alter(profile),photo,replacement),"changed prior encrypted row");
                Check(!source.MatchesCiphertexts(1,key,profile,Alter(photo),replacement),"changed original photo");
                Check(!source.MatchesCiphertexts(1,key,profile,photo,Alter(replacement)),"changed approved replacement");
            }
            finally
            {
                foreach(var bytes in new[]{key,profile,photo,replacement})CryptographicOperations.ZeroMemory(bytes);
            }
            foreach(var wrong in new[]{
                plan with {ApprovalEvidenceId=Guid.NewGuid()},
                plan with {Version=plan.Version with {Id=Guid.NewGuid()}},
                plan with {Version=plan.Version with {Revision=2}},
                plan with {Attestation=plan.Attestation with {Revision=3}},
                plan with {Basis=plan.Basis with {Id=Guid.NewGuid()}},
                plan with {ResponseTemplate=plan.ResponseTemplate with {Revision=2}},
                plan with {CurrentApproved=false},
                plan with {ProtectedRecordsExcluded=false}
            })Check(await Read(scope,wrong,target) is null,"substituted plan metadata denied");
            foreach(var wrong in new[]{
                target with {VerificationEvidenceId=Guid.NewGuid()},
                target with {Version=target.Version with {Id=Guid.NewGuid()}},
                target with {Version=target.Version with {Revision=2}},
                target with {VerifiedAtUtc=now.AddSeconds(-1)},
                target with {CurrentVerified=false}
            })Check(await Read(scope,plan,wrong) is null,"substituted target metadata denied");
            foreach(var wrong in new[]{scope with {Tenant=TenantId.From(Id("22"))},scope with {Subject=TenantActorId.From(Id("32"))},
                scope with {RequestId=Guid.NewGuid()},scope with {Right="access"}})
                Check(await Read(wrong,plan with {Scope=wrong},target with {Scope=wrong}) is null,"foreign source scope denied");
            Check(await Read(scope,null,target) is null&&await Read(scope,plan,null) is null,"missing sources denied");
            Check(!source.ToString().Contains(scope.RequestId.ToString(),StringComparison.OrdinalIgnoreCase),"source diagnostic redacted");
        }
        else Check(await Read(scope,plan,target) is null,"withdrawn source cannot revive despite asserted approval");
        await tx.RollbackAsync(ct);
        Console.WriteLine($"PASS C06-11 PROFILE RECTIFICATION SOURCES MYSQL phase={phase} checks={checks}; source metadata and ciphertext commitment only");
    }
    private static DateTimeOffset Time(DateTime value)=>new(DateTime.SpecifyKind(value,DateTimeKind.Utc));
}
