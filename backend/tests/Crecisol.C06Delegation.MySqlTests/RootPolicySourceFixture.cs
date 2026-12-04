using System.Data;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using MySqlConnector;

internal static class RootPolicySourceFixture
{
    internal static async Task Run()
    {
        var phase=Environment.GetEnvironmentVariable("C06_ROOT_POLICY_READER_PHASE");
        if(phase is not ("missing" or "initial" or "issue-disabled" or "expired" or "closed"))
            throw new InvalidOperationException("Unknown root policy fixture phase.");
        var dsn=Environment.GetEnvironmentVariable("C06_ROOT_POLICY_READER_DSN")??
            throw new InvalidOperationException("Disposable root policy DSN required.");
        var cfg=new MySqlConnectionStringBuilder(dsn);
        if(cfg.Server!="127.0.0.1"||cfg.Database!="crecisol_c05"||cfg.Port==3306||
           cfg.UserID!="c06_root_policy_reader_test")
            throw new InvalidOperationException("Only disposable root policy fixture allowed.");
        await using var db=new MySqlConnection(cfg.ConnectionString);
        await db.OpenAsync();
        var ct=CancellationToken.None;
        int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("C06-11 ROOT POLICY READ FAIL "+label);
            checks++;Console.WriteLine("PASS C06-11 ROOT POLICY READ "+label);
        }
        async Task NoPrivilege(string sql,string label)
        {
            await using var cmd=new MySqlCommand(sql,db);
            try{await cmd.ExecuteNonQueryAsync(ct);throw new InvalidOperationException("Unexpected policy reader privilege.");}
            catch(MySqlException ex) when(ex.Number is 1142 or 1143){Check(true,label);}
        }
        await NoPrivilege("UPDATE c06_root_policy_revision SET revision=revision WHERE 1=0","reader cannot update policy");
        await NoPrivilege("INSERT INTO c06_root_policy_revision SELECT * FROM c06_root_policy_revision WHERE 1=0","reader cannot mint policy");
        await NoPrivilege("DELETE FROM c06_root_policy_revision WHERE 1=0","reader cannot delete history");
        await NoPrivilege("SELECT password_phc FROM c05_identity_account LIMIT 1","reader cannot inspect private identity");
        await using(var weak=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct))
        {
            try
            {
                await new MySqlC06RootPolicySource(db,weak).ReadCurrentAsync(null,default,0,default,ct);
                throw new InvalidOperationException("Weak policy isolation accepted.");
            }
            catch(InvalidOperationException ex) when(ex.Message=="Serializable root policy transaction required.")
            {Check(true,"weak isolation rejected");}
            await weak.RollbackAsync(ct);
        }
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        var now=new DateTimeOffset(DateTime.SpecifyKind((DateTime)(await clock.ExecuteScalarAsync(ct))!,DateTimeKind.Utc));
        Guid Id(byte n)=>new(Enumerable.Repeat(n,16).ToArray(),bigEndian:true);
        var t=TenantId.From(Id(0x11));var u=TenantId.From(Id(0x22));var unknown=TenantId.From(Id(0x33));
        var reader=new MySqlC06RootPolicySource(db,tx);
        Task<C06RootPolicySnapshot?> Read(TenantId tenant,C06RootGovernanceCommand command,long revision,DateTimeOffset? time=null)=>
            reader.ReadCurrentAsync(tenant,command,revision,time??now,ct);
        var issue=C06RootGovernanceCommand.Issue;var withdraw=C06RootGovernanceCommand.Withdraw;
        Check(await Read(unknown,issue,1) is null,"unknown tenant denied");
        Check(await Read(t,(C06RootGovernanceCommand)99,1) is null,"unknown command denied");
        Check(await Read(t,issue,0) is null,"zero revision denied");
        Check(await Read(t,issue,1,now.AddMinutes(2)) is null,"future clock denied");
        Check(await Read(t,issue,1,now.ToOffset(TimeSpan.FromHours(-6))) is null,"non-UTC clock denied");
        if(phase=="missing")
        {
            Check(await Read(t,issue,1) is null&&await Read(t,withdraw,1) is null,"missing policy denies both commands");
            Check(await Read(u,issue,1) is null,"missing foreign policy denied");
        }
        else
        {
            var foreign=await Read(u,issue,1);
            Check(foreign is not null&&foreign.Tenant==u&&foreign.ApprovalReference==Id(0xd1),
                "colliding policy approval reference isolated by tenant");
            if(phase=="initial")
            {
                var source=await Read(t,issue,1);
                Check(source is not null&&source.Tenant==t&&source.Revision==1&&
                    source.ApprovalReference==Id(0xd1)&&source.IssueEnabled&&source.WithdrawalEnabled,
                    "current explicit revision resolved");
                Check(await Read(t,withdraw,1) is not null,"explicit withdrawal allowed by source");
                Check(await Read(t,issue,2) is null,"invented revision denied");
                Check(source is not null&&await Read(t,issue,1,source.RecordedAtUtc.AddTicks(-10)) is null,
                    "before recorded revision denied");
                Check(source is not null&&!source.ToString().Contains(Id(0xd1).ToString(),StringComparison.OrdinalIgnoreCase),
                    "metadata representation redacted");
            }
            else
            {
                Check(await Read(t,issue,1) is null&&await Read(t,withdraw,1) is null,"superseded revision never revives");
                if(phase=="issue-disabled")
                {
                    Check(await Read(t,issue,2) is null,"disabled issuance denied");
                    Check(await Read(t,withdraw,2) is {Revision:2,IssueEnabled:false,WithdrawalEnabled:true},
                        "separate terminal withdrawal policy remains available");
                }
                else
                {
                    Check(await Read(t,withdraw,2) is null,"no fallback to previous withdrawal policy");
                    long current=phase=="expired"?3:4;
                    Check(await Read(t,issue,current) is null&&await Read(t,withdraw,current) is null,
                        phase=="expired"?"expired latest denies both commands":"closed latest denies both commands");
                }
            }
        }
        await tx.RollbackAsync(ct);
        try
        {
            await Read(t,issue,1);
            throw new InvalidOperationException("Completed root policy transaction reused.");
        }
        catch(InvalidOperationException ex) when(ex.Message=="Serializable root policy transaction required.")
        {Check(true,"completed transaction rejected");}
        Console.WriteLine($"PASS C06-11 ROOT POLICY MYSQL phase={phase} checks={checks}; protected metadata only");
    }
}
