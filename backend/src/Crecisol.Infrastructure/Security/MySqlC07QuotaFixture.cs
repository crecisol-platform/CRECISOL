using System.Security.Cryptography;
using System.Text;
using MySqlConnector;

namespace Crecisol.Infrastructure.Security;

// Local disposable fixture only. No DI registration, live authorization,
// HTTP input, or production schema. Caller's context must be independently
// resolved and authenticated before a future runtime adapter is considered.
internal enum C07QuotaRealm { Tenant=1, Platform=2 }
internal enum C07QuotaOperation { Report=1, Evidence=2, Transition=3 }
internal enum C07QuotaOutcome { Denied=0, Reserved=1, Duplicate=2, Unavailable=3 }
internal sealed record C07QuotaContext(C07QuotaRealm Realm, Guid? Tenant, Guid Actor,
    C07QuotaOperation Operation, string PeerDigest, Guid RequestId)
{
    public override string ToString() => "C07QuotaContext[redacted]";
}
internal sealed class MySqlC07QuotaFixture(string connectionString, byte[] fixtureKey)
{
    private const string Database="crecisol_c07_quota_fixture";
    private readonly byte[] key=fixtureKey is {Length:32} && fixtureKey.Any(x=>x!=0)
        ?fixtureKey.ToArray():throw new ArgumentException("Invalid fixture key.");
    private static byte[] Bytes(Guid id)=>id.ToByteArray(bigEndian:true);
    private static byte[] Tenant(C07QuotaContext context)=>Bytes(context.Tenant??Guid.Empty);

    private static bool Valid(C07QuotaContext? c) =>
        c is not null && c.Actor!=Guid.Empty && c.RequestId!=Guid.Empty &&
        Enum.IsDefined(c.Operation) && c.PeerDigest is {Length:64} &&
        c.PeerDigest.All(x=>x is >= '0' and <= '9' or >= 'a' and <= 'f') &&
        c.PeerDigest.Any(x=>x!='0') &&
        (c.Realm switch
        {
            C07QuotaRealm.Tenant=>c.Tenant.HasValue && c.Tenant.Value!=Guid.Empty,
            C07QuotaRealm.Platform=>c.Tenant is null,
            _=>false
        });

    private bool FixtureOnly()
    {
        var b=new MySqlConnectionStringBuilder(connectionString);
        return b.Server=="127.0.0.1" && b.Port is >0 and not 3306 &&
            b.Database==Database && b.UserID=="c07_quota_writer_test" && !b.Pooling;
    }
    private byte[] Digest(C07QuotaContext c, int kind,byte[] payload)
    {
        // Domain-separated and typed. Only opaque digests are persisted.
        using var stream=new MemoryStream();
        using(var writer=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
        {
            writer.Write("CRECISOL:C07:QUOTA:FIXTURE:1");
            writer.Write((int)c.Realm);
            writer.Write(Tenant(c));
            writer.Write(kind);
            writer.Write(payload.Length);
            writer.Write(payload);
        }
        return HMACSHA256.HashData(key,stream.ToArray());
    }
    private static MySqlCommand Command(MySqlConnection db,MySqlTransaction tx,string sql,C07QuotaContext c)
    {
        var cmd=new MySqlCommand(sql,db,tx);
        cmd.Parameters.AddWithValue("@realm",(int)c.Realm);
        cmd.Parameters.AddWithValue("@tenant",Tenant(c));
        return cmd;
    }
    private static async Task<int> Execute(MySqlCommand cmd,CancellationToken ct)
    {
        await using var owned=cmd;
        return await owned.ExecuteNonQueryAsync(ct);
    }
    private static async Task<object?> Scalar(MySqlCommand cmd,CancellationToken ct)
    {
        await using var owned=cmd;
        return await owned.ExecuteScalarAsync(ct);
    }

    internal async Task<C07QuotaOutcome> ReserveAsync(C07QuotaContext? context,CancellationToken ct=default)
    {
        if(!Valid(context)||!FixtureOnly()) return C07QuotaOutcome.Denied;
        var c=context!;
        try
        {
            await using var db=new MySqlConnection(connectionString);
            await db.OpenAsync(ct);
            await using var tx=await db.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted,ct);
            long revision;
            DateTime? started;
            int seconds;
            int[] limits;
            // Serializes only the exact tenant/realm, not all tenants.
            await using(var cmd=Command(db,tx,"""
                SELECT window_revision,window_started_utc,window_seconds,
                    tenant_limit,operation_limit,actor_limit,peer_limit
                FROM c07_quota_scope
                WHERE realm=@realm AND tenant_id=@tenant FOR UPDATE
                """,c))
            await using(var reader=await cmd.ExecuteReaderAsync(ct))
            {
                if(!await reader.ReadAsync(ct)) return C07QuotaOutcome.Denied;
                revision=reader.GetInt64(0);
                started=reader.IsDBNull(1)?null:reader.GetDateTime(1);
                seconds=reader.GetInt32(2);
                limits=[reader.GetInt32(3),reader.GetInt32(4),reader.GetInt32(5),reader.GetInt32(6)];
            }
            if(revision<0 || revision==long.MaxValue || seconds is <1 or >3600 ||
               limits.Any(x=>x is <1 or >1000) || (revision==0)!=(started is null))
                return C07QuotaOutcome.Denied;
            // DB UTC, fetched after the row lock; no caller clock or forwarded IP.
            var raw=await Scalar(Command(db,tx,"SELECT UTC_TIMESTAMP(6)",c),ct);
            if(raw is not DateTime now || (started.HasValue && now<started.Value))
                return C07QuotaOutcome.Denied;
            byte[] request=Digest(c,5,Bytes(c.RequestId));
            await using(var replay=Command(db,tx,"""
                SELECT 1 FROM c07_quota_receipt
                WHERE realm=@realm AND tenant_id=@tenant AND request_digest=@request
                """,c))
            {
                replay.Parameters.AddWithValue("@request",request);
                if(await replay.ExecuteScalarAsync(ct) is not null)
                    return C07QuotaOutcome.Duplicate; // never a second authorization
            }
            if(started is null || (now-started.Value).TotalSeconds>=seconds)
            {
                revision++;
                await using var reset=Command(db,tx,"""
                    UPDATE c07_quota_scope SET window_revision=@rev,window_started_utc=@now
                    WHERE realm=@realm AND tenant_id=@tenant
                    """,c);
                reset.Parameters.AddWithValue("@rev",revision);
                reset.Parameters.AddWithValue("@now",now);
                if(await reset.ExecuteNonQueryAsync(ct)!=1)
                    throw new InvalidOperationException("Fixture scope update failed.");
            }
            byte[][] payloads=[[],[(byte)c.Operation],Bytes(c.Actor),Convert.FromHexString(c.PeerDigest)];
            bool allowed=true;
            for(int index=0;index<limits.Length;index++)
            {
                int kind=index+1;
                byte[] digest=Digest(c,kind,payloads[index]);
                MySqlCommand Bucket(string sql)
                {
                    var cmd=Command(db,tx,sql,c);
                    cmd.Parameters.AddWithValue("@rev",revision);
                    cmd.Parameters.AddWithValue("@kind",kind);
                    cmd.Parameters.AddWithValue("@digest",digest);
                    return cmd;
                }
                // Count unique attempts even when another bucket denies them.
                // Counters saturate at 1001 and cannot wrap.
                await Execute(Bucket("""
                    INSERT INTO c07_quota_counter(realm,tenant_id,window_revision,bucket_kind,bucket_digest,attempts)
                    VALUES(@realm,@tenant,@rev,@kind,@digest,1)
                    ON DUPLICATE KEY UPDATE attempts=LEAST(attempts+1,1001)
                    """),ct);
                var count=Convert.ToInt32(await Scalar(Bucket("""
                    SELECT attempts FROM c07_quota_counter
                    WHERE realm=@realm AND tenant_id=@tenant AND window_revision=@rev
                      AND bucket_kind=@kind AND bucket_digest=@digest
                    """),ct));
                if(count<1 || count>1001) throw new InvalidOperationException("Invalid quota counter.");
                if(count>limits[index])
                {
                    allowed=false;
                    // Signal creation and counter/receipt are in the same transaction.
                    // Exact key prevents alert flooding. Do not use INSERT IGNORE.
                    await Execute(Bucket("""
                        INSERT INTO c07_quota_signal(realm,tenant_id,window_revision,bucket_kind,bucket_digest,observed_utc)
                        VALUES(@realm,@tenant,@rev,@kind,@digest,UTC_TIMESTAMP(6))
                        ON DUPLICATE KEY UPDATE observed_utc=observed_utc
                        """),ct);
                }
            }
            await using(var receipt=Command(db,tx,"""
                INSERT INTO c07_quota_receipt(realm,tenant_id,request_digest,window_revision,allowed,recorded_utc)
                VALUES(@realm,@tenant,@request,@rev,@allowed,UTC_TIMESTAMP(6))
                """,c))
            {
                receipt.Parameters.AddWithValue("@request",request);
                receipt.Parameters.AddWithValue("@rev",revision);
                receipt.Parameters.AddWithValue("@allowed",allowed?1:0);
                if(await receipt.ExecuteNonQueryAsync(ct)!=1)
                    throw new InvalidOperationException("Fixture receipt failed.");
            }
            await tx.CommitAsync(ct);
            return allowed?C07QuotaOutcome.Reserved:C07QuotaOutcome.Denied;
        }
        catch(MySqlException)
        {
            // Disposal rolls back an incomplete transaction. Even uncertain
            // commit outcome cannot produce an affirmative quota reservation.
            return C07QuotaOutcome.Unavailable;
        }
        catch(InvalidOperationException)
        {
            return C07QuotaOutcome.Unavailable;
        }
    }
}
