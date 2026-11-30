using System.Buffers.Binary;
using System.Security.Cryptography;
using Crecisol.Application.Identity;

namespace Crecisol.Infrastructure.Identity;

public sealed partial class MySqlOperationalIdentityFlow
{
    private const int ReviewPageSize=3;

    // Cursor contains only a random request identifier and expiry, encrypted
    // with authenticated purpose bound to current tenant/session/revisions.
    // Revalidate authority and the complete assessment on every page.
    private bool TryReviewCursor(string cursor,string purpose,DateTimeOffset now,out byte[] last)
    {
        last=new byte[16];
        if(cursor=="start")return true;
        if(cursor.Length!=72)return false;
        byte[]? plain=null;
        try
        {
            var envelope=Convert.FromBase64String(cursor);
            if(envelope.Length!=52||Convert.ToBase64String(envelope)!=cursor)return false;
            plain=Unprotect(envelope,purpose);
            if(plain.Length!=24)return false;
            var expiry=BinaryPrimitives.ReadInt64BigEndian(plain);
            if(expiry<=now.ToUnixTimeSeconds()||expiry>now.ToUnixTimeSeconds()+300)return false;
            plain.AsSpan(8,16).CopyTo(last);
            return DbId(last)!=Guid.Empty;
        }
        catch(FormatException){return false;}
        catch(CryptographicException){return false;}
        finally{if(plain is not null)CryptographicOperations.ZeroMemory(plain);}
    }

    private string SealReviewCursor(byte[] request,string purpose,DateTimeOffset now)
    {
        var plain=new byte[24];
        try
        {
            BinaryPrimitives.WriteInt64BigEndian(plain,now.ToUnixTimeSeconds()+300);
            request.CopyTo(plain,8);
            return Convert.ToBase64String(Protect(plain,purpose));
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }

    private async Task<OperationalIdentityResult> C06ReviewCatalog(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> factor,int idle,OperationalIdentityRequest r,CancellationToken ct)
    {
        // Caller already checked the independent lab flag, host and verified
        // membership. No tenant, subject, reviewer or filters from the client.
        if(r.Fields.Count!=1||!r.Fields.TryGetValue("cursor",out var cursor)||cursor is null||u.VerifiedHost is null)
            return new(false);
        var clock=await u.One("SELECT UTC_TIMESTAMP(6) AS trusted_now_utc");
        if(clock is null)return new(false);
        var now=Utc(clock,"trusted_now_utc");
        _=ResolveC06TenantContextFromLockedRows(u.VerifiedHost,tenant,account,member,session,factor,idle,now);
        var purpose="c06-review-catalog/v1:"+PrivacyContext(u,tenant,actor,account,member,session,factor);
        if(!TryReviewCursor(cursor,purpose,now,out var last))return new(false);
        // Leading index: tenant/reviewer/membership/request/revision.
        // Limit candidate examination to three per page; a noneligible
        // candidate is skipped, not disclosed; cursor records last scanned.
        var rows=await u.All("""
            SELECT r.request_id
            FROM c06_privacy_review_authority r
            WHERE r.tenant_id=@t AND r.reviewer_account_id=@a AND r.reviewer_membership_id=@m
              AND r.account_revision=@ar AND r.membership_revision=@mr
              AND r.request_id>@last AND r.revoked_at_utc IS NULL
              AND r.valid_from_utc<=UTC_TIMESTAMP(6) AND r.valid_until_utc>UTC_TIMESTAMP(6)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_review_authority newer
                WHERE newer.tenant_id=r.tenant_id AND newer.request_id=r.request_id
                  AND newer.reviewer_account_id=r.reviewer_account_id AND newer.revision>r.revision)
            ORDER BY r.request_id LIMIT 4 FOR SHARE
            """,("t",tenant),("a",actor),("m",Bytes(member,"membership_id")),
            ("ar",Number(account,"security_revision")),("mr",Number(member,"approval_revision")),("last",last));
        var items=new List<C06PrivacyReviewInspection>(ReviewPageSize);
        foreach(var row in rows.Take(ReviewPageSize))
        {
            ct.ThrowIfCancellationRequested();
            var id=DbId(Bytes(row,"request_id"));
            var fields=new Dictionary<string,string>(StringComparer.Ordinal){["requestId"]=id.ToString("D")};
            var result=await C06ReviewTransition(u,tenant,actor,account,member,session,factor,idle,
                r with {Operation="privacy/review/inspect",Fields=fields},ct);
            if(result.Allowed&&result.Value is C06PrivacyReviewInspection candidate)items.Add(candidate);
        }
        var next=rows.Count>ReviewPageSize?SealReviewCursor(Bytes(rows[ReviewPageSize-1],"request_id"),purpose,now):null;
        return new(true,new C06PrivacyReviewPage(items,next));
    }
}
