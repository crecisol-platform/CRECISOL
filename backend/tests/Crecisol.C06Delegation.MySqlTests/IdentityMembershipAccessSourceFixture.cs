using System.Data;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using MySqlConnector;

internal static class IdentityMembershipAccessSourceFixture
{
    internal static async Task Run(string phase)
    {
        if(phase is not ("seal" or "current" or "stale"))throw new InvalidOperationException("Invalid fixture phase.");
        var cfg=new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("C06_IDENTITY_MEMBER_DSN")??"");
        if(cfg.Server!="127.0.0.1"||cfg.Database!="crecisol_c05"||cfg.UserID!="c06_identity_member_test"||
           cfg.Port is 0 or 3306)throw new InvalidOperationException("Disposable identity fixture required.");
        static Guid Id(string n)=>new(Convert.FromHexString(Environment.GetEnvironmentVariable(n)??""),true);
        static byte[] Key(Guid id)=>id.ToByteArray(true);
        static DateTimeOffset Time(DateTime d)=>new(DateTime.SpecifyKind(d,DateTimeKind.Utc));
        var tenant=TenantId.From(Id("C06_IM_T"));var subject=TenantActorId.From(Id("C06_IM_A"));
        var request=Id("C06_IM_Q");var target=new C06PrivacyVersionRef(Id("C06_IM_TARGET"),1);
        var verification=Id("C06_IM_VERIFY");var key=Convert.FromHexString(Environment.GetEnvironmentVariable("C06_IM_KEY")??"");
        if(key.Length!=32||key.All(x=>x==0))throw new InvalidOperationException("Fixture key required.");
        var scope=new C06PrivacyReviewScope(tenant,subject,request,"access","identity");
        var ct=CancellationToken.None;int checks=0;
        void Check(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException("Identity membership source: "+message);
            checks++;Console.WriteLine("PASS C06-11 IDENTITY MEMBERSHIP SOURCE "+message);
        }
        await using var db=new MySqlConnection(cfg.ConnectionString);await db.OpenAsync(ct);
        try
        {
            await using(var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct))
            {
                await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
                var now=Time((DateTime)(await clock.ExecuteScalarAsync(ct))!);
                if(phase=="seal")
                {
                    // Independent fixture encoder of the selected metadata.
                    await using var cmd=new MySqlCommand("""
                        SELECT m.membership_id,a.security_revision,m.approval_revision,m.role_code,m.profile_kind,
                          m.granted_at_utc,m.expires_at_utc,m.changed_at_utc,a.created_at_utc,a.mailbox_verified_at_utc
                        FROM c06_privacy_request q JOIN c05_identity_membership m
                          ON m.tenant_id=q.tenant_id AND m.membership_id=q.membership_id AND m.account_id=q.account_id
                        JOIN c05_identity_account a ON a.account_id=q.account_id
                        WHERE q.tenant_id=@t AND q.request_id=@q AND q.account_id=@a
                          AND q.right_code='access' AND q.category_code='identity' FOR SHARE
                        """,db,tx);
                    cmd.Parameters.AddWithValue("@t",Key(tenant.Value));cmd.Parameters.AddWithValue("@q",Key(request));
                    cmd.Parameters.AddWithValue("@a",Key(subject.Value));
                    byte[] digest;
                    await using(var row=await cmd.ExecuteReaderAsync(ct))
                    {
                        if(!await row.ReadAsync(ct))throw new InvalidOperationException("Genuine intake required.");
                        using var b=new MemoryStream();using var w=new BinaryWriter(b,Encoding.UTF8,true);
                        w.Write("CRECISOL/C06/identity-membership-access/v1");
                        foreach(var id in new[]{Guid.Parse("7f060011-b101-4000-8000-000000000001"),tenant.Value,subject.Value,request,target.Id})w.Write(Key(id));
                        w.Write(1L);w.Write(Key(verification));w.Write((byte[])row.GetValue(0));
                        w.Write(row.GetInt64(1));w.Write(row.GetInt64(2));w.Write(1L);
                        w.Write(row.GetString(3));w.Write(Convert.ToInt32(row.GetValue(4)));
                        for(int i=5;i<=9;i++)w.Write(Time(row.GetDateTime(i)).UtcTicks);
                        w.Flush();var bytes=b.ToArray();
                        try{digest=HMACSHA256.HashData(key,bytes);}
                        finally{CryptographicOperations.ZeroMemory(bytes);if(b.TryGetBuffer(out var segment))CryptographicOperations.ZeroMemory(segment.AsSpan());}
                        if(await row.ReadAsync(ct))throw new InvalidOperationException("Ambiguous fixture scope.");
                    }
                    await tx.RollbackAsync(ct);Console.WriteLine(Convert.ToHexString(digest));return;
                }
                var source=new MySqlC06IdentityMembershipAccessSource(db,tx);
                var result=await source.ReadLockedAsync(scope,target,verification,1,key,now,ct);
                if(phase=="stale")
                {
                    Check(result is null,"superseded target denied");await tx.RollbackAsync(ct);return;
                }
                Check(result is not null&&result.RoleCode.Length>0&&result.GrantedAtUtc<=now&&result.ExpiresAtUtc>now,
                    "exact current subject metadata");
                Check(result!.ToString()=="C06IdentityMemberProjection[redacted;not_authorization]","redacted diagnostics");
                Check(await source.ReadLockedAsync(scope with {Tenant=TenantId.From(Guid.NewGuid())},target,verification,1,key,now,ct) is null,"other tenant denied");
                Check(await source.ReadLockedAsync(scope with {Subject=TenantActorId.From(Guid.NewGuid())},target,verification,1,key,now,ct) is null,"other subject denied");
                Check(await source.ReadLockedAsync(scope with {Category="security"},target,verification,1,key,now,ct) is null,"other category denied");
                Check(await source.ReadLockedAsync(scope with {Right="erase"},target,verification,1,key,now,ct) is null,"other right denied");
                Check(await source.ReadLockedAsync(scope,target,Guid.NewGuid(),1,key,now,ct) is null,"wrong verification denied");
                Check(await source.ReadLockedAsync(scope,target with {Revision=2},verification,1,key,now,ct) is null,"unknown target revision denied");
                var wrong=(byte[])key.Clone();wrong[0]^=1;
                try{Check(await source.ReadLockedAsync(scope,target,verification,1,wrong,now,ct) is null,"wrong HMAC key denied");}
                finally{CryptographicOperations.ZeroMemory(wrong);}
                Check(await source.ReadLockedAsync(scope,target,verification,2,key,now,ct) is null,"wrong key revision denied");
                Check(await source.ReadLockedAsync(scope,target,verification,1,key,now.AddTicks(1),ct) is null,"noncanonical clock denied");
                bool denied=false;
                try{await using var change=new MySqlCommand("DELETE FROM c06_privacy_identity_member_target WHERE 1=0",db,tx);await change.ExecuteNonQueryAsync(ct);}
                catch(MySqlException e) when(e.Number==1142){denied=true;}
                Check(denied,"read-only principal cannot mutate");
                await tx.RollbackAsync(ct);
            }
            await using(var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct))
            {
                bool denied=false;
                try{await new MySqlC06IdentityMembershipAccessSource(db,tx).ReadLockedAsync(scope,target,verification,1,key,DateTimeOffset.UtcNow,ct);}
                catch(InvalidOperationException){denied=true;}
                Check(denied,"weak isolation denied");await tx.RollbackAsync(ct);
            }
            Console.WriteLine($"PASS C06-11 IDENTITY MEMBERSHIP SOURCE MYSQL checks={checks}; internal only");
        }
        finally{CryptographicOperations.ZeroMemory(key);}
    }
}
