using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using Crecisol.Application.Identity;

namespace Crecisol.Infrastructure.Identity;

public sealed partial class MySqlOperationalIdentityFlow
{
    private const int DelegationPageSize=8;
    private const int DelegationCursorBytes=72;
    private const int DelegationCandidateBatchLimit=8; // At most 72 raw candidates per request.
    // Only an authorized selector can enter a cursor. Purpose binds it to
    // this exact host/session and revisions; v3 rejects old raw-scan cursors.
    private string DelegationCursorPurpose(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,
        Dictionary<string,object> session,Dictionary<string,object> factor,long entitlementRevision) =>
        string.Join(":", "c06-delegation-catalog/v3",Hex(tenant),Hex(actor),Hex(Bytes(member,"membership_id")),
            Hex(Bytes(session,"session_id")),Hex(Bytes(factor,"factor_id")),
            Number(account,"security_revision").ToString(CultureInfo.InvariantCulture),
            Number(member,"approval_revision").ToString(CultureInfo.InvariantCulture),
            Number(session,"session_revision").ToString(CultureInfo.InvariantCulture),
            Number(factor,"factor_revision").ToString(CultureInfo.InvariantCulture),
            Number(u.VerifiedHost!,"host_revision").ToString(CultureInfo.InvariantCulture),
            Number(u.VerifiedHost!,"catalog_revision").ToString(CultureInfo.InvariantCulture),
            entitlementRevision.ToString(CultureInfo.InvariantCulture));

    private bool TryDelegationCursor(string cursor,string purpose,DateTimeOffset now,out byte[] last)
    {
        last=new byte[64];
        if(cursor=="start")return true;
        if(cursor.Length!=136)return false;
        byte[]? plain=null;
        try
        {
            var envelope=Convert.FromBase64String(cursor);
            if(envelope.Length!=DelegationCursorBytes+28 ||
               Convert.ToBase64String(envelope)!=cursor)return false;
            plain=Unprotect(envelope,purpose);
            var expiry=BinaryPrimitives.ReadInt64BigEndian(plain);
            if(expiry<=now.ToUnixTimeSeconds() || expiry>now.ToUnixTimeSeconds()+300)return false;
            plain.AsSpan(8,64).CopyTo(last);
            for(int i=0;i<64;i+=16)
                if(DbId(last.AsSpan(i,16).ToArray())==Guid.Empty)return false;
            return true;
        }
        catch(FormatException){return false;}
        catch(CryptographicException){return false;}
        finally {if(plain is not null)CryptographicOperations.ZeroMemory(plain);}
    }

    private string SealDelegationCursor(Dictionary<string,object> row,string purpose,DateTimeOffset now)
    {
        var plain=new byte[DelegationCursorBytes];
        try
        {
            BinaryPrimitives.WriteInt64BigEndian(plain,now.ToUnixTimeSeconds()+300);
            Bytes(row,"branch_id").CopyTo(plain,8);
            Bytes(row,"resource_id").CopyTo(plain,24);
            Bytes(row,"membership_id").CopyTo(plain,40);
            Bytes(row,"role_id").CopyTo(plain,56);
            return Convert.ToBase64String(Protect(plain,purpose));
        }
        finally {CryptographicOperations.ZeroMemory(plain);}
    }

    private async Task<OperationalIdentityResult> C06DelegationCatalogPage(Unit u,byte[] tenant,byte[] actor,
        Dictionary<string,object> account,Dictionary<string,object> member,Dictionary<string,object> session,
        Dictionary<string,object> factor,int idle,OperationalIdentityRequest request,CancellationToken ct)
    {
        if(Environment.GetEnvironmentVariable("CRECISOL_C06_DELEGATION_LAB_ENABLED")!="true" ||
           !request.Host.EndsWith(".example.test",StringComparison.Ordinal) || !u.VerifiedActor || u.VerifiedHost is null ||
           Text(member,"role_code") is not ("OWNER" or "ADMIN" or "tenant-owner" or "tenant-admin") ||
           request.Fields.Count!=1 || !request.Fields.TryGetValue("cursor",out var cursor) || cursor is null ||
           !await HasCurrentTerms(u,tenant,actor))return new(false);
        var ent=await u.One("""
            SELECT revision,valid_until_utc FROM c06_delegation_lab_entitlement
            WHERE tenant_id=@t AND enabled=1 AND valid_from_utc<=UTC_TIMESTAMP(6)
              AND valid_until_utc>UTC_TIMESTAMP(6) FOR SHARE
            """,("t",tenant));
        var clock=await u.One("SELECT UTC_TIMESTAMP(6) AS trusted_now_utc");
        if(ent is null || clock is null || Number(ent,"revision")<=0)return new(false);
        var now=Utc(clock,"trusted_now_utc");
        var purpose=DelegationCursorPurpose(u,tenant,actor,account,member,session,factor,Number(ent,"revision"));
        if(!TryDelegationCursor(cursor,purpose,now,out var last))return new(false);

        static byte[] ScanKey(Dictionary<string,object> row)
        {
            var key=new byte[64];
            Bytes(row,"branch_id").CopyTo(key,0);
            Bytes(row,"resource_id").CopyTo(key,16);
            Bytes(row,"membership_id").CopyTo(key,32);
            Bytes(row,"role_id").CopyTo(key,48);
            return key;
        }

        // Bounded candidate metadata, not a general membership directory.
        // Prefilter by persisted independent root/child provenance before
        // pagination so missing or stale commercial approval cannot expose
        // candidate selectors or continuation. Full current authorization is
        // still performed by the identical locked inspection for every item.
        // Also filter by direct source or existing revocable issuance. No private reference,
        // profile, mailbox, credential or arbitrary role is selected.
        Task<List<Dictionary<string,object>>> ReadCandidates(byte[] after,bool first)=>u.All("""
            SELECT c.branch_id,c.resource_id,m.membership_id,role.role_id
            FROM c06_delegation_ceiling c
            JOIN c05_identity_branch b ON b.tenant_id=c.tenant_id AND b.branch_id=c.branch_id
            JOIN c05_identity_private_resource x ON x.tenant_id=c.tenant_id AND x.branch_id=c.branch_id AND x.resource_id=c.resource_id
            JOIN c05_identity_membership m ON m.tenant_id=c.tenant_id AND m.membership_id<>c.actor_membership_id
            JOIN c05_identity_account recipient_account ON recipient_account.account_id=m.account_id
            JOIN c06_delegation_role role ON role.tenant_id=c.tenant_id AND role.retired_at_utc IS NULL
            LEFT JOIN c06_delegation_cycle_head h ON h.tenant_id=c.tenant_id AND h.branch_id=c.branch_id
              AND h.resource_id=c.resource_id AND h.action_id=c.action_id AND h.subject_membership_id=m.membership_id
            LEFT JOIN c06_delegation_grant g ON g.tenant_id=h.tenant_id AND g.grant_id=h.grant_id
              AND g.subject_membership_id=h.subject_membership_id AND g.branch_id=h.branch_id
              AND g.resource_id=h.resource_id AND g.action_id=h.action_id AND g.role_id=h.role_id
              AND g.revision=h.issuance_revision
            LEFT JOIN c06_delegation_revocation v ON v.tenant_id=g.tenant_id AND v.grant_id=g.grant_id
            WHERE c.tenant_id=@t AND c.actor_membership_id=@m AND m.account_id<>@a
              AND c.action_id='identity.private.read' AND c.revoked_at_utc IS NULL
              AND c.valid_from_utc<=UTC_TIMESTAMP(6) AND c.valid_until_utc>UTC_TIMESTAMP(6)
              AND role.created_at_utc<=UTC_TIMESTAMP(6) AND b.active=1 AND x.resource_state=1
              AND ((@owner=1 AND EXISTS(
                    SELECT 1 FROM c06_owner_root_ceiling root
                    WHERE root.tenant_id=c.tenant_id AND root.owner_membership_id=c.actor_membership_id
                      AND root.owner_account_id=@a AND root.branch_id=c.branch_id AND root.resource_id=c.resource_id
                      AND root.action_id=c.action_id AND root.revision=1 AND root.revoked_at_utc IS NULL
                      AND root.ceiling_revision=c.revision AND root.entitlement_revision=@er
                      AND root.account_revision=@ar AND root.membership_revision=@mr
                      AND root.recorded_at_utc<=UTC_TIMESTAMP(6) AND root.valid_from_utc<=UTC_TIMESTAMP(6)
                      AND root.valid_until_utc>UTC_TIMESTAMP(6)))
                   OR (@owner=0 AND EXISTS(
                    SELECT 1 FROM c06_owner_ceiling_event ev
                    JOIN c06_owner_ceiling_confirmation p ON p.tenant_id=ev.tenant_id AND p.challenge_hmac=ev.challenge_hmac
                      AND p.recipient_membership_id=ev.recipient_membership_id AND p.branch_id=ev.branch_id
                      AND p.resource_id=ev.resource_id AND p.action_id=ev.action_id
                    JOIN c06_owner_root_ceiling rt ON rt.tenant_id=p.tenant_id AND rt.root_approval_ref=p.root_approval_ref
                      AND rt.owner_account_id=p.owner_account_id AND rt.owner_membership_id=p.owner_membership_id
                      AND rt.branch_id=p.branch_id AND rt.resource_id=p.resource_id AND rt.action_id=p.action_id
                    JOIN c06_owner_admin_authority au ON au.tenant_id=p.tenant_id AND au.authority_id=p.authority_id
                      AND au.owner_account_id=p.owner_account_id AND au.owner_membership_id=p.owner_membership_id
                      AND au.branch_id=p.branch_id AND au.resource_id=p.resource_id AND au.action_id=p.action_id
                    WHERE ev.tenant_id=c.tenant_id AND ev.recipient_membership_id=c.actor_membership_id
                      AND ev.branch_id=c.branch_id AND ev.resource_id=c.resource_id AND ev.action_id=c.action_id
                      AND ev.revision=c.revision AND ev.revision=1 AND p.command_code=1 AND p.expected_revision=0
                      AND p.recipient_account_id=@a AND p.recipient_account_revision=@ar AND p.recipient_membership_revision=@mr
                      AND p.entitlement_revision=@er AND p.consumed_at_utc=ev.recorded_at_utc
                      AND p.accepted_step>0 AND ev.recorded_at_utc<=UTC_TIMESTAMP(6)
                      AND p.ceiling_until_utc>UTC_TIMESTAMP(6)
                      AND rt.revision=1 AND rt.revoked_at_utc IS NULL AND rt.entitlement_revision=@er
                      AND rt.ceiling_revision=p.parent_revision AND rt.source_grant_id=p.source_grant_id
                      AND rt.source_revision=p.source_revision AND rt.valid_until_utc>UTC_TIMESTAMP(6)
                      AND au.revision=p.authority_revision AND au.approval_ref=p.approval_ref
                      AND au.revoked_at_utc IS NULL AND au.entitlement_revision=@er
                      AND au.valid_until_utc>UTC_TIMESTAMP(6))))
              AND (((h.grant_id IS NULL OR
                    (g.grant_id IS NOT NULL AND h.role_id=role.role_id AND h.terminal_at_utc=v.revoked_at_utc
                     AND h.revision=v.revision AND h.revision=g.revision+1 AND MOD(h.revision,2)=0
                     AND h.revision<=9223372036854775804))
                    AND c.may_assign=1 AND m.membership_state=1
                    AND recipient_account.account_state=1 AND recipient_account.mailbox_verified_at_utc IS NOT NULL
                    AND m.granted_at_utc<=UTC_TIMESTAMP(6) AND m.expires_at_utc>UTC_TIMESTAMP(6)
                    AND m.role_code IN('MEMBER','STAFF','VIEWER','MANAGER','tenant-staff','tenant-viewer','tenant-branch-manager')
                    AND EXISTS(SELECT 1 FROM c05_identity_resource_grant src
                      WHERE src.tenant_id=c.tenant_id AND src.account_id=@a AND src.branch_id=c.branch_id
                        AND src.permission_code='RESOURCE_READ' AND src.revoked_at_utc IS NULL
                        AND src.granted_at_utc<=UTC_TIMESTAMP(6) AND src.expires_at_utc>UTC_TIMESTAMP(6)
                        AND ((src.scope_kind=2 AND src.resource_id IS NULL) OR
                             (src.scope_kind=1 AND src.resource_id=c.resource_id AND x.owner_account_id=@a))))
                   OR (g.role_id=role.role_id AND h.revision=g.revision AND h.terminal_at_utc IS NULL
                       AND v.grant_id IS NULL AND c.may_revoke=1))
              AND (@first=1 OR (c.branch_id,c.resource_id,m.membership_id,role.role_id)>(@lb,@lr,@lm,@lrole))
            ORDER BY c.branch_id,c.resource_id,m.membership_id,role.role_id
            LIMIT 9 FOR SHARE
            """,("t",tenant),("m",Bytes(member,"membership_id")),("a",actor),("first",first?1:0),
            ("owner",Text(member,"role_code") is "OWNER" or "tenant-owner"?1:0),("er",Number(ent,"revision")),
            ("ar",Number(account,"security_revision")),("mr",Number(member,"approval_revision")),
            ("lb",after[..16]),("lr",after[16..32]),("lm",after[32..48]),("lrole",after[48..64]));
        var items=new List<C06DelegationCatalogItem>(DelegationPageSize);
        Dictionary<string,object>? lastAuthorized=null;
        var scanAfter=last;
        var firstPage=cursor=="start";
        var originalSubject=u.Subject;
        try
        {
            for(var batch=0;batch<DelegationCandidateBatchLimit;batch++)
            {
                ct.ThrowIfCancellationRequested();
                var rows=await ReadCandidates(scanAfter,firstPage);
                firstPage=false;
                foreach(var row in rows)
                {
                    ct.ThrowIfCancellationRequested();
                    var branch=DbId(Bytes(row,"branch_id"));var resource=DbId(Bytes(row,"resource_id"));
                    var membership=DbId(Bytes(row,"membership_id"));var role=DbId(Bytes(row,"role_id"));
                    var fields=new Dictionary<string,string>(StringComparer.Ordinal)
                    {
                        ["branchId"]=branch.ToString("D"),["resourceId"]=resource.ToString("D"),
                        ["membershipId"]=membership.ToString("D"),["roleId"]=role.ToString("D")
                    };
                    // Exact same locked policy as standalone inspection.
                    // A raw ninth row cannot advertise another page.
                    var result=await C06DelegationTransition(u,tenant,actor,account,member,session,factor,idle,
                        request with {Operation="delegation/inspect",Fields=fields},ct);
                    if(result.Allowed && result.Value is C06DelegationInspection inspection)
                    {
                        if(items.Count==DelegationPageSize)
                            return new(true,new C06DelegationCatalog(items,SealDelegationCursor(lastAuthorized!,purpose,now)));
                        items.Add(new(branch,resource,membership,role,inspection));
                        lastAuthorized=row;
                    }
                }
                // End is proven by the ordered SQL query, not an empty
                // authorized page. Internal scan keys never cross HTTP.
                if(rows.Count<DelegationPageSize+1)
                    return new(true,new C06DelegationCatalog(items,null));
                scanAfter=ScanKey(rows[^1]);
            }
            // Bounded work and locks. Do not claim a complete page, emit a
            // raw continuation, or silently truncate when certainty runs out.
            return new(false);
        }
        finally {u.Subject=originalSubject;}
    }
}
