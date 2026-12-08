using System.Diagnostics;
using System.Security.Cryptography;
using Crecisol.C07Recovery;
using MySqlConnector;

var sourceDsn=Environment.GetEnvironmentVariable("C07_RECOVERY_SOURCE_DSN")
    ??throw new InvalidOperationException("Missing disposable source.");
var targetDsn=Environment.GetEnvironmentVariable("C07_RECOVERY_TARGET_DSN")
    ??throw new InvalidOperationException("Missing disposable target.");
var sourceCfg=new MySqlConnectionStringBuilder(sourceDsn);
var targetCfg=new MySqlConnectionStringBuilder(targetDsn);
bool ValidDsn(MySqlConnectionStringBuilder b,string db,string user)=>
    b.Server=="127.0.0.1"&&b.Port is >0 and not 3306&&b.Database==db&&b.UserID==user&&!b.Pooling;
if(!ValidDsn(sourceCfg,"crecisol_c07_recovery_source","c07_recovery_reader_test")||
   !ValidDsn(targetCfg,"crecisol_c07_recovery_target","c07_recovery_writer_test")||
   sourceCfg.Port!=targetCfg.Port)
    throw new InvalidOperationException("Only separate disposable recovery schemas are permitted.");
byte[] key=Convert.FromHexString(Environment.GetEnvironmentVariable("C07_RECOVERY_FIXTURE_KEY")
    ??throw new InvalidOperationException("Missing ephemeral recovery key."));
Guid G(int n)=>new(n,0,0,new byte[8]);
byte[] Bytes(Guid id)=>id.ToByteArray(bigEndian:true);
var sourceId=G(100); var targetId=G(200); // fixed identities of disposable schemas
var tenantA=G(1); var tenantB=G(2);
int checks=0;
void Need(bool ok,string label)
{
    if(!ok) throw new InvalidOperationException("C07 recovery fixture failed: "+label);
    checks++;
    Console.WriteLine("PASS C07 I05 "+label);
}
async Task<bool> Identity(MySqlConnection db,Guid expected)
{
    await using var cmd=new MySqlCommand("SELECT instance_id FROM recovery_fixture_identity",db);
    await using var reader=await cmd.ExecuteReaderAsync();
    return await reader.ReadAsync()&&reader.GetValue(0) is byte[] id&&
        id.SequenceEqual(Bytes(expected))&&!await reader.ReadAsync();
}
async Task<List<RecoveryEvent>> ReadRows(string dsn,Guid tenant,long limit)
{
    await using var db=new MySqlConnection(dsn);
    await db.OpenAsync();
    await using var cmd=new MySqlCommand("""
        SELECT sequence_no,occurred_utc,event_digest FROM recovery_fixture_event
        WHERE tenant_id=@tenant AND sequence_no<=@limit ORDER BY sequence_no
        """,db);
    cmd.Parameters.AddWithValue("@tenant",Bytes(tenant));
    cmd.Parameters.AddWithValue("@limit",limit);
    var list=new List<RecoveryEvent>();
    await using var reader=await cmd.ExecuteReaderAsync();
    while(await reader.ReadAsync())
        list.Add(new(reader.GetInt64(0),reader.GetDateTime(1).Ticks,(byte[])reader.GetValue(2)));
    return list;
}
bool EqualRows(IReadOnlyList<RecoveryEvent> left,IReadOnlyList<RecoveryEvent> right)=>
    left.Count==right.Count&&left.Zip(right).All(p=>p.First.Sequence==p.Second.Sequence&&
        p.First.UtcTicks==p.Second.UtcTicks&&CryptographicOperations.FixedTimeEquals(p.First.Digest,p.Second.Digest));
async Task<long> Receipts(Guid tenant)
{
    await using var db=new MySqlConnection(targetDsn);
    await db.OpenAsync();
    await using var cmd=new MySqlCommand("SELECT COUNT(*) FROM recovery_fixture_receipt WHERE tenant_id=@tenant",db);
    cmd.Parameters.AddWithValue("@tenant",Bytes(tenant));
    return Convert.ToInt64(await cmd.ExecuteScalarAsync());
}
async Task<bool> Restore(RecoveryEnvelope envelope,Guid expectedTenant,byte[] suppliedKey,bool injectFailure=false)
{
    // Authenticate every byte and exact target/tenant before any write.
    var events=RecoveryCodec.Open(envelope,sourceId,targetId,expectedTenant,suppliedKey);
    if(events is null) return false;
    await using var db=new MySqlConnection(targetDsn);
    await db.OpenAsync();
    if(!await Identity(db,targetId)) return false;
    await using var tx=await db.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
    try
    {
        // Unique per-tenant receipt is a transaction gate; no overwriting.
        // All rows and the receipt commit together, or all roll back.
        await using(var receipt=new MySqlCommand("""
            INSERT INTO recovery_fixture_receipt(tenant_id,source_id,backup_hash,event_count)
            VALUES(@tenant,@source,@hash,@count)
            """,db,tx))
        {
            receipt.Parameters.AddWithValue("@tenant",Bytes(expectedTenant));
            receipt.Parameters.AddWithValue("@source",Bytes(sourceId));
            receipt.Parameters.AddWithValue("@hash",envelope.Manifest.Hash);
            receipt.Parameters.AddWithValue("@count",events.Count);
            if(await receipt.ExecuteNonQueryAsync()!=1) throw new InvalidOperationException("Fixture receipt failed.");
        }
        await using(var count=new MySqlCommand(
            "SELECT COUNT(*) FROM recovery_fixture_event WHERE tenant_id=@tenant",db,tx))
        {
            count.Parameters.AddWithValue("@tenant",Bytes(expectedTenant));
            if(Convert.ToInt64(await count.ExecuteScalarAsync())!=0)
                throw new InvalidOperationException("Nonempty target scope.");
        }
        await using var insert=new MySqlCommand("""
            INSERT INTO recovery_fixture_event(tenant_id,sequence_no,occurred_utc,event_digest)
            VALUES(@tenant,@seq,@utc,@digest)
            """,db,tx);
        insert.Parameters.AddWithValue("@tenant",Bytes(expectedTenant));
        insert.Parameters.Add("@seq",MySqlDbType.Int64);
        insert.Parameters.Add("@utc",MySqlDbType.DateTime);
        insert.Parameters.Add("@digest",MySqlDbType.Binary);
        foreach(var row in events)
        {
            insert.Parameters["@seq"].Value=row.Sequence;
            insert.Parameters["@utc"].Value=new DateTime(row.UtcTicks,DateTimeKind.Utc);
            insert.Parameters["@digest"].Value=row.Digest;
            if(await insert.ExecuteNonQueryAsync()!=1) throw new InvalidOperationException("Fixture insert failed.");
            if(injectFailure&&row.Sequence==500)
                throw new InvalidOperationException("Synthetic interruption after 500 writes.");
        }
        await tx.CommitAsync();
        return true;
    }
    catch(MySqlException){await tx.RollbackAsync();return false;}
    catch(InvalidOperationException){await tx.RollbackAsync();return false;}
}
async Task DeniedSql(string dsn,string sql,string label)
{
    await using var db=new MySqlConnection(dsn);
    await db.OpenAsync();
    await using var cmd=new MySqlCommand(sql,db);
    try{await cmd.ExecuteNonQueryAsync();}
    catch(MySqlException ex) when(ex.Number is 1142 or 1143){Need(true,label);return;}
    throw new InvalidOperationException("Expected exact privilege denial: "+label);
}
byte[] Flip(byte[] value){var copy=value.ToArray();copy[0]^=1;return copy;}
try
{
    await using(var db=new MySqlConnection(sourceDsn))
    {
        await db.OpenAsync();
        Need(await Identity(db,sourceId),"source marker");
        Need(!await Identity(db,targetId),"source is not destination");
    }
    await using(var db=new MySqlConnection(targetDsn))
    {
        await db.OpenAsync();
        Need(await Identity(db,targetId),"destination marker");
        Need(!await Identity(db,sourceId),"destination is not source");
    }
    var point=await ReadRows(sourceDsn,tenantA,1000);
    var latest=await ReadRows(sourceDsn,tenantA,1001);
    var other=await ReadRows(targetDsn,tenantB,1001);
    var sourceOther=await ReadRows(sourceDsn,tenantB,1001);
    Need(point.Count==1000&&latest.Count==1001&&other.Count==1&&sourceOther.Count==1,
        "1000-event backup point and later synthetic source event");
    Need(!EqualRows(other,sourceOther),"other tenant distinct sentinel");
    Need((await ReadRows(targetDsn,tenantA,1001)).Count==0&&await Receipts(tenantA)==0,"empty destination");
    var envelope=RecoveryCodec.Seal(sourceId,targetId,tenantA,point[^1].UtcTicks,point,key);
    var second=RecoveryCodec.Seal(sourceId,targetId,tenantA,point[^1].UtcTicks,point,key);
    Need(!envelope.Nonce.SequenceEqual(second.Nonce),"independent AES-GCM nonces");
    Need(EqualRows(point,RecoveryCodec.Open(envelope,sourceId,targetId,tenantA,key)!),"authenticated roundtrip");
    var wrongKey=RandomNumberGenerator.GetBytes(32);
    try{Need(!await Restore(envelope,tenantA,wrongKey),"wrong key denied");}
    finally{CryptographicOperations.ZeroMemory(wrongKey);}
    Need(!await Restore(envelope,tenantB,key),"other tenant denied");
    Need(RecoveryCodec.Open(envelope,sourceId,G(201),tenantA,key) is null,"wrong destination identity");
    Need(RecoveryCodec.Open(envelope,G(101),targetId,tenantA,key) is null,"wrong source identity");
    Need(!await Restore(envelope with {Ciphertext=Flip(envelope.Ciphertext)},tenantA,key),"tampered ciphertext");
    Need(!await Restore(envelope with {Tag=Flip(envelope.Tag)},tenantA,key),"tampered tag");
    Need(!await Restore(envelope with {Nonce=Flip(envelope.Nonce)},tenantA,key),"tampered nonce");
    Need(!await Restore(envelope with {Manifest=envelope.Manifest with {Hash=Flip(envelope.Manifest.Hash)}},tenantA,key),"tampered checksum");
    Need(!await Restore(envelope with {Manifest=envelope.Manifest with {CutoffTicks=envelope.Manifest.CutoffTicks+10}},tenantA,key),"tampered cutoff");
    Need(!await Restore(envelope with {Manifest=envelope.Manifest with {Count=1001}},tenantA,key),"oversized manifest");
    Need(!await Restore(envelope with {Ciphertext=envelope.Ciphertext[..^1]},tenantA,key),"truncated encrypted body");
    Need((await ReadRows(targetDsn,tenantA,1001)).Count==0&&await Receipts(tenantA)==0,
        "all rejected envelopes leave destination untouched");
    var badRows=point.ToArray();
    badRows[1]=badRows[1] with {Sequence=1};
    try
    {
        _=RecoveryCodec.Seal(sourceId,targetId,tenantA,point[^1].UtcTicks,badRows,key);
        throw new InvalidOperationException("Invalid sequence accepted.");
    }
    catch(ArgumentException){Need(true,"duplicate sequence rejected before encryption");}
    Need(!await Restore(envelope,tenantA,key,injectFailure:true),"interruption after 500 real SQL inserts");
    Need((await ReadRows(targetDsn,tenantA,1001)).Count==0&&await Receipts(tenantA)==0,
        "transaction rollback removed partial rows and receipt");
    var occupied=RecoveryCodec.Seal(sourceId,targetId,tenantB,sourceOther[^1].UtcTicks,sourceOther,key);
    Need(!await Restore(occupied,tenantB,key),"nonempty target cannot be overwritten");
    Need(EqualRows(other,await ReadRows(targetDsn,tenantB,1001))&&await Receipts(tenantB)==0,
        "nonempty tenant and receipt unchanged");
    var timer=Stopwatch.StartNew();
    Need(await Restore(envelope,tenantA,key),"restore committed");
    var restored=await ReadRows(targetDsn,tenantA,1001);
    Need(EqualRows(point,restored)&&await Receipts(tenantA)==1,"1000 events match exact sequence, time and digest");
    timer.Stop();
    var rpo=TimeSpan.FromTicks(latest[^1].UtcTicks-restored[^1].UtcTicks);
    Need(rpo==TimeSpan.FromSeconds(1)&&rpo<=TimeSpan.FromSeconds(60),"synthetic recovery point gap");
    Need(timer.Elapsed<=TimeSpan.FromSeconds(120),"measured isolated restore and verification under 120s");
    Console.WriteLine(FormattableString.Invariant($"C07 I05 MEASUREMENT: synthetic RPO={rpo.TotalSeconds:F3}s, local RTO={timer.Elapsed.TotalSeconds:F3}s, rows={restored.Count}; NOT production SLA"));
    Need(!await Restore(envelope,tenantA,key),"duplicate restore denied");
    Need(EqualRows(restored,await ReadRows(targetDsn,tenantA,1001))&&await Receipts(tenantA)==1,"replay preserves exact target");
    Need(EqualRows(latest,await ReadRows(sourceDsn,tenantA,1001)),"source remains unchanged");
    Need(EqualRows(other,await ReadRows(targetDsn,tenantB,1001)),"other tenant remains unchanged");
    await DeniedSql(sourceDsn,"DELETE FROM recovery_fixture_event","source reader cannot delete");
    await DeniedSql(sourceDsn,"SELECT * FROM crecisol_c07_recovery_target.recovery_fixture_event","source reader cannot access target");
    await DeniedSql(targetDsn,"SELECT * FROM crecisol_c07_recovery_source.recovery_fixture_event","target writer cannot read source");
    await DeniedSql(targetDsn,"UPDATE recovery_fixture_event SET sequence_no=1","target writer cannot rewrite events");
    await DeniedSql(targetDsn,"DELETE FROM recovery_fixture_receipt","target writer cannot erase receipt");
    await DeniedSql(targetDsn,"SELECT User FROM mysql.user","no system table access");
    Console.WriteLine($"PASS C07-03 I05: {checks} real .NET/MySQL fixture checks; synthetic recovery only.");
}
finally{CryptographicOperations.ZeroMemory(key);}
