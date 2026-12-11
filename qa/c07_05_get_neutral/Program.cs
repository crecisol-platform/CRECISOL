using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Crecisol.Api.Contracts;
using Crecisol.Api.Modules.Identity;
using Crecisol.Application.Identity;
using Crecisol.Application.Tenancy;
using Crecisol.CredentialSecurity;
using Crecisol.Domain.Tenancy;

// Actual Kestrel, production route module and response mapper, with a closed
// synthetic store. This is NOT real DB authorization or product registration.
const string hostA = "a.crecisol.test";
const string hostB = "b.crecisol.test";
const string reference = "synthetic-own-case";
var tenantA = TenantId.From(Guid.NewGuid());
var tenantB = TenantId.From(Guid.NewGuid());
var own = TenantResourceId.From(Guid.NewGuid());
var foreign = TenantResourceId.From(Guid.NewGuid());
var missing = TenantResourceId.From(Guid.NewGuid());
var unavailable = TenantResourceId.From(Guid.NewGuid());
var required = TenantRequiredAction.FromServerPolicy("cases.read");
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
var ct = deadline.Token;
var key = RandomNumberGenerator.GetBytes(32);
using var protector = new OpaqueSessionTokenProtector(key);
CryptographicOperations.ZeroMemory(key);
var bearer = protector.GenerateFresh().RevealForTrustedTransport();
var otherBearer = protector.GenerateFresh().RevealForTrustedTransport();
var store = new FixtureStore(tenantA, tenantB, own, foreign, unavailable, required, reference);
var resolver = new ResolveVerifiedTenantHost(new FixtureCatalog(tenantA, tenantB), new FixtureClock());
var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Services.AddSingleton<ITrustedPrivateResourceHostCatalog>(new VerifiedPrivateResourceHostCatalog(resolver));
builder.Services.AddSingleton(new ReadMfaAuthorizedPrivateResource(protector, store, required));
builder.Services.AddTransient<PrivateResourceHttpRead>();
await using var app = builder.Build();
app.MapMfaVerifiedPrivateResourceRead();
await app.StartAsync(ct);
try
{
    var address = new Uri(app.Urls.Single());
    Need(address.Host == "127.0.0.1" && address.Port > 0, "isolated loopback required");
    using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false })
    {
        BaseAddress = address,
        Timeout = TimeSpan.FromSeconds(10)
    };
    int positive = 0, negative = 0;
    async Task<Receipt> Read(string path, string host, string? token,
        string? header = null, string? value = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = host;
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (header is not null) Need(request.Headers.TryAddWithoutValidation(header, value), "fixture header");
        using var response = await client.SendAsync(request, ct);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        string Header(string name) => response.Headers.TryGetValues(name, out var values)
            ? string.Join(",", values) : "";
        var receipt = new Receipt((int)response.StatusCode, bytes, Header("Cache-Control"),
            Header("Pragma"), Header("Referrer-Policy"), Header("X-Content-Type-Options"),
            response.Content.Headers.ContentType?.ToString());
        Need(receipt.Cache == "no-store" && receipt.Pragma == "no-cache" &&
            receipt.Referrer == "no-referrer" && receipt.NoSniff == "nosniff", "private headers");
        return receipt;
    }
    string PathFor(TenantResourceId id) => "/api/v1/private/cases/" + id.Value.ToString("D");
    var allowed = await Read(PathFor(own), hostA, bearer);
    Need(allowed.Status == 200 && store.Calls == 1, "positive exact route");
    using (var json = JsonDocument.Parse(allowed.Body))
    {
        var obj = json.RootElement;
        Need(obj.ValueKind == JsonValueKind.Object && obj.EnumerateObject().Count() == 1 &&
            obj.GetProperty("externalKey").GetString() == reference, "exact positive projection");
    }
    positive++;
    // Independent positive control proves the foreign selector is populated in
    // the synthetic store, rather than merely another nonexistent identifier.
    var otherAllowed = await Read(PathFor(foreign), hostB, otherBearer);
    Need(otherAllowed.Status == 200 && store.Calls == 2, "foreign fixture exists");
    using (var otherJson = JsonDocument.Parse(otherAllowed.Body))
        Need(otherJson.RootElement.EnumerateObject().Count() == 1 &&
            otherJson.RootElement.GetProperty("externalKey").GetString() == "synthetic-other-case",
            "other tenant exact projection");
    positive++;
    Receipt? deniedBaseline = null;
    async Task Deny(string label, string path, string host, string? token, bool reachesStore,
        string? header = null, string? value = null)
    {
        var before = store.Calls;
        var receipt = await Read(path, host, token, header, value);
        Need(receipt.Status == 404 && receipt.Body.Length == 0 && receipt.ContentType is null,
            "exact empty denial: " + label);
        Need(store.Calls == before + (reachesStore ? 1 : 0), "store boundary: " + label);
        if (deniedBaseline is null) deniedBaseline = receipt;
        else Need(deniedBaseline.SamePublicShape(receipt), "denial shape differs: " + label);
        negative++;
        Console.WriteLine("PASS C07-05 GET " + label + " 404 empty no-store");
    }
    // Foreign is a known fixture selector; missing has no record. Both must
    // produce exactly the same externally observable response shape.
    await Deny("foreign-tenant-resource", PathFor(foreign), hostA, bearer, true);
    await Deny("absent-resource", PathFor(missing), hostA, bearer, true);
    await Deny("wrong-host-tenant", PathFor(own), hostB, bearer, true);
    await Deny("missing-bearer", PathFor(own), hostA, null, false);
    await Deny("invalid-bearer", PathFor(own), hostA, "invalid-but-long-enough", false);
    await Deny("unknown-host", PathFor(own), "unknown.crecisol.test", bearer, false);
    await Deny("invalid-selector", "/api/v1/private/cases/not-a-uuid", hostA, bearer, false);
    await Deny("client-tenant-query", PathFor(own) + "?tenant=B", hostA, bearer, false);
    await Deny("client-tenant-header", PathFor(own), hostA, bearer, false, "X-Tenant-Id", "B");
    await Deny("forwarded-host", PathFor(own), hostA, bearer, false, "Forwarded", "host=b.crecisol.test");
    await Deny("cookie", PathFor(own), hostA, bearer, false, "Cookie", "session=synthetic");
    var failureBefore = store.Calls;
    var failure = await Read(PathFor(unavailable), hostA, bearer);
    Need(failure.Status == 503 && failure.Body.Length == 0 && failure.ContentType is null &&
        store.Calls == failureBefore + 1, "neutral failure without detail");
    negative++;
    Console.WriteLine("PASS C07-05 GET unavailable-store 503 empty no-store");
    var recovered = await Read(PathFor(own), hostA, bearer);
    Need(recovered.Status == 200 && recovered.Body.SequenceEqual(allowed.Body), "positive unaffected after denial");
    positive++;
    Need(positive == 3 && negative == 12 && store.Calls == 7 &&
        store.ForeignDenials == 2 && store.MissingDenials == 1, "complete exact scenario counts");
    Console.WriteLine("PASS C07-05 TEN-001 transport: 3 positive, 12 negative, empty 404/503 bodies, identical denial shape, exact store calls; real Kestrel synthetic store only");
}
finally { await app.StopAsync(CancellationToken.None); }

static void Need(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException("C07-05 GET NO-GO: " + message);
}

sealed record Receipt(int Status, byte[] Body, string Cache, string Pragma,
    string Referrer, string NoSniff, string? ContentType)
{
    public bool SamePublicShape(Receipt other) => Status == other.Status &&
        Body.SequenceEqual(other.Body) && Cache == other.Cache && Pragma == other.Pragma &&
        Referrer == other.Referrer && NoSniff == other.NoSniff && ContentType == other.ContentType;
}

sealed class FixtureClock : ITrustedHostUtcClock
{
    public DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow;
}

sealed class FixtureCatalog(TenantId a, TenantId b) : ITrustedVerifiedHostCatalog
{
    public Task<IReadOnlyList<VerifiedTenantHostBinding>?> FindExactBindingsAsync(
        CanonicalTenantHost host, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TenantId? tenant = host.Value switch { "a.crecisol.test" => a, "b.crecisol.test" => b, _ => null };
        var now = DateTimeOffset.UtcNow;
        IReadOnlyList<VerifiedTenantHostBinding> result = tenant is null
            ? Array.Empty<VerifiedTenantHostBinding>()
            : new[] { VerifiedTenantHostBinding.RestoreFromTrustedCatalog(tenant, host,
                TenantAddressMode.Subdomain, HostVerificationState.Verified, 1,
                now.AddMinutes(-3), now.AddMinutes(-3), now.AddHours(1)) };
        return Task.FromResult<IReadOnlyList<VerifiedTenantHostBinding>?>(result);
    }
}

sealed class FixtureStore(TenantId a, TenantId b, TenantResourceId own, TenantResourceId foreign,
    TenantResourceId unavailable,
    TenantRequiredAction action, string reference) : ITrustedMfaScopedPrivateResourceStore
{
    private int calls;
    private int foreignDenials, missingDenials;
    public int Calls => Volatile.Read(ref calls);
    public int ForeignDenials => Volatile.Read(ref foreignDenials);
    public int MissingDenials => Volatile.Read(ref missingDenials);
    public Task<AuthorizedPrivateResourceReference?> ReadAtomicallyAsync(TenantId backendVerifiedTenant,
        long backendVerifiedHostRevision, SessionTokenDigest verifiedTokenDigest,
        TenantResourceId untrustedResourceSelector, TenantRequiredAction backendOwnedAction,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref calls);
        if (backendVerifiedHostRevision != 1 || !Equals(action, backendOwnedAction))
            throw new InvalidOperationException("Unexpected server-owned fixture context.");
        if (untrustedResourceSelector == unavailable) throw new InvalidOperationException("synthetic internal detail");
        if (untrustedResourceSelector == own || untrustedResourceSelector == foreign)
        {
            var owningTenant = untrustedResourceSelector == own ? a : b;
            if (backendVerifiedTenant != owningTenant)
            {
                Interlocked.Increment(ref foreignDenials);
                return Task.FromResult<AuthorizedPrivateResourceReference?>(null);
            }
            return Task.FromResult<AuthorizedPrivateResourceReference?>(
                AuthorizedPrivateResourceReference.FromTrustedAtomicRead(
                    untrustedResourceSelector == own ? reference : "synthetic-other-case"));
        }
        Interlocked.Increment(ref missingDenials);
        return Task.FromResult<AuthorizedPrivateResourceReference?>(null);
    }
}
