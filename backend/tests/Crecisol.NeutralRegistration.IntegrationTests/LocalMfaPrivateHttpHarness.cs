using System.Net;
using System.Text.Json;
using Crecisol.Api.Contracts;
using Crecisol.Api.Modules.Identity;
using Crecisol.Application.Identity;
using Crecisol.Application.Tenancy;
using Crecisol.Domain.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Crecisol.NeutralRegistration.IntegrationTests;

/// <summary>
/// Only the disposable integration executable maps this route. The trusted
/// host fixtures are server-owned; no HTTP header can set tenant/revision.
/// The exact same application+MySQL authorization runs behind real Kestrel.
/// </summary>
internal sealed class LocalMfaPrivateHttpHarness : IAsyncDisposable
{
    private const string HostB = "b.crecisol.test";
    private const string HostA = "a.crecisol.test";
    private const string Route = "/api/v1/private/cases/";
    private readonly WebApplication app;
    private readonly HttpClient client;
    private readonly ReadMfaAuthorizedPrivateResource readForAmbiguous;
    private readonly VerifiedTenantHostHint trustedB;
    private readonly VerifiedTenantHostHint trustedA;

    private LocalMfaPrivateHttpHarness(
        WebApplication app, HttpClient client,
        ReadMfaAuthorizedPrivateResource reader,
        VerifiedTenantHostHint trustedB, VerifiedTenantHostHint trustedA)
    {
        this.app = app;
        this.client = client;
        readForAmbiguous = reader;
        this.trustedB = trustedB;
        this.trustedA = trustedA;
    }

    public static async Task<LocalMfaPrivateHttpHarness> StartAsync(
        ReadMfaAuthorizedPrivateResource reader,
        ResolveVerifiedTenantHost resolver,
        VerifiedTenantHostHint trustedB,
        VerifiedTenantHostHint trustedA,
        CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders(); // No sensitive bearer or resource logs.
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        // Compose the API endpoint with the exact backend interfaces that
        // a later operational composition root must supply. No fake DI.
        builder.Services.AddSingleton<ITrustedPrivateResourceHostCatalog>(
            new VerifiedPrivateResourceHostCatalog(resolver));
        builder.Services.AddSingleton(reader);
        builder.Services.AddTransient<PrivateResourceHttpRead>();
        var app = builder.Build();
        app.MapMfaVerifiedPrivateResourceRead();
        await app.StartAsync(cancellationToken);
        var url = app.Urls.Single(value =>
            value.StartsWith("http://127.0.0.1:", StringComparison.Ordinal));
        return new LocalMfaPrivateHttpHarness(
            app, new HttpClient { BaseAddress = new Uri(url) }, reader, trustedB, trustedA);
    }

    public async Task<bool> AllowedAsync(
        string bearer, VerifiedTenantHostHint host, TenantResourceId resource,
        CancellationToken cancellationToken)
    {
        using var response = await RequestAsync(
            bearer, HostFor(host), resource.Value.ToString("D"), null, null,
            cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK || !PrivateHeaders(response))
            return false;
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        return root.ValueKind == JsonValueKind.Object &&
            root.EnumerateObject().Count() == 1 &&
            root.TryGetProperty("externalKey", out var reference) &&
            reference.ValueKind == JsonValueKind.String &&
            reference.GetString() == "synthetic-b-owner-case" &&
            !body.Contains(bearer, StringComparison.Ordinal);
    }

    public async Task<bool> DeniedAsync(
        string? bearer, VerifiedTenantHostHint host, TenantResourceId resource,
        CancellationToken cancellationToken)
    {
        using var response = await RequestAsync(
            bearer, HostFor(host), resource.Value.ToString("D"), null, null,
            cancellationToken);
        return await IsNotFoundAsync(response, cancellationToken);
    }

    public async Task VerifyAdversarialAsync(
        string bearer, TenantResourceId own, TenantResourceId foreignOwner,
        TenantResourceId foreignBranch, TenantResourceId foreignTenant,
        TenantResourceId missing, string unissuedBearer,
        Action<bool, string> pass, CancellationToken ct)
    {
        pass(await AllowedAsync(bearer, trustedB, own, ct),
            "Real loopback HTTP GET + MySQL permits only owned B1 resource after MFA");
        pass(await DeniedAsync(bearer, trustedA, own, ct) &&
             await DeniedAsync(bearer, trustedB, foreignOwner, ct) &&
             await DeniedAsync(bearer, trustedB, foreignBranch, ct) &&
             await DeniedAsync(bearer, trustedB, foreignTenant, ct),
            "HTTP denies foreign tenant, actor owner, branch and resource identifiers");

        // Both selectors are independently established in the real SQL fixture:
        // the foreign row exists and the missing selector has no row in either tenant.
        // Same 404, zero bytes, no content type and the same private headers for both.
        pass(await DeniedAsync(bearer, trustedB, foreignTenant, ct) &&
             await DeniedAsync(bearer, trustedB, missing, ct),
            "C07-05 TEN-001 actual MFA/MySQL GET foreign and absent both 404 empty no-store");
        pass(await DeniedAsync(bearer, trustedA, foreignTenant, ct),
            "C07-05 TEN-001 actual MFA/MySQL GET matching foreign host still denies foreign token");
        pass(await DeniedAsync(unissuedBearer, trustedB, own, ct),
            "C07-05 TEN-001 actual MFA/MySQL GET canonical unissued bearer denies existing own resource");
        pass(await DeniedAsync(null, trustedB, own, ct) &&
             await DeniedAsync("cs5_" + new string('Z', 43), trustedB, own, ct),
            "HTTP denies absent or forged MFA-bound bearer without resource disclosure");

        foreach (var header in new[]
        {
            "X-Tenant-Id", "X-Actor-Id", "X-Branch-Id", "X-Role",
            "X-Action", "X-Forwarded-Host", "X-Forwarded-For",
            "X-Original-Host", "X-Real-IP", "Forwarded", "Cookie"
        })
        {
            using var response = await RequestAsync(
                bearer, HostB, own.Value.ToString("D"), header,
                header == "Cookie" ? "session=fake" : "a.crecisol.test", ct);
            pass(await IsNotFoundAsync(response, ct),
                "HTTP fails closed on untrusted header " + header);
        }

        using (var unknownHost = await RequestAsync(
            bearer, "unlisted.fixture.test", own.Value.ToString("D"),
            null, null, ct))
            pass(await IsNotFoundAsync(unknownHost, ct),
                "Unknown direct Host cannot select any tenant in the backend catalog");
        using (var query = await RequestAsync(
            bearer, HostB, own.Value.ToString("D") + "?tenant=A",
            null, null, ct))
            pass(await IsNotFoundAsync(query, ct),
                "Query tenant selector is rejected before the protected SQL read");
        using (var dottedHost = await RequestAsync(
            bearer, HostB + ".", own.Value.ToString("D"), null, null, ct))
            pass(await IsNotFoundAsync(dottedHost, ct),
                "Noncanonical trailing-dot Host is refused by central host parser");
        using (var badId = await RequestAsync(
            bearer, HostB, "not-a-uuid", null, null, ct))
            pass(await IsNotFoundAsync(badId, ct),
                "Malformed opaque resource selector is denied");
        using (var duplicateBearer = await RequestAsync(
            bearer, HostB, own.Value.ToString("D"), "Authorization",
            "Bearer " + bearer + ", Bearer " + bearer, ct))
            pass(await IsNotFoundAsync(duplicateBearer, ct),
                "Ambiguous Authorization header cannot bypass bearer parser");

        await using (var ambiguous = await StartAsync(
            reader: readForAmbiguous,
            resolver: new ResolveVerifiedTenantHost(
                new DuplicateTestHostCatalog(trustedB), new SystemUtcClock()),
            trustedB: trustedB, trustedA: trustedA, cancellationToken: ct))
            pass(await ambiguous.DeniedAsync(bearer, trustedB, own, ct),
                "Ambiguous duplicate backend catalog bindings always deny private HTTP");
    }

    private async Task<HttpResponseMessage> RequestAsync(
        string? bearer, string host, string routeId,
        string? forgedHeader, string? forgedValue, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Route + routeId);
        request.Headers.Host = host;
        if (bearer is not null)
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearer);
        if (forgedHeader is not null && forgedValue is not null)
        {
            request.Headers.Remove(forgedHeader);
            request.Headers.TryAddWithoutValidation(forgedHeader, forgedValue);
        }
        return await client.SendAsync(request, ct);
    }

    private static async Task<bool> IsNotFoundAsync(
        HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsByteArrayAsync(ct);
        return response.StatusCode == HttpStatusCode.NotFound &&
            body.Length == 0 && response.Content.Headers.ContentType is null &&
            PrivateHeaders(response);
    }

    private static bool ExactHeader(HttpResponseMessage response, string name, string value) =>
        response.Headers.TryGetValues(name, out var values) &&
        values.SequenceEqual(new[] { value }, StringComparer.Ordinal);

    private static bool PrivateHeaders(HttpResponseMessage response) =>
        ExactHeader(response, "Cache-Control", "no-store") &&
        ExactHeader(response, "Pragma", "no-cache") &&
        ExactHeader(response, "Referrer-Policy", "no-referrer") &&
        ExactHeader(response, "X-Content-Type-Options", "nosniff");

    private string HostFor(VerifiedTenantHostHint hint) =>
        hint.Equals(trustedB) ? HostB :
        hint.Equals(trustedA) ? HostA : "unlisted.fixture.test";

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
    }


    private sealed class DuplicateTestHostCatalog(VerifiedTenantHostHint tenantB)
        : ITrustedVerifiedHostCatalog
    {
        public Task<IReadOnlyList<VerifiedTenantHostBinding>?> FindExactBindingsAsync(
            CanonicalTenantHost host, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (host.Value != HostB)
                return Task.FromResult<IReadOnlyList<VerifiedTenantHostBinding>?>(
                    Array.Empty<VerifiedTenantHostBinding>());
            var now = DateTimeOffset.UtcNow;
            var binding = VerifiedTenantHostBinding.RestoreFromTrustedCatalog(
                tenantB.TenantId, host, tenantB.AddressMode,
                HostVerificationState.Verified, tenantB.Revision,
                now.AddMinutes(-3), now.AddMinutes(-3), now.AddHours(1));
            // Even two identical bindings for the same tenant are ambiguous.
            return Task.FromResult<IReadOnlyList<VerifiedTenantHostBinding>?>(
                new[] { binding, binding });
        }
    }
}
