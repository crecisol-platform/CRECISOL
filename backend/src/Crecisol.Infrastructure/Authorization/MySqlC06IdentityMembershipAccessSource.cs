using System.Data;
using System.Security.Cryptography;
using System.Text;
using Crecisol.Domain.Authorization;
using MySqlConnector;

namespace Crecisol.Infrastructure.Authorization;

// Internal exact projection; never an authorization or independently publishable receipt.
internal sealed record C06IdentityMemberProjection(string RoleCode,int ProfileKind,
    DateTimeOffset GrantedAtUtc,DateTimeOffset ExpiresAtUtc,DateTimeOffset ChangedAtUtc,
    DateTimeOffset AccountCreatedAtUtc,DateTimeOffset MailboxVerifiedAtUtc)
{
    public override string ToString()=>"C06IdentityMemberProjection[redacted;not_authorization]";
}

internal sealed class MySqlC06IdentityMembershipAccessSource(MySqlConnection connection,MySqlTransaction transaction)
{
    internal static readonly Guid Handler=Guid.ParseExact("7f060011-b101-4000-8000-000000000001","D");
    private static byte[] Key(Guid id)=>id.ToByteArray(true);
    private static DateTimeOffset Time(DateTime value)=>new(DateTime.SpecifyKind(value,DateTimeKind.Utc));

    // The caller must independently verify the resolution plan, authority, recipient
    // and fresh MFA. This adapter only verifies the exact current bounded data.
    internal async Task<C06IdentityMemberProjection?> ReadLockedAsync(C06PrivacyReviewScope? scope,
        C06PrivacyVersionRef? target,Guid verification,long version,ReadOnlyMemory<byte> key,
        DateTimeOffset now,CancellationToken ct)
    {
        if(transaction.Connection!=connection||transaction.IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable identity membership access required.");
        if(scope is null||scope.Tenant is null||scope.Subject is null||scope.RequestId==Guid.Empty||
           scope.Right!="access"||scope.Category!="identity"||target is null||target.Id==Guid.Empty||
           target.Revision<=0||verification==Guid.Empty||version<=0||key.Length!=32||
           CryptographicOperations.FixedTimeEquals(key.Span,new byte[32])||
           now.Offset!=TimeSpan.Zero||now<=DateTimeOffset.UnixEpoch||now.Ticks%10!=0)return null;
        await using var cmd=new MySqlCommand("""
            SELECT s.membership_id,s.account_revision,s.membership_revision,s.identity_commitment,
              m.role_code,m.profile_kind,m.granted_at_utc,m.expires_at_utc,m.changed_at_utc,
              a.created_at_utc,a.mailbox_verified_at_utc
            FROM c06_privacy_identity_member_target s
            JOIN c06_privacy_request q ON q.tenant_id=s.tenant_id AND q.request_id=s.request_id
              AND q.account_id=s.subject_account_id AND q.membership_id=s.membership_id
            JOIN c06_privacy_resolution_target t ON t.tenant_id=s.tenant_id AND t.request_id=s.request_id
              AND t.target_id=s.target_id AND t.revision=s.target_revision AND t.verification_ref=s.verification_ref
              AND t.subject_account_id=s.subject_account_id
            JOIN c05_identity_membership m ON m.tenant_id=s.tenant_id AND m.membership_id=s.membership_id
              AND m.account_id=s.subject_account_id
            JOIN c05_identity_account a ON a.account_id=s.subject_account_id
            WHERE s.tenant_id=@t AND s.request_id=@q AND s.subject_account_id=@subject
              AND s.target_id=@target AND s.target_revision=@rev AND s.verification_ref=@verification
              AND s.key_version=@version AND q.right_code='access' AND q.category_code='identity'
              AND q.identity_state='mfa-verified' AND t.handler_id=@handler AND t.handler_revision=1
              AND t.withdrawn_at_utc IS NULL AND t.protected_records_excluded=1
              AND t.verified_at_utc<=s.recorded_at_utc AND s.recorded_at_utc<=@now AND @now<=UTC_TIMESTAMP(6)
              AND a.account_state=1 AND a.mailbox_verified_at_utc IS NOT NULL AND a.security_revision=s.account_revision
              AND m.membership_state=1 AND m.approval_revision=s.membership_revision
              AND m.granted_at_utc<=@now AND m.expires_at_utc>UTC_TIMESTAMP(6)
              AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target n WHERE n.tenant_id=t.tenant_id
                AND n.request_id=t.request_id AND n.revision>t.revision)
            LIMIT 2 FOR SHARE
            """,connection,transaction);
        foreach(var (name,value) in new (string,object)[]{
            ("t",Key(scope.Tenant.Value)),("q",Key(scope.RequestId)),("subject",Key(scope.Subject.Value)),
            ("target",Key(target.Id)),("rev",target.Revision),("verification",Key(verification)),
            ("version",version),("handler",Key(Handler)),("now",now.UtcDateTime)})
            cmd.Parameters.AddWithValue("@"+name,value);
        await using var row=await cmd.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct))return null;
        var member=new Guid((byte[])row.GetValue(0),true);
        var ar=row.GetInt64(1);var mr=row.GetInt64(2);var stored=(byte[])row.GetValue(3);
        var data=new C06IdentityMemberProjection(row.GetString(4),Convert.ToInt32(row.GetValue(5)),
            Time(row.GetDateTime(6)),Time(row.GetDateTime(7)),Time(row.GetDateTime(8)),
            Time(row.GetDateTime(9)),Time(row.GetDateTime(10)));
        if(member==Guid.Empty||ar<=0||mr<=0||stored.Length!=32||
           data.RoleCode.Length is <1 or >64||!data.RoleCode.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.')||
           data.ProfileKind is <1 or >3||data.GrantedAtUtc<=DateTimeOffset.UnixEpoch||
           data.GrantedAtUtc>now||data.ExpiresAtUtc<=now||data.ChangedAtUtc>now||
           data.AccountCreatedAtUtc<=DateTimeOffset.UnixEpoch||data.AccountCreatedAtUtc>now||
           data.MailboxVerifiedAtUtc<=DateTimeOffset.UnixEpoch||data.MailboxVerifiedAtUtc>now||
           data.ChangedAtUtc<=DateTimeOffset.UnixEpoch||await row.ReadAsync(ct))return null;
        using var buffer=new MemoryStream();using var writer=new BinaryWriter(buffer,Encoding.UTF8,true);
        writer.Write("CRECISOL/C06/identity-membership-access/v1");
        foreach(var id in new[]{Handler,scope.Tenant.Value,scope.Subject.Value,scope.RequestId,target.Id})writer.Write(Key(id));
        writer.Write(target.Revision);writer.Write(Key(verification));writer.Write(Key(member));
        writer.Write(ar);writer.Write(mr);writer.Write(version);writer.Write(data.RoleCode);writer.Write(data.ProfileKind);
        foreach(var value in new[]{data.GrantedAtUtc,data.ExpiresAtUtc,data.ChangedAtUtc,data.AccountCreatedAtUtc,
            data.MailboxVerifiedAtUtc})writer.Write(value.UtcTicks);
        writer.Flush();var bytes=buffer.ToArray();byte[]? hash=null;
        try{hash=HMACSHA256.HashData(key.Span,bytes);return CryptographicOperations.FixedTimeEquals(hash,stored)?data:null;}
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            if(hash is not null)CryptographicOperations.ZeroMemory(hash);
            if(buffer.TryGetBuffer(out var segment))CryptographicOperations.ZeroMemory(segment.AsSpan());
        }
    }
}
