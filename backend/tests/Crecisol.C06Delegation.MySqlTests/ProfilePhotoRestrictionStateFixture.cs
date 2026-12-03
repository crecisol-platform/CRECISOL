using System.Data;
using System.Security.Cryptography;
using Crecisol.Domain.Authorization;
using Crecisol.Domain.Tenancy;
using Crecisol.Infrastructure.Authorization;
using MySqlConnector;

internal static class ProfilePhotoRestrictionStateFixture
{
    internal static async Task Run()
    {
        static MySqlConnectionStringBuilder Isolated(string variable,string principal)
        {
            var config=new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable(variable)??
                throw new InvalidOperationException("Disposable restriction state DSN required."));
            if(config.Server!="127.0.0.1"||config.Database!="crecisol_c05"||config.UserID!=principal||
               config.Port is 0 or 3306)throw new InvalidOperationException("Only isolated restriction state fixture allowed.");
            return config;
        }
        static Guid FixtureId(string variable)
        {
            var value=Environment.GetEnvironmentVariable(variable)??"";
            if(value.Length!=32||!value.All(Uri.IsHexDigit))throw new InvalidOperationException("Disposable state identifier required.");
            var id=new Guid(Convert.FromHexString(value),true);
            if(id==Guid.Empty)throw new InvalidOperationException("Empty state identifier.");
            return id;
        }
        var cfg=Isolated("C06_RESTRICTION_STATE_DSN","c06_privacy_notice_test");
        var denied=Isolated("C06_RESTRICTION_STATE_DENIED_DSN","c06_privacy_notice_rollback_test");
        if(cfg.Port!=denied.Port)throw new InvalidOperationException("State fixture port mismatch.");
        var tenant=TenantId.From(FixtureId("C06_RESTRICTION_STATE_TENANT"));
        var subject=TenantActorId.From(FixtureId("C06_RESTRICTION_STATE_SUBJECT"));
        var ct=CancellationToken.None;int checks=0;
        void Check(bool ok,string name)
        {
            if(!ok)throw new InvalidOperationException("C06 photo restriction state FAIL "+name);
            checks++;Console.WriteLine("PASS C06-11 PHOTO RESTRICTION STATE "+name);
        }
        static async Task<DateTimeOffset> Now(MySqlConnection db,MySqlTransaction tx)
        {
            await using var cmd=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
            return new(DateTime.SpecifyKind((DateTime)(await cmd.ExecuteScalarAsync())!,DateTimeKind.Utc));
        }
        await using var db=new MySqlConnection(cfg.ConnectionString);await db.OpenAsync(ct);
        await using(var tx=await db.BeginTransactionAsync(IsolationLevel.Serializable,ct))
        {
            var now=await Now(db,tx);
            var reader=new MySqlC06ProfilePhotoRestrictionState(db,tx);
            var state=await reader.ReadLockedAsync(tenant,subject,now,ct);
            Check(state is {State.Revision:0}&&state.State.Tenant==tenant&&state.State.Subject==subject&&
                state.State.RequestId is null&&state.State.RestrictedAtUtc is null&&state.VerifiedAtUtc==now,
                "authoritative absence after actual erase is not restriction");
            foreach(var treatment in Enum.GetValues<C06OptionalProfilePhotoTreatment>())
                Check(C06ProfilePhotoRestrictionPolicy.MayProcess(treatment,tenant,subject,state,now),
                    "verified absence permits optional treatment "+treatment);
            Check(await reader.ReadLockedAsync(TenantId.From(Guid.NewGuid()),subject,now,ct) is null,
                "nonmember tenant denied rather than absent");
            Check(await reader.ReadLockedAsync(tenant,TenantActorId.From(Guid.NewGuid()),now,ct) is null,
                "nonmember subject denied rather than absent");
            Check(await reader.ReadLockedAsync(null,subject,now,ct) is null&&
                await reader.ReadLockedAsync(tenant,null,now,ct) is null,"missing scope denied");
            Check(await reader.ReadLockedAsync(tenant,subject,now.AddTicks(1),ct) is null&&
                await reader.ReadLockedAsync(tenant,subject,now.ToOffset(TimeSpan.FromHours(-6)),ct) is null,
                "noncanonical clock denied");
            var terminal=new MySqlC06ProfilePhotoRestrictionTerminal(db,tx);
            var keys=Enumerable.Range(0,6).Select(_=>RandomNumberGenerator.GetBytes(32)).ToArray();
            try
            {
                Check(await terminal.PrepareIntentAsync(null,1,keys[0],keys[1],ct) is null,
                    "terminal missing live evidence denied before preparation");
                bool rejected=false;
                try{await terminal.StageAndPublishAsync(null,keys[3],keys[4],keys[5],1,keys[0],keys[1],keys[2],ct);}
                catch(InvalidOperationException){rejected=true;}
                Check(rejected,"terminal missing MFA and evidence cannot stage effect");
                await using var count=new MySqlCommand(
                    "SELECT COUNT(*) FROM c06_privacy_profile_photo_restriction_execution",db,tx);
                Check(Convert.ToInt64(await count.ExecuteScalarAsync(ct))==0,"denied terminal leaves ledger empty");
            }
            finally{foreach(var key in keys)CryptographicOperations.ZeroMemory(key);}
            await tx.RollbackAsync(ct);
        }
        await using(var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted,ct))
        {
            bool rejected=false;
            try{await new MySqlC06ProfilePhotoRestrictionState(db,tx).ReadLockedAsync(tenant,subject,await Now(db,tx),ct);}
            catch(InvalidOperationException){rejected=true;}
            Check(rejected,"weak isolation denied");
            await tx.RollbackAsync(ct);
        }
        await using(var noAccess=new MySqlConnection(denied.ConnectionString))
        {
            await noAccess.OpenAsync(ct);
            await using var tx=await noAccess.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            bool rejected=false;
            try{await new MySqlC06ProfilePhotoRestrictionState(noAccess,tx).ReadLockedAsync(tenant,subject,await Now(noAccess,tx),ct);}
            catch(MySqlException e) when(e.Number==1142){rejected=true;}
            Check(rejected,"database permission failure never becomes absence");
            await tx.RollbackAsync(ct);
        }
        Console.WriteLine($"PASS C06-11 PHOTO RESTRICTION STATE MYSQL checks={checks}; real absence and fail-closed reads only");
    }
}
