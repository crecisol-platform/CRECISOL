using System.Data;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Security;
using Crecisol.Infrastructure.Security;
using MySqlConnector;

namespace Crecisol.C07CustodyFixture;

internal enum Verification { Invalid, Empty, Complete, Disposed }
internal sealed record Verified(Verification Status,int Present,int Disposed)
{
    public override string ToString()=>"Verified[redacted]";
}
internal sealed record Envelope(byte[] Nonce,byte[] Tag,byte[] Ciphertext)
{
    public override string ToString()=>"Envelope[redacted]";
}

internal sealed class DurableCustody
{
    internal const int MaxBytes=4096;
    private readonly string dsn;
    private readonly byte[] key;
    private static readonly Verified Invalid=new(Verification.Invalid,0,0);
    internal DurableCustody(string dsn,byte[] key,string principal)
    {
        Require(dsn,principal);
        if(key.Length!=32) throw new ArgumentException("Ephemeral AES-256 key required");
        this.dsn=dsn;this.key=key;
    }
    internal static void Require(string dsn,string principal)
    {
        var c=new MySqlConnectionStringBuilder(dsn);
        if(c.Server!="127.0.0.1"||c.Port is 0 or 3306||c.Database!="crecisol_c07_custody_fixture"||
           c.UserID!=principal||principal is not ("c07_i15_writer" or "c07_i15_reader" or "c07_i15_policy" or "c07_i15_disposer" or "c07_i15_mutator"))
            throw new InvalidOperationException("Disposable custody fixture only");
    }
    internal static byte[] Bytes(Guid? id)=>(id??Guid.Empty).ToByteArray(bigEndian:true);
    private static Guid Id(MySqlDataReader r,int i)=>new((byte[])r.GetValue(i),bigEndian:true);
    private static string Hex(MySqlDataReader r,int i)=>Convert.ToHexStringLower((byte[])r.GetValue(i));
    private static DateTimeOffset Utc(DateTime t)=>new(DateTime.SpecifyKind(t,DateTimeKind.Utc));
    internal static MySqlCommand Scoped(MySqlConnection db,MySqlTransaction? tx,string sql,C07IncidentScope s)
    {
        var q=new MySqlCommand(sql,db,tx);
        q.Parameters.AddWithValue("@r",(int)s.Realm);
        q.Parameters.AddWithValue("@t",Bytes(s.TenantId));
        q.Parameters.AddWithValue("@b",Bytes(s.BranchId));
        q.Parameters.AddWithValue("@i",Bytes(s.IncidentId));
        return q;
    }
    private static byte[] ScopeBytes(C07IncidentScope s)
    {
        using var stream=new MemoryStream();
        using(var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
        {
            w.Write("CRECISOL:C07:I15:KEY:1");w.Write((int)s.Realm);
            w.Write(Bytes(s.TenantId));w.Write(Bytes(s.BranchId));w.Write(Bytes(s.IncidentId));
        }
        return stream.ToArray();
    }
    private byte[] ScopeKey(C07IncidentScope s)=>HMACSHA256.HashData(key,ScopeBytes(s));
    private static byte[] Aad(C07CustodyEntry e)
    {
        using var stream=new MemoryStream();
        using(var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true))
        {
            w.Write("CRECISOL:C07:I15:PAYLOAD:1");w.Write(ScopeBytes(e.Scope));
            w.Write(e.Ordinal);w.Write(Convert.FromHexString(e.EntrySha256));
        }
        return stream.ToArray();
    }
    internal Envelope Encrypt(C07CustodyEntry entry,byte[] plain)
    {
        if(plain.Length is <1 or >MaxBytes) throw new ArgumentException("Payload size");
        var scopedKey=ScopeKey(entry.Scope);
        try
        {
            byte[] nonce=RandomNumberGenerator.GetBytes(12),tag=new byte[16],cipher=new byte[plain.Length];
            using var aes=new AesGcm(scopedKey,16);
            aes.Encrypt(nonce,plain,cipher,tag,Aad(entry));
            return new(nonce,tag,cipher);
        }
        finally{CryptographicOperations.ZeroMemory(scopedKey);}
    }
    internal bool Authenticate(C07CustodyEntry e,Envelope p)
    {
        if(p.Nonce.Length!=12||p.Tag.Length!=16||p.Ciphertext.Length is <1 or >MaxBytes)return false;
        byte[] scopedKey=ScopeKey(e.Scope),plain=new byte[p.Ciphertext.Length];
        try
        {
            using var aes=new AesGcm(scopedKey,16);
            aes.Decrypt(p.Nonce,p.Ciphertext,p.Tag,plain,Aad(e));
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(plain),Convert.FromHexString(e.ArtifactSha256));
        }
        catch(CryptographicException){return false;}
        finally{CryptographicOperations.ZeroMemory(plain);CryptographicOperations.ZeroMemory(scopedKey);}
    }
    private sealed record Anchor(C07IncidentReason Reason,int Count,string Tail,bool Sealed,DateTimeOffset Until);
    private static async Task<Anchor?> ReadAnchor(MySqlConnection db,MySqlTransaction tx,C07IncidentScope scope,bool write)
    {
        // All writers and disposal procedure serialize on the exact anchor.
        await using var q=Scoped(db,tx,"""
            SELECT reason_code,entries,tail FROM i15_anchor
            WHERE realm=@r AND tenant_id=@t AND branch_id=@b AND incident_id=@i
            """+(write?" FOR UPDATE":""),scope);
        C07IncidentReason reason;int count;string tail;
        await using(var r=await q.ExecuteReaderAsync())
        {
            if(!await r.ReadAsync())return null;
            reason=(C07IncidentReason)r.GetInt32(0);count=r.GetInt32(1);tail=Hex(r,2);
        }
        await using var policy=Scoped(db,tx,"""
            SELECT sealed,retain_until FROM i15_policy
            WHERE realm=@r AND tenant_id=@t AND branch_id=@b AND incident_id=@i
            """+(write?" FOR SHARE":""),scope);
        await using var p=await policy.ExecuteReaderAsync();
        return await p.ReadAsync()?new(reason,count,tail,p.GetBoolean(0),Utc(p.GetDateTime(1))):null;
    }
    private async Task<Verified> VerifyRows(MySqlConnection db,MySqlTransaction tx,C07IncidentScope scope,Anchor anchor)
    {
        if(anchor.Count is <0 or >C07EvidenceCustodyPolicy.MaxEntries)return Invalid;
        var entries=new List<C07CustodyEntry>();int present=0,disposed=0;
        await using var q=Scoped(db,tx,"""
            SELECT e.ordinal,e.evidence_id,e.actor_id,e.recorded_at,e.artifact_hash,e.previous_hash,e.entry_hash,
                   p.nonce,p.tag,p.ciphertext,d.disposed_at,d.policy_until,d.reason_code
            FROM i15_entry e
            LEFT JOIN i15_payload p USING(realm,tenant_id,branch_id,incident_id,ordinal)
            LEFT JOIN i15_disposition d USING(realm,tenant_id,branch_id,incident_id,ordinal)
            WHERE e.realm=@r AND e.tenant_id=@t AND e.branch_id=@b AND e.incident_id=@i
            ORDER BY e.ordinal LIMIT 7
            """,scope);
        await using var r=await q.ExecuteReaderAsync();
        while(await r.ReadAsync())
        {
            var entry=new C07CustodyEntry(scope,anchor.Reason,r.GetInt32(0),Id(r,1),Id(r,2),
                Utc(r.GetDateTime(3)),Hex(r,4),Hex(r,5),Hex(r,6));
            entries.Add(entry);
            bool hasPayload=!r.IsDBNull(7),hasReceipt=!r.IsDBNull(10);
            if(hasPayload==hasReceipt)return Invalid;
            if(hasPayload)
            {
                if(r.IsDBNull(8)||r.IsDBNull(9)||!Authenticate(entry,
                   new((byte[])r.GetValue(7),(byte[])r.GetValue(8),(byte[])r.GetValue(9))))return Invalid;
                present++;
            }
            else
            {
                if(!anchor.Sealed||r.IsDBNull(11)||r.IsDBNull(12)||Utc(r.GetDateTime(11))!=anchor.Until||
                   Utc(r.GetDateTime(10))<anchor.Until||r.GetInt32(12)!=1)return Invalid;
                disposed++;
            }
        }
        if(anchor.Count==0)return entries.Count==0&&anchor.Tail==C07EvidenceCustodyPolicy.Genesis?
            new(Verification.Empty,0,0):Invalid;
        if(!C07EvidenceCustodyPolicy.Verify(entries,scope,anchor.Reason,anchor.Count,anchor.Tail))return Invalid;
        return new(disposed==0?Verification.Complete:Verification.Disposed,present,disposed);
    }
    internal async Task<Verified> VerifyAsync(C07IncidentScope scope)
    {
        if(!scope.IsValid)return Invalid;
        await using var db=new MySqlConnection(dsn);await db.OpenAsync();
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var anchor=await ReadAnchor(db,tx,scope,false);
        return anchor is null?Invalid:await VerifyRows(db,tx,scope,anchor);
    }
    internal async Task<bool> AppendAsync(C07IncidentScope scope,Guid evidence,Guid actor,byte[] plain,bool abortBeforeCommit=false)
    {
        if(!scope.IsValid||evidence==Guid.Empty||actor==Guid.Empty||plain.Length is <1 or >MaxBytes)return false;
        await using var db=new MySqlConnection(dsn);await db.OpenAsync();
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var anchor=await ReadAnchor(db,tx,scope,true);
        if(anchor is null||anchor.Sealed||anchor.Count>=C07EvidenceCustodyPolicy.MaxEntries)return false;
        var prior=await VerifyRows(db,tx,scope,anchor);
        if(prior.Status is not (Verification.Empty or Verification.Complete))return false;
        await using var clock=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        if(await clock.ExecuteScalarAsync() is not DateTime now)return false;
        var entry=C07EvidenceCustodyPolicy.Seal(scope,anchor.Reason,anchor.Count+1,evidence,actor,
            Utc(now),Convert.ToHexStringLower(SHA256.HashData(plain)),anchor.Tail);
        if(entry is null)return false;
        var payload=Encrypt(entry,plain);
        try
        {
            await using(var q=Scoped(db,tx,"""
                INSERT INTO i15_entry VALUES(@r,@t,@b,@i,@n,@e,@a,@time,@artifact,@previous,@hash)
                """,scope))
            {
                q.Parameters.AddWithValue("@n",entry.Ordinal);q.Parameters.AddWithValue("@e",Bytes(evidence));
                q.Parameters.AddWithValue("@a",Bytes(actor));q.Parameters.AddWithValue("@time",entry.RecordedUtc.UtcDateTime);
                q.Parameters.AddWithValue("@artifact",Convert.FromHexString(entry.ArtifactSha256));
                q.Parameters.AddWithValue("@previous",Convert.FromHexString(entry.PreviousSha256));
                q.Parameters.AddWithValue("@hash",Convert.FromHexString(entry.EntrySha256));
                if(await q.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Entry write");
            }
            await using(var q=Scoped(db,tx,"INSERT INTO i15_payload VALUES(@r,@t,@b,@i,@n,@nonce,@tag,@cipher)",scope))
            {
                q.Parameters.AddWithValue("@n",entry.Ordinal);q.Parameters.AddWithValue("@nonce",payload.Nonce);
                q.Parameters.AddWithValue("@tag",payload.Tag);q.Parameters.AddWithValue("@cipher",payload.Ciphertext);
                if(await q.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Payload write");
            }
            await using(var q=Scoped(db,tx,"""
                UPDATE i15_anchor SET entries=@next,tail=@tail WHERE realm=@r AND tenant_id=@t AND branch_id=@b
                 AND incident_id=@i AND entries=@old AND tail=@previous
                """,scope))
            {
                q.Parameters.AddWithValue("@next",entry.Ordinal);q.Parameters.AddWithValue("@tail",Convert.FromHexString(entry.EntrySha256));
                q.Parameters.AddWithValue("@old",anchor.Count);q.Parameters.AddWithValue("@previous",Convert.FromHexString(anchor.Tail));
                if(await q.ExecuteNonQueryAsync()!=1)throw new InvalidOperationException("Anchor CAS");
            }
            if(abortBeforeCommit){await tx.RollbackAsync();return false;}
            await tx.CommitAsync();return true;
        }
        catch(MySqlException e) when(e.Number==1062){await tx.RollbackAsync();return false;}
    }
}
