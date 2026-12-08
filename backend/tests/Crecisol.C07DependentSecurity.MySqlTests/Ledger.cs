using System.Data;
using System.Security.Cryptography;
using MySqlConnector;

namespace Crecisol.C07DependentSecurity;

internal enum WriteResult { Denied, Applied, Duplicate }
internal sealed class Ledger(string dsn,byte[] key)
{
    // Fixture only. No runtime source of authority or grant, payment provider,
    // charge, external webhook, HTTP route, or product schema.
    private MySqlConnection Connect()
    {
        var b=new MySqlConnectionStringBuilder(dsn);
        if(b.Server!="127.0.0.1"||b.Port is 0 or 3306||b.Pooling||
           b.Database!="crecisol_c07_dependent_fixture"||b.UserID!="c07_dependent_writer_test")
            throw new InvalidOperationException("Only disposable fixture allowed.");
        return new MySqlConnection(dsn);
    }
    private static MySqlCommand Command(MySqlConnection db,MySqlTransaction tx,string sql,Guid tenant,Guid id)
    {
        var cmd=new MySqlCommand(sql,db,tx);
        cmd.Parameters.AddWithValue("@tenant",Common.Id(tenant));
        cmd.Parameters.AddWithValue("@id",Common.Id(id));
        return cmd;
    }
    private static DateTimeOffset Utc(DateTime value)=>new(DateTime.SpecifyKind(value,DateTimeKind.Utc));
    private static async Task<DateTimeOffset> Clock(MySqlConnection db,MySqlTransaction tx)
    {
        await using var cmd=new MySqlCommand("SELECT UTC_TIMESTAMP(6)",db,tx);
        return Utc((DateTime)(await cmd.ExecuteScalarAsync())!);
    }

    internal async Task<WriteResult> Redeem(PaymentIntent i,byte[] signature,bool abort=false)
    {
        if(i.Scope is not {Valid:true}||i.OfferId==Guid.Empty) return WriteResult.Denied;
        await using var db=Connect();await db.OpenAsync();
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            Offer offer;bool used;
            await using(var cmd=Command(db,tx,"""
                SELECT revision,unit_price,quantity,tax_bp,currency,token_hash,issued_utc,expires_utc,revoked,used
                FROM c07_offer WHERE tenant_id=@tenant AND offer_id=@id FOR UPDATE
                """,i.Scope.Tenant,i.OfferId))
            await using(var r=await cmd.ExecuteReaderAsync())
            {
                if(!await r.ReadAsync()) return WriteResult.Denied;
                offer=new(i.Scope.Tenant,i.OfferId,r.GetInt64(0),r.GetInt64(1),r.GetInt32(2),
                    r.GetInt32(3),r.GetString(4),Convert.ToHexStringLower((byte[])r.GetValue(5)),
                    Utc(r.GetDateTime(6)),Utc(r.GetDateTime(7)),r.GetInt32(8)!=0);
                used=r.GetInt32(9)!=0;
            }
            var receipt=Commerce.Evaluate(offer,i,signature,key,await Clock(db,tx));
            if(receipt is null) return WriteResult.Denied;
            var digest=SHA256.HashData(Commerce.Canonical(i));
            if(used)
            {
                await using var cmd=Command(db,tx,"""
                    SELECT intent_hash FROM c07_effect WHERE tenant_id=@tenant AND offer_id=@id
                    AND request_id=@request AND webhook_id=@webhook
                    """,i.Scope.Tenant,i.OfferId);
                cmd.Parameters.AddWithValue("@request",Common.Id(i.RequestId));
                cmd.Parameters.AddWithValue("@webhook",Common.Id(i.WebhookId));
                return await cmd.ExecuteScalarAsync() is byte[] old&&
                    CryptographicOperations.FixedTimeEquals(old,digest)?WriteResult.Duplicate:WriteResult.Denied;
            }
            await using(var cas=Command(db,tx,"""
                UPDATE c07_offer SET used=1 WHERE tenant_id=@tenant AND offer_id=@id
                 AND revision=@revision AND used=0 AND revoked=0 AND expires_utc>UTC_TIMESTAMP(6)
                """,i.Scope.Tenant,i.OfferId))
            {
                cas.Parameters.AddWithValue("@revision",i.OfferRevision);
                if(await cas.ExecuteNonQueryAsync()!=1) return WriteResult.Denied;
            }
            await using(var append=Command(db,tx,"""
                INSERT INTO c07_effect(tenant_id,offer_id,request_id,webhook_id,intent_hash,amount,currency)
                VALUES(@tenant,@id,@request,@webhook,@digest,@amount,@currency)
                """,i.Scope.Tenant,i.OfferId))
            {
                append.Parameters.AddWithValue("@request",Common.Id(i.RequestId));
                append.Parameters.AddWithValue("@webhook",Common.Id(i.WebhookId));
                append.Parameters.AddWithValue("@digest",digest);
                append.Parameters.AddWithValue("@amount",receipt.Amount);
                append.Parameters.AddWithValue("@currency",receipt.Currency);
                if(await append.ExecuteNonQueryAsync()!=1) throw new InvalidOperationException("Missing fixture effect.");
            }
            if(abort){await tx.RollbackAsync();return WriteResult.Denied;}
            await tx.CommitAsync();return WriteResult.Applied;
        }
        catch(MySqlException ex) when(ex.Number==1062)
        {
            await tx.RollbackAsync();return WriteResult.Denied;
        }
    }

    internal async Task<WriteResult> Close(CaseIntent i,CaseAcl acl,CaseApproval approval,CaseAttachment attachment,bool abort=false)
    {
        if(i.Author is not {Valid:true}||i.Id==Guid.Empty||i.To!=Stage.Closed) return WriteResult.Denied;
        await using var db=Connect();await db.OpenAsync();
        await using var tx=await db.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            CaseHead head;
            await using(var cmd=Command(db,tx,"""
                SELECT revision,stage,content_hash FROM c07_case
                WHERE tenant_id=@tenant AND case_id=@id FOR UPDATE
                """,i.Author.Tenant,i.Id))
            await using(var r=await cmd.ExecuteReaderAsync())
            {
                if(!await r.ReadAsync()) return WriteResult.Denied;
                head=new(i.Author.Tenant,i.Id,r.GetInt64(0),(Stage)r.GetInt32(1),
                    Convert.ToHexStringLower((byte[])r.GetValue(2)));
            }
            if(!Cases.Transition(head,i,acl,approval,attachment,await Clock(db,tx)))
                return WriteResult.Denied;
            await using(var cmd=Command(db,tx,"""
                UPDATE c07_case SET stage=4,revision=@next WHERE tenant_id=@tenant AND case_id=@id
                AND revision=@expected AND stage=3
                """,head.Tenant,head.Id))
            {
                cmd.Parameters.AddWithValue("@expected",head.Version);
                cmd.Parameters.AddWithValue("@next",head.Version+1);
                if(await cmd.ExecuteNonQueryAsync()!=1) return WriteResult.Denied;
            }
            await using(var cmd=Command(db,tx,"""
                INSERT INTO c07_case_event(tenant_id,case_id,revision,from_stage,to_stage,request_id,approval_id,attachment_hash)
                VALUES(@tenant,@id,@next,3,4,@request,@approval,@attachment)
                """,head.Tenant,head.Id))
            {
                cmd.Parameters.AddWithValue("@next",head.Version+1);
                cmd.Parameters.AddWithValue("@request",Common.Id(i.RequestId));
                cmd.Parameters.AddWithValue("@approval",Common.Id(approval.Id));
                cmd.Parameters.AddWithValue("@attachment",Convert.FromHexString(attachment.Digest));
                if(await cmd.ExecuteNonQueryAsync()!=1) throw new InvalidOperationException("Missing fixture event.");
            }
            if(abort){await tx.RollbackAsync();return WriteResult.Denied;}
            await tx.CommitAsync();return WriteResult.Applied;
        }
        catch(MySqlException ex) when(ex.Number==1062)
        {
            await tx.RollbackAsync();return WriteResult.Denied;
        }
    }
}
