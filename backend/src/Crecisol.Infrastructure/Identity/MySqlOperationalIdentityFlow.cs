using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Crecisol.Application.Identity;
using MySqlConnector;

namespace Crecisol.Infrastructure.Identity;

/// <summary>
/// One operational schema and one transaction per security transition. Account,
/// membership, factor and session are revalidated under locks, never from claims.
/// The opt-in composition is restricted to isolated loopback/example.test use.
/// </summary>
public sealed partial class MySqlOperationalIdentityFlow : IOperationalIdentityFlow, IDisposable
{
    private readonly string dsn;
    private readonly byte[] tokenKey, encryptionKey, loginKey, mailboxHmacKey;
    private readonly Crecisol.Infrastructure.Authorization.C06ProfileRectificationKeys? rectificationKeys;
    private readonly Crecisol.Infrastructure.Authorization.C06ProfilePhotoMinimizationKeys? photoMinimizationKeys;
    private readonly Crecisol.Infrastructure.Authorization.C06ProfilePhotoRestrictionKeys? photoRestrictionKeys;
    private readonly IOperationalIdentityCrypto crypto;
    private readonly IOperationalPasskeyCrypto passkeys;
    private readonly string quotaDsn;
    private readonly string dummyPhc;
    // Fixed local bulkheads. Keep the previous total of eight concurrent
    // operations and 64 outstanding requests; neither realm can borrow the
    // other's reserved capacity. No caller-derived queue or dictionary keys.
    private readonly RealmAdmission tenantAdmission = new(6, 40);
    private readonly RealmAdmission platformAdmission = new(2, 24);

    public MySqlOperationalIdentityFlow(string trustedDsn, byte[] tokenKey,
        byte[] encryptionKey, byte[] loginKey, IOperationalIdentityCrypto crypto, IOperationalPasskeyCrypto passkeys, byte[] mailboxHmacKey)
    {
        var options = new MySqlConnectionStringBuilder(trustedDsn);
        if (options.Server is not ("127.0.0.1" or "localhost" or "::1") ||
            options.Database != "crecisol_c05" || options.AllowLoadLocalInfile ||
            options.AllowUserVariables || new[] { tokenKey, encryptionKey, loginKey, mailboxHmacKey }.Any(k => k.Length != 32))
            throw new InvalidOperationException("Isolated identity configuration required.");
        options.ConnectionTimeout = 3;
        options.DefaultCommandTimeout = 8;
        options.MaximumPoolSize = 20;
        dsn = options.ConnectionString;
        // Quota reservations commit independently of denied transitions. They
        // must not wait for a connection held by every concurrent outer request.
        options.ApplicationName = "CRECISOL-C05-quota";
        quotaDsn = options.ConnectionString;
        this.tokenKey = tokenKey.ToArray();
        this.encryptionKey = encryptionKey.ToArray();
        this.loginKey = loginKey.ToArray();
        this.mailboxHmacKey = mailboxHmacKey.ToArray();
        this.crypto = crypto;
        this.passkeys = passkeys;
        dummyPhc = crypto.HashPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
    }

    // Explicit server-only composition, not registered in the default API.
    public MySqlOperationalIdentityFlow(string trustedDsn, byte[] tokenKey,
        byte[] encryptionKey, byte[] loginKey, IOperationalIdentityCrypto crypto, IOperationalPasskeyCrypto passkeys,
        byte[] mailboxHmacKey, Crecisol.Infrastructure.Authorization.C06ProfileRectificationKeys rectificationKeys)
        : this(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(rectificationKeys);
            this.rectificationKeys=rectificationKeys.CloneFor(this.tokenKey,this.encryptionKey,this.loginKey,this.mailboxHmacKey);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    // Explicit isolated composition. Do not register in the default API.
    private MySqlOperationalIdentityFlow(string trustedDsn,byte[] tokenKey,byte[] encryptionKey,byte[] loginKey,
        IOperationalIdentityCrypto crypto,IOperationalPasskeyCrypto passkeys,byte[] mailboxHmacKey,
        Crecisol.Infrastructure.Authorization.C06ProfilePhotoMinimizationKeys photoKeys)
        : this(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(photoKeys);
            photoMinimizationKeys=photoKeys.CloneFor(this.tokenKey,this.encryptionKey,this.loginKey,this.mailboxHmacKey);
        }
        catch{Dispose();throw;}
    }

    public static MySqlOperationalIdentityFlow CreatePhotoMinimizationLab(string trustedDsn,byte[] tokenKey,
        byte[] encryptionKey,byte[] loginKey,IOperationalIdentityCrypto crypto,IOperationalPasskeyCrypto passkeys,
        byte[] mailboxHmacKey,Crecisol.Infrastructure.Authorization.C06ProfilePhotoMinimizationKeys photoKeys)=>
        new(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey,photoKeys);

    // Explicit disposable laboratory only. No default DI or HTTP mapping.
    private MySqlOperationalIdentityFlow(string trustedDsn,byte[] tokenKey,byte[] encryptionKey,byte[] loginKey,
        IOperationalIdentityCrypto crypto,IOperationalPasskeyCrypto passkeys,byte[] mailboxHmacKey,
        Crecisol.Infrastructure.Authorization.C06ProfilePhotoRestrictionKeys restrictionKeys)
        : this(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(restrictionKeys);
            var cfg=new MySqlConnectionStringBuilder(trustedDsn);
            if(cfg.Server!="127.0.0.1"||cfg.Port is 0 or 3306||
               cfg.UserID is not ("c06_privacy_notice_test" or "c06_privacy_notice_rollback_test"))
                throw new InvalidOperationException("Disposable photo restriction laboratory principal required.");
            photoRestrictionKeys=restrictionKeys.CloneFor(this.tokenKey,this.encryptionKey,this.loginKey,this.mailboxHmacKey);
        }
        catch{Dispose();throw;}
    }

    public static MySqlOperationalIdentityFlow CreatePhotoRestrictionLab(string trustedDsn,byte[] tokenKey,
        byte[] encryptionKey,byte[] loginKey,IOperationalIdentityCrypto crypto,IOperationalPasskeyCrypto passkeys,
        byte[] mailboxHmacKey,Crecisol.Infrastructure.Authorization.C06ProfilePhotoRestrictionKeys restrictionKeys)=>
        new(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey,restrictionKeys);

    public Task<OperationalIdentityResult> ExecuteAsync(OperationalIdentityRequest request, CancellationToken ct)
    {
        // The operation comes from the server's closed route mapping, not
        // the JSON body. Reject a wrong platform host before reserving capacity.
        // The locked catalog and authorization checks in ExecuteCoreAsync
        // remain authoritative; admission is never a grant.
        var isPlatform = request.Operation.StartsWith("platform/", StringComparison.Ordinal);
        if (isPlatform && request.Host != "platform-admin.example.test")
            return Task.FromResult(new OperationalIdentityResult(false));
        return (isPlatform ? platformAdmission : tenantAdmission).RunAsync(this, request, ct);
    }

    private sealed class RealmAdmission(int concurrent, int maximumOutstanding)
    {
        private readonly SemaphoreSlim slots = new(concurrent, concurrent);
        private int outstanding;

        public async Task<OperationalIdentityResult> RunAsync(MySqlOperationalIdentityFlow owner,
            OperationalIdentityRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (Interlocked.Increment(ref outstanding) > maximumOutstanding)
            {
                Interlocked.Decrement(ref outstanding);
                return new(false);
            }
            try
            {
                await slots.WaitAsync(ct);
                try { return await owner.ExecuteCoreAsync(request, ct); }
                finally { slots.Release(); }
            }
            finally { Interlocked.Decrement(ref outstanding); }
        }
    }

    private async Task<OperationalIdentityResult> ExecuteCoreAsync(OperationalIdentityRequest request, CancellationToken ct)
    {
        // Separate opt-in root composition; ordinary runtime principals cannot
        // enter it and the dedicated root principal cannot enter ordinary C05.
        if(request.Operation.StartsWith("platform/root-governance/",StringComparison.Ordinal))
            return await C06RootGovernance(request,ct);
        if(rootGovernanceKeys is not null)return new(false);
        await using var db = new MySqlConnection(dsn);
        await db.OpenAsync(ct);
        // Isolated review and delegation provenance require serializable
        // range locks; preserve the existing transaction level elsewhere.
        var isolation=request.Operation is "privacy/review/catalog" or "privacy/review/inspect" or "privacy/review/prepare" or "privacy/review/confirm"
            or "privacy/notice/catalog" or "privacy/notice/inspect" or "privacy/notice/prepare" or "privacy/notice/confirm" or "privacy/notice/read"
            or "privacy/profile-access/catalog" or "privacy/profile-access/inspect" or "privacy/profile-access/prepare" or "privacy/profile-access/confirm" or "privacy/profile-access/read"
            or "privacy/identity-membership-access/catalog" or "privacy/identity-membership-access/inspect" or "privacy/identity-membership-access/prepare" or "privacy/identity-membership-access/confirm" or "privacy/identity-membership-access/read"
            or "privacy/profile-rectification/catalog" or "privacy/profile-rectification/inspect" or "privacy/profile-rectification/prepare" or "privacy/profile-rectification/confirm" or "privacy/profile-rectification/read"
            or "privacy/profile-photo-minimization/catalog" or "privacy/profile-photo-minimization/inspect" or "privacy/profile-photo-minimization/prepare" or "privacy/profile-photo-minimization/confirm" or "privacy/profile-photo-minimization/read"
            or "privacy/profile-photo-restriction/catalog" or "privacy/profile-photo-restriction/inspect" or "privacy/profile-photo-restriction/prepare" or "privacy/profile-photo-restriction/confirm" or "privacy/profile-photo-restriction/read"
            or "profile/read" or "profile/photo" or "profile/photo-upload"
            or "owner/roles/prepare" or "owner/roles/confirm"
            or "owner/roles/catalog"
            or "owner/ceilings/prepare" or "owner/ceilings/confirm"
            or "owner/ceilings/catalog"
            or "delegation/catalog" or "delegation/inspect" or "delegation/prepare" or "delegation/confirm" or "delegation/read"
            ?IsolationLevel.Serializable:IsolationLevel.ReadCommitted;
        await using var tx = await db.BeginTransactionAsync(isolation, ct);
        var unit = new Unit(db, tx, ct) { DeviceLabel = request.DeviceLabel is "Chromium" or "Firefox" or "Safari" ? request.DeviceLabel : "API",
            PeerHash = Digest("session-peer:" + request.Host, request.Peer) };
        // Fail closed until C05-017 retired all TOTP-SHA256 factors.
        if (await unit.One("SELECT policy_id FROM c05_totp_sha1_policy WHERE policy_id=1 AND status=1") is null)
            return new(false);
        if (request.Operation.StartsWith("platform/", StringComparison.Ordinal))
        {
            if (request.Host != "platform-admin.example.test") return new(false);
            var platformResult = await Platform(unit, request, ct);
            await unit.Run("INSERT INTO c05_platform_identity_audit(audit_id,operator_id,case_id,action_code,allowed,created_at_utc,purpose_hmac) VALUES(@id,@a,@case,@op,@ok,UTC_TIMESTAMP(6),@purpose)",
                ("id", Id()), ("a", unit.VerifiedActor ? (object?)unit.Actor ?? DBNull.Value : DBNull.Value), ("case", (object?)unit.Subject ?? DBNull.Value),
                ("op", request.Operation), ("ok", platformResult.Allowed), ("purpose", (object?)unit.PurposeHash ?? DBNull.Value));
            await tx.CommitAsync(ct);
            return platformResult with { SessionExpiresAtUtc = unit.SessionExpiresAtUtc, SessionIdleMinutes = unit.IdleMinutes };
        }
        var host = await unit.One("""
            SELECT h.tenant_id, h.host_revision, h.address_mode,
                   t.catalog_revision, t.address_mode AS catalog_address_mode
            FROM c04_verified_tenant_host h
            JOIN c04_tenant_catalog t ON t.tenant_id=h.tenant_id
            WHERE h.canonical_host=@host AND h.verification_state=2
            AND h.verified_at_utc<=UTC_TIMESTAMP(6) AND h.valid_until_utc>UTC_TIMESTAMP(6)
            AND h.changed_at_utc<=UTC_TIMESTAMP(6) AND h.host_revision>0
            AND t.lifecycle_state=3 AND t.updated_at_utc<=UTC_TIMESTAMP(6)
            AND t.catalog_revision>0 AND h.address_mode=t.address_mode FOR SHARE
            """, ("host", request.Host));
        if (host is null) return new(false);
        // C06-03: immutable host + catalog evidence remains server-side for
        // the authenticated transaction. It is never read from body or claims.
        unit.VerifiedHost = host;
        var tenant = Bytes(host, "tenant_id");
        // Persist quota before costly crypto, even when the operation is denied.
        if (!await ReserveTenantIngress(tenant, request, ct)) return new(false);
        OperationalIdentityResult result;
        if (request.Operation == "login") result = await Login(unit, tenant, request, ct);
        else if (request.Operation is "passkeys/options" or "passkeys/login")
            result = await PasskeyLogin(unit, tenant, request, ct);
        else if (request.Operation == "terms") result = await Terms(unit, tenant);
        else if (request.Operation == "invitations/accept") result = await AcceptInvitation(unit, tenant, request, ct);
        else if (request.Operation == "memberships/request") result = await RequestAdditionalMembership(unit, tenant, request, ct);
        else if (request.Operation is "pairings/start" or "pairings/complete") result = await Pairing(unit, tenant, request, ct);
        else if (request.Operation == "incidents/report") result = await ReportIncident(unit, tenant, request);
        else if (request.Operation.StartsWith("assisted/", StringComparison.Ordinal)) result = await Assisted(unit, tenant, request, ct);
        else if (request.Operation.StartsWith("mfa/", StringComparison.Ordinal))
            result = await Mfa(unit, tenant, request, ct);
        else if (request.Operation == "recovery/request")
            result = await RequestRecovery(unit, tenant, request, ct);
        else if (request.Operation == "recovery/complete")
            result = await CompleteRecovery(unit, tenant, request, ct);
        else result = await Authenticated(unit, tenant, request, ct);
        await Audit(unit, tenant, request.Operation, result.Allowed);
        await tx.CommitAsync(ct);
        return result with { SessionExpiresAtUtc = unit.SessionExpiresAtUtc, SessionIdleMinutes = unit.IdleMinutes };
    }

    private const int TenantIngressMaximum = 400;
    private const int PeerIngressMaximum = 80;
    private const int RoutePeerIngressMaximum = 40;

    // DB UTC epoch minute, independent of the API process clock and SQL time_zone.
    private static async Task<long> QuotaWindow(Unit u)
    {
        var row = await u.One("SELECT TIMESTAMPDIFF(SECOND,'1970-01-01 00:00:00',UTC_TIMESTAMP(6)) DIV 60 AS quota_window");
        if (row is null || Number(row, "quota_window") <= 0)
            throw new InvalidOperationException("Quota window unavailable.");
        return Number(row, "quota_window");
    }

    // Scope-serialized ingress. Preserve the peer -> tenant -> route charging
    // semantics until the tenant cap is reached. Once exhausted, no new peer
    // or route row may be allocated. No schema or privilege expansion.
    private async Task<bool> ReserveTenantIngress(byte[] tenant, OperationalIdentityRequest request, CancellationToken ct)
    {
        await using var db = new MySqlConnection(quotaDsn);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var u = new Unit(db, tx, ct);
        var window = await QuotaWindow(u);
        var aggregate = Digest("quota", "tenant");
        await u.Run("""
            INSERT INTO c05_identity_attempt_quota(tenant_id,bucket_hmac,window_utc,attempts)
            VALUES(@t,@b,@w,0)
            ON DUPLICATE KEY UPDATE attempts=attempts
            """, ("t", tenant), ("b", aggregate), ("w", window));
        var locked = await u.One("""
            SELECT attempts FROM c05_identity_attempt_quota
            WHERE tenant_id=@t AND bucket_hmac=@b AND window_utc=@w FOR UPDATE
            """, ("t", tenant), ("b", aggregate), ("w", window));
        if (locked is null || Number(locked, "attempts") is < 0 or > 1000)
            throw new InvalidOperationException("Invalid aggregate quota.");
        // A waiter crossing the DB minute must not reserve a stale window.
        if (await QuotaWindow(u) != window) return false;
        bool allowed;
        if (Number(locked, "attempts") >= TenantIngressMaximum)
        {
            // Preserve a saturating aggregate and one threshold signal only.
            // No attacker-controlled peer/route cardinality after exhaustion.
            await ReserveTenantBucket(u, tenant, "tenant", TenantIngressMaximum, window);
            allowed = false;
        }
        else
        {
            allowed = await ReserveTenantBucket(u, tenant, "peer:" + request.Peer, PeerIngressMaximum, window) &&
                await ReserveTenantBucket(u, tenant, "tenant", TenantIngressMaximum, window) &&
                await ReserveTenantBucket(u, tenant, "route:" + request.Operation + ":" + request.Peer, RoutePeerIngressMaximum, window);
        }
        if (await QuotaWindow(u) != window) return false;
        await tx.CommitAsync(ct);
        return allowed;
    }

    // Existing account/action quotas remain separately committed; their
    // callers and limits are unchanged. They use the same trusted DB clock.
    private async Task<bool> Reserve(byte[] tenant, string bucket, int maximum, CancellationToken ct)
    {
        await using var db = new MySqlConnection(quotaDsn);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var u = new Unit(db, tx, ct);
        var window = await QuotaWindow(u);
        var allowed = await ReserveTenantBucket(u, tenant, bucket, maximum, window);
        if (await QuotaWindow(u) != window) return false;
        await tx.CommitAsync(ct);
        return allowed;
    }

    private async Task<bool> ReserveTenantBucket(Unit u, byte[] tenant, string bucket, int maximum, long window)
    {
        var digest = Digest("quota", bucket);
        await u.Run("""
            INSERT INTO c05_identity_attempt_quota(tenant_id,bucket_hmac,window_utc,attempts)
            VALUES(@t,@b,@w,1)
            ON DUPLICATE KEY UPDATE attempts=LEAST(attempts+1,1000)
            """, ("t", tenant), ("b", digest), ("w", window));
        var row = await u.One("""
            SELECT attempts FROM c05_identity_attempt_quota
            WHERE tenant_id=@t AND bucket_hmac=@b AND window_utc=@w FOR UPDATE
            """, ("t", tenant), ("b", digest), ("w", window));
        if (row is null || Number(row, "attempts") is < 1 or > 1000)
            throw new InvalidOperationException("Invalid quota counter.");
        var attempts = Number(row, "attempts");
        if (attempts == maximum + 1)
        {
            var kind = bucket == "tenant" ? "TENANT" : bucket.StartsWith("peer:", StringComparison.Ordinal) ? "PEER" :
                bucket.StartsWith("route:", StringComparison.Ordinal) ? "ROUTE" : "ACCOUNT";
            // The locked counter serializes threshold detection. Suppress only
            // an existing exact signal, never arbitrary SQL/storage failures.
            await u.Run("""
                INSERT INTO c05_identity_abuse_signal(tenant_id,bucket_hmac,window_utc,signal_kind,created_at_utc)
                SELECT @t,@b,@w,@kind,UTC_TIMESTAMP(6)
                WHERE NOT EXISTS (
                    SELECT 1 FROM c05_identity_abuse_signal
                    WHERE tenant_id=@t AND bucket_hmac=@b AND window_utc=@w
                )
                """, ("t", tenant), ("b", digest), ("w", window), ("kind", kind));
        }
        return attempts <= maximum;
    }

    // Local SMTP delivery is durable and at-least-once. Proof consumption is
    // one-shot even if SMTP accepted a message before a dispatcher crash.
    public async Task DispatchOneAsync(int smtpPort, CancellationToken ct)
    {
        await using var db = new MySqlConnection(dsn);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var u = new Unit(db, tx, ct);
        var row = await u.One("SELECT * FROM c05_identity_sensitive_outbox WHERE delivered_at_utc IS NULL AND expires_at_utc>UTC_TIMESTAMP(6) LIMIT 1 FOR UPDATE SKIP LOCKED");
        if (row is null) return;
        var bytes = Unprotect(Bytes(row, "protected_payload"), "delivery:" + Hex(Bytes(row, "message_id")));
        try
        {
            var payload = JsonSerializer.Deserialize<DeliveryPayload>(bytes) ?? throw new InvalidOperationException("Invalid outbox.");
            var sink = new LoopbackOnlySmtpProofSink(smtpPort);
            if (payload.Purpose.StartsWith("NOTICE_", StringComparison.Ordinal))
                await sink.DeliverSecurityInTestOnlyAsync(payload.Mailbox, Convert.FromHexString(payload.Token), payload.Purpose, ct);
            else await sink.DeliverCapabilityInTestOnlyAsync(payload.Mailbox, Convert.FromHexString(payload.Token), payload.Purpose, ct);
            await u.Run("UPDATE c05_identity_sensitive_outbox SET delivered_at_utc=UTC_TIMESTAMP(6) WHERE message_id=@id", ("id", Bytes(row, "message_id")));
            await tx.CommitAsync(ct);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private byte[] Protect(byte[] plaintext, string purpose)
    {
        var result = new byte[28 + plaintext.Length];
        RandomNumberGenerator.Fill(result.AsSpan(0, 12));
        using var aes = new AesGcm(encryptionKey, 16);
        aes.Encrypt(result.AsSpan(0, 12), plaintext, result.AsSpan(28), result.AsSpan(12, 16), Encoding.UTF8.GetBytes("C05/operational/v1/" + purpose));
        return result;
    }
    private byte[] Unprotect(byte[] envelope, string purpose)
    {
        var result = new byte[envelope.Length - 28];
        using var aes = new AesGcm(encryptionKey, 16);
        aes.Decrypt(envelope.AsSpan(0, 12), envelope.AsSpan(28), envelope.AsSpan(12, 16), result, Encoding.UTF8.GetBytes("C05/operational/v1/" + purpose));
        return result;
    }
    private byte[] Digest(string purpose, string value) => HMACSHA256.HashData(tokenKey, Encoding.UTF8.GetBytes("C05/" + purpose + ":" + value));
    private byte[] LoginDigest(string mailbox) => HMACSHA256.HashData(loginKey, Encoding.UTF8.GetBytes(mailbox));
    private static string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static byte[] Id() => Guid.NewGuid().ToByteArray(true);
    private static byte[] GuidBytes(string value) => Guid.TryParse(value, out var id) && id != Guid.Empty ? id.ToByteArray(true) : throw new InvalidOperationException("Invalid identifier.");
    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes);
    private static string Field(OperationalIdentityRequest r, string name) => r.Fields.TryGetValue(name, out var value) && value.Length > 0 && value.Length <= (name is "response" or "pixels" ? 24000 : 512) ? value : throw new InvalidOperationException("Invalid request.");
    private static byte[] Bytes(Dictionary<string, object> row, string key) => (byte[])row[key];
    private static string Text(Dictionary<string, object> row, string key) => (string)row[key];
    private static long Number(Dictionary<string, object> row, string key) => Convert.ToInt64(row[key]);
    private static DateTimeOffset Utc(Dictionary<string, object> row, string key) => new(DateTime.SpecifyKind((DateTime)row[key], DateTimeKind.Utc));
    private static string Base32(byte[] bytes)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var result = new StringBuilder();
        int value = 0, bits = 0;
        foreach (var b in bytes)
        {
            value = (value << 8) | b; bits += 8;
            while (bits >= 5) { result.Append(alphabet[(value >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) result.Append(alphabet[(value << (5 - bits)) & 31]);
        return result.ToString();
    }
    // The URI is temporary enrollment material: never persist or log it.
    // A non-identifying stable label distinguishes multiple CRECISOL accounts
    // in free authenticators without exposing an email or tenant identifier.
    private static string TotpUri(byte[] actor, byte[] seed, string realm) =>
        "otpauth://totp/" + Uri.EscapeDataString("CRECISOL:" + realm + "-" + Hex(actor)[..8]) +
        "?secret=" + Base32(seed) + "&issuer=CRECISOL&algorithm=SHA1&digits=6&period=30";

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(tokenKey);
        CryptographicOperations.ZeroMemory(encryptionKey);
        CryptographicOperations.ZeroMemory(loginKey);
        CryptographicOperations.ZeroMemory(mailboxHmacKey);
        rectificationKeys?.Dispose();
        photoMinimizationKeys?.Dispose();
        photoRestrictionKeys?.Dispose();
        DisposeRootGovernanceKeys();
    }
    public override string ToString() => "MySqlOperationalIdentityFlow[redacted]";
    private sealed record ProofPayload(string Mailbox, string Binding);
    private sealed record DeliveryPayload(string Mailbox, string Token, string Purpose);

    private sealed class Unit(MySqlConnection db, MySqlTransaction tx, CancellationToken ct)
    {
        public byte[]? Actor { get; set; }
        public byte[]? Subject { get; set; }
        public bool VerifiedActor { get; set; }
        public Dictionary<string, object>? VerifiedHost { get; set; }
        public int? IdleMinutes { get; set; }
        public long? PolicyRevision { get; set; }
        public DateTimeOffset? SessionExpiresAtUtc { get; set; }
        public byte[]? PurposeHash { get; set; }
        public string DeviceLabel { get; set; } = "API";
        public byte[] PeerHash { get; set; } = [];
        public string SessionMethod { get; set; } = "LEGACY";
        private MySqlCommand Command(string sql, (string, object)[] parameters)
        {
            var command = new MySqlCommand(sql, db, tx);
            foreach (var (name, value) in parameters) command.Parameters.AddWithValue("@" + name, value);
            return command;
        }
        public Crecisol.Infrastructure.Authorization.MySqlC06DelegationLedger DelegationLedger() => new(db, tx);
        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyReviewLedger PrivacyReviewLedger() => new(db, tx);
        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyResolutionSources PrivacyResolutionSources() => new(db, tx);
        public Crecisol.Infrastructure.Authorization.MySqlC06IdentityMembershipAccessSource IdentityMembershipAccessSource()=>new(db,tx);
        public Crecisol.Infrastructure.Authorization.MySqlC06ProfileRectificationWriter RectificationWriter(Func<byte[],string,byte[]> protect,Func<byte[],string,byte[]> unprotect) => new(db,tx,protect,unprotect);
        public Crecisol.Infrastructure.Authorization.MySqlC06ProfileRectificationTerminal RectificationTerminal(Func<byte[],string,byte[]> protect,Func<byte[],string,byte[]> unprotect) => new(db,tx,protect,unprotect);
        public Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoMinimizationWriter PhotoMinimizationWriter()=>new(db,tx);
        public Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoMinimizationTerminal PhotoMinimizationTerminal()=>new(db,tx);
        public Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoRestrictionTerminal PhotoRestrictionTerminal()=>new(db,tx);
        public Task<Crecisol.Domain.Authorization.C06LockedProfilePhotoRestriction?> ReadPhotoRestrictionStateAsync(
            Crecisol.Domain.Authorization.C06PrivacyReviewScope scope,DateTimeOffset now)=>
            new Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoRestrictionState(db,tx).ReadLockedAsync(scope.Tenant,scope.Subject,now,ct);
        // The visible generated column is a schema capability, not mutable state.
        // SELECT * LIMIT 0 reads metadata only and requires all-column SELECT.
        // Never catch a database failure and interpret it as legacy schema.
        public async Task<bool> PhotoRestrictionGateInstalledAsync()
        {
            if(tx.IsolationLevel!=IsolationLevel.Serializable)
                throw new InvalidOperationException("Serializable photo restriction gate required.");
            await using var command=Command("SELECT * FROM c05_identity_scoped_profile LIMIT 0 FOR SHARE",[]);
            await using var reader=await command.ExecuteReaderAsync(ct);
            var names=Enumerable.Range(0,reader.FieldCount).Select(reader.GetName).ToHashSet(StringComparer.Ordinal);
            if(!new[]{"tenant_id","account_id","protected_profile","photo_state","photo_png","updated_at_utc"}.All(names.Contains))
                throw new InvalidOperationException("Photo profile schema unavailable.");
            return names.Contains("c06_photo_restriction_gate_version");
        }
        public Task<Crecisol.Domain.Authorization.C06LockedProfilePhotoRestriction?> ReadPhotoRestrictionStateAsync(
            Crecisol.Domain.Tenancy.TenantId tenant,Crecisol.Domain.Tenancy.TenantActorId subject,DateTimeOffset now)=>
            new Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoRestrictionState(db,tx).ReadLockedAsync(tenant,subject,now,ct);
        public Crecisol.Infrastructure.Authorization.MySqlC06OwnerAuthoritySources OwnerAuthoritySources() => new(db, tx);
        public Crecisol.Infrastructure.Authorization.MySqlC06SubordinateCeilingSources EffectiveCeilingSources() => new(db, tx);
        public async Task<int> Run(string sql, params (string, object)[] parameters)
        {
            await using var command = Command(sql, parameters);
            return await command.ExecuteNonQueryAsync(ct);
        }
        public async Task<List<Dictionary<string, object>>> All(string sql, params (string, object)[] parameters)
        {
            await using var command = Command(sql, parameters);
            await using var rows = await command.ExecuteReaderAsync(ct);
            var result = new List<Dictionary<string, object>>();
            while (await rows.ReadAsync(ct))
            {
                var row = new Dictionary<string, object>(StringComparer.Ordinal);
                for (int i = 0; i < rows.FieldCount; i++) row.Add(rows.GetName(i), rows.GetValue(i));
                result.Add(row);
            }
            return result;
        }
        public async Task<Dictionary<string, object>?> One(string sql, params (string, object)[] parameters)
        {
            var rows = await All(sql, parameters);
            return rows.Count == 1 ? rows[0] : null;
        }
    }
}
