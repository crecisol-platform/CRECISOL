using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Crecisol.Api.Modules.Identity;
using Crecisol.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Crecisol.C06Delegation.FlowTests;

// Actual Kestrel loopback socket and production identity endpoint mapping,
// using the real MySQL flow of this disposable test. Not a mock of MFA/DB.
// The rest of Program.cs ingress middleware is exercised by historical E2E,
// not by this focused fixture; no outbox delivery or external service starts.
internal sealed class DelegationWireFixture : IAsyncDisposable
{
    private readonly WebApplication app;
    private readonly HttpClient client;
    private readonly byte[] tokenKey;
    private static readonly string[] EnvNames = ["CRECISOL_C05_KEY_VERSION","CRECISOL_C05_TOKEN_HMAC_KEY",
        "CRECISOL_C05_FACTOR_ENCRYPTION_KEY","CRECISOL_C05_LOGIN_LOOKUP_HMAC_KEY","CRECISOL_C05_MAILBOX_HMAC_KEY"];
    private DelegationWireFixture(WebApplication app,HttpClient client,byte[] key)
    {this.app=app;this.client=client;tokenKey=key.ToArray();}
    // Independent fixed inventory derived from the approved historical catalog
    // plus separately reviewed local overlays. Do not derive from mapped routes.
    private static readonly string[] BaselineRoutes =
    [
        "/api/v1/identity/assisted/complete",
        "/api/v1/identity/assisted/handoff-complete",
        "/api/v1/identity/assisted/request",
        "/api/v1/identity/browser/restore",
        "/api/v1/identity/factor/recover-passkey",
        "/api/v1/identity/factor/replace",
        "/api/v1/identity/incidents/report",
        "/api/v1/identity/invitations/accept",
        "/api/v1/identity/invitations/issue",
        "/api/v1/identity/login",
        "/api/v1/identity/logout",
        "/api/v1/identity/mailbox/complete",
        "/api/v1/identity/mailbox/request",
        "/api/v1/identity/memberships/decide",
        "/api/v1/identity/memberships/pending",
        "/api/v1/identity/memberships/request",
        "/api/v1/identity/mfa/enroll",
        "/api/v1/identity/mfa/verify",
        "/api/v1/identity/pairings/approve",
        "/api/v1/identity/pairings/complete",
        "/api/v1/identity/pairings/start",
        "/api/v1/identity/passkeys",
        "/api/v1/identity/passkeys/login",
        "/api/v1/identity/passkeys/options",
        "/api/v1/identity/passkeys/register",
        "/api/v1/identity/passkeys/register-options",
        "/api/v1/identity/passkeys/revoke",
        "/api/v1/identity/password/change",
        "/api/v1/identity/private/read",
        "/api/v1/identity/profile/photo",
        "/api/v1/identity/profile/photo-remove",
        "/api/v1/identity/profile/photo-upload",
        "/api/v1/identity/profile/read",
        "/api/v1/identity/profile/save",
        "/api/v1/identity/recovery/complete",
        "/api/v1/identity/recovery/request",
        "/api/v1/identity/security/events",
        "/api/v1/identity/sessions",
        "/api/v1/identity/sessions/keepalive",
        "/api/v1/identity/sessions/revoke",
        "/api/v1/identity/sessions/revoke-all",
        "/api/v1/identity/sessions/rotate",
        "/api/v1/identity/terms",
        "/api/v1/identity/terms/accept",
        "/api/v1/platform-identity/abuse-summary",
        "/api/v1/platform-identity/case",
        "/api/v1/platform-identity/cases/find",
        "/api/v1/platform-identity/factor/confirm",
        "/api/v1/platform-identity/factor/replace",
        "/api/v1/platform-identity/incidents/report",
        "/api/v1/platform-identity/login",
        "/api/v1/platform-identity/logout",
        "/api/v1/platform-identity/mailbox/complete",
        "/api/v1/platform-identity/mailbox/request",
        "/api/v1/platform-identity/mfa",
        "/api/v1/platform-identity/operator-recovery/complete",
        "/api/v1/platform-identity/operator-recovery/enroll",
        "/api/v1/platform-identity/operator-recovery/request",
        "/api/v1/platform-identity/password/change",
        "/api/v1/platform-identity/profile/photo",
        "/api/v1/platform-identity/profile/photo-remove",
        "/api/v1/platform-identity/profile/photo-upload",
        "/api/v1/platform-identity/profile/read",
        "/api/v1/platform-identity/profile/save",
        "/api/v1/platform-identity/release-share",
        "/api/v1/platform-identity/restore",
        "/api/v1/platform-identity/review",
        "/api/v1/platform-identity/session",
        "/api/v1/platform-identity/session-policy",
        "/api/v1/platform-identity/session-policy/update",
        "/api/v1/platform-identity/sessions",
        "/api/v1/platform-identity/sessions/keepalive",
        "/api/v1/platform-identity/sessions/revoke",
        "/api/v1/platform-identity/sessions/revoke-all",
        "/api/v1/platform-identity/sessions/rotate"
    ];
    private static readonly string[] ExceptionRoutes =
    [
        "/api/v1/platform-identity/breakglass/approve",
        "/api/v1/platform-identity/breakglass/close",
        "/api/v1/platform-identity/breakglass/open",
        "/api/v1/platform-identity/breakglass/read"
    ];
    private static readonly string[] DelegationRoutes =
    [
        "/api/v1/identity/delegation/catalog",
        "/api/v1/identity/delegation/confirm",
        "/api/v1/identity/delegation/inspect",
        "/api/v1/identity/delegation/prepare",
        "/api/v1/identity/delegation/read"
    ];
    private static readonly string[] IntakeRoutes =
    [
        "/api/v1/identity/privacy/requests/confirm",
        "/api/v1/identity/privacy/requests/list",
        "/api/v1/identity/privacy/requests/prepare"
    ];
    private static readonly string[] ReviewRoutes =
    [
        "/api/v1/identity/privacy/review/catalog",
        "/api/v1/identity/privacy/review/confirm",
        "/api/v1/identity/privacy/review/inspect",
        "/api/v1/identity/privacy/review/prepare"
    ];
    private static readonly string[] NoticeRoutes =
    [
        "/api/v1/identity/privacy/notice/read"
    ];
    private static readonly string[] NoticeWriteRoutes =
    [
        "/api/v1/identity/privacy/notice/catalog",
        "/api/v1/identity/privacy/notice/inspect",
        "/api/v1/identity/privacy/notice/prepare",
        "/api/v1/identity/privacy/notice/confirm"
    ];
    private static readonly string[] ProfileResolverRoutes =
    [
        "/api/v1/identity/privacy/profile-access/catalog",
        "/api/v1/identity/privacy/profile-access/inspect",
        "/api/v1/identity/privacy/profile-access/prepare",
        "/api/v1/identity/privacy/profile-access/confirm"
    ];
    private static readonly string[] RectificationResolverRoutes =
    [
        "/api/v1/identity/privacy/profile-rectification/catalog",
        "/api/v1/identity/privacy/profile-rectification/inspect",
        "/api/v1/identity/privacy/profile-rectification/prepare",
        "/api/v1/identity/privacy/profile-rectification/confirm"
    ];
    private static readonly string[] RectificationReceiptRoutes =
    [
        "/api/v1/identity/privacy/profile-rectification/read"
    ];
    private static readonly string[] PhotoMinimizationResolverRoutes =
    [
        "/api/v1/identity/privacy/profile-photo-minimization/catalog",
        "/api/v1/identity/privacy/profile-photo-minimization/inspect",
        "/api/v1/identity/privacy/profile-photo-minimization/prepare",
        "/api/v1/identity/privacy/profile-photo-minimization/confirm"
    ];
    private static readonly string[] PhotoMinimizationReceiptRoutes =
    [
        "/api/v1/identity/privacy/profile-photo-minimization/read"
    ];
    private static readonly string[] PhotoRestrictionResolverRoutes =
    [
        "/api/v1/identity/privacy/profile-photo-restriction/catalog",
        "/api/v1/identity/privacy/profile-photo-restriction/inspect",
        "/api/v1/identity/privacy/profile-photo-restriction/prepare",
        "/api/v1/identity/privacy/profile-photo-restriction/confirm"
    ];
    private static readonly string[] PhotoRestrictionReceiptRoutes =
    [
        "/api/v1/identity/privacy/profile-photo-restriction/read"
    ];
    private static readonly string[] IdentityMembershipResolverRoutes =
    [
        "/api/v1/identity/privacy/identity-membership-access/catalog",
        "/api/v1/identity/privacy/identity-membership-access/inspect",
        "/api/v1/identity/privacy/identity-membership-access/prepare",
        "/api/v1/identity/privacy/identity-membership-access/confirm"
    ];
    private static readonly string[] IdentityMembershipReadRoutes =
    [
        "/api/v1/identity/privacy/identity-membership-access/read"
    ];
    private static readonly string[] ProfileAccessRoutes =
    [
        "/api/v1/identity/privacy/profile-access/read"
    ];
    private static readonly string[] OwnerRoleRoutes =
    [
        "/api/v1/identity/owner/roles/catalog",
        "/api/v1/identity/owner/roles/prepare",
        "/api/v1/identity/owner/roles/confirm"
    ];
    private static readonly string[] OwnerCeilingRoutes =
    [
        "/api/v1/identity/owner/ceilings/catalog",
        "/api/v1/identity/owner/ceilings/prepare",
        "/api/v1/identity/owner/ceilings/confirm"
    ];
    private static void VerifyRouteInventory(WebApplication app)
    {
        var expected = new HashSet<string>(BaselineRoutes,StringComparer.Ordinal);
        void Include(string flag,string[] routes)
        {
            if(Environment.GetEnvironmentVariable(flag)=="true")
                foreach(var route in routes)
                    if(!expected.Add(route))throw new InvalidOperationException("Expected route collision.");
        }
        Include("CRECISOL_C06_BREAKGLASS_ENABLED",ExceptionRoutes);
        Include("CRECISOL_C06_DELEGATION_LAB_ENABLED",DelegationRoutes);
        Include("CRECISOL_C06_PRIVACY_REQUESTS_LAB_ENABLED",IntakeRoutes);
        Include("CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED",ReviewRoutes);
        if(Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED")=="true")
        {
            Include("CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED",NoticeRoutes);
            Include("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED",NoticeWriteRoutes);
            if(Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_RECTIFICATION_LAB_ENABLED")=="true")
            {
                Include("CRECISOL_C06_PRIVACY_RECTIFICATION_RESOLVER_HTTP_LAB_ENABLED",RectificationResolverRoutes);
                Include("CRECISOL_C06_PRIVACY_RECTIFICATION_RECEIPT_HTTP_LAB_ENABLED",RectificationReceiptRoutes);
            }
            if(Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_PHOTO_MINIMIZATION_LAB_ENABLED")=="true")
            {
                Include("CRECISOL_C06_PRIVACY_PHOTO_MINIMIZATION_RESOLVER_HTTP_LAB_ENABLED",PhotoMinimizationResolverRoutes);
                Include("CRECISOL_C06_PRIVACY_PHOTO_MINIMIZATION_RECEIPT_HTTP_LAB_ENABLED",PhotoMinimizationReceiptRoutes);
            }
            if(Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_PHOTO_RESTRICTION_LAB_ENABLED")=="true")
                Include("CRECISOL_C06_PRIVACY_PHOTO_RESTRICTION_RESOLVER_HTTP_LAB_ENABLED",PhotoRestrictionResolverRoutes);
            Include("CRECISOL_C06_PRIVACY_PHOTO_RESTRICTION_RECEIPT_HTTP_LAB_ENABLED",PhotoRestrictionReceiptRoutes);
            if(Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_ACCESS_LAB_ENABLED")=="true")
            {
                Include("CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_RESOLVER_HTTP_LAB_ENABLED",IdentityMembershipResolverRoutes);
                Include("CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_READ_HTTP_LAB_ENABLED",IdentityMembershipReadRoutes);
            }
            if(Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED")=="true")
            {
                Include("CRECISOL_C06_PRIVACY_PROFILE_ACCESS_HTTP_LAB_ENABLED",ProfileAccessRoutes);
                Include("CRECISOL_C06_PRIVACY_PROFILE_RESOLVER_HTTP_LAB_ENABLED",ProfileResolverRoutes);
            }
        }
        if(Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED")=="true")
        {
            Include("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED",OwnerRoleRoutes);
            Include("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED",OwnerCeilingRoutes);
        }
        var actual=new HashSet<string>(StringComparer.Ordinal);
        foreach(var endpoint in ((IEndpointRouteBuilder)app).DataSources.SelectMany(source=>source.Endpoints))
        {
            if(endpoint is not RouteEndpoint route || route.RoutePattern.RawText is not { } path ||
                route.Metadata.GetMetadata<HttpMethodMetadata>() is not { } methods ||
                !methods.HttpMethods.SequenceEqual(new[]{"POST"},StringComparer.Ordinal) ||
                !actual.Add(path))
                throw new InvalidOperationException("Unexpected local identity route shape or duplicate.");
        }
        if(!actual.SetEquals(expected))
            throw new InvalidOperationException("Mapped local identity inventory differs from reviewed catalogs.");
        Console.WriteLine($"PASS C06-11 exact local Kestrel POST inventory routes={actual.Count}; no unknown or general normative routes.");
    }
    internal static async Task<DelegationWireFixture> Start(string dsn,IOperationalIdentityFlow flow,
        byte[] tokenKey,byte[] enc,byte[] login,byte[] mailbox)
    {
        var values=new[]{"1",Convert.ToHexString(tokenKey),Convert.ToHexString(enc),Convert.ToHexString(login),Convert.ToHexString(mailbox)};
        for(int i=0;i<EnvNames.Length;i++)Environment.SetEnvironmentVariable(EnvNames[i],values[i]);
        WebApplication? app=null;
        try
        {
            var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=[],EnvironmentName="Production"});
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddLocalOperationalIdentity(dsn);
            var outbox=builder.Services.Single(d=>d.ImplementationType?.FullName=="Crecisol.Api.Modules.Identity.LocalSensitiveProofDelivery");
            builder.Services.Remove(outbox);
            builder.Services.AddSingleton<IOperationalIdentityFlow>(flow);
            app=builder.Build();
            app.MapLocalOperationalIdentity();
            await app.StartAsync();
            VerifyRouteInventory(app);
            var address=new Uri(app.Urls.Single());
            if(address.Host!="127.0.0.1" || address.Port==0)
                throw new InvalidOperationException("Wire fixture not isolated.");
            var client=new HttpClient(new HttpClientHandler{UseCookies=false,UseProxy=false,AllowAutoRedirect=false})
            {BaseAddress=address,Timeout=TimeSpan.FromSeconds(15)};
            return new(app,client,tokenKey);
        }
        catch
        {
            if(app is not null)await app.DisposeAsync();
            foreach(var name in EnvNames)Environment.SetEnvironmentVariable(name,null);
            throw;
        }
    }
    internal async Task<HttpResponseMessage> Send(string op,IReadOnlyDictionary<string,string> fields,
        string? bearer=null,string host="delegation-a.example.test",string? raw=null,
        string? extraHeader=null,string? origin=null,bool browser=false,bool csrf=true)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,"/api/v1/identity/"+op);
        request.Content=new StringContent(raw??JsonSerializer.Serialize(fields),Encoding.UTF8,"application/json");
        // The existing contract requires application/json exactly, not charset.
        request.Content.Headers.ContentType=new MediaTypeHeaderValue("application/json");
        request.Headers.Host=host;
        if(browser)
        {
            request.Headers.TryAddWithoutValidation("X-Crecisol-Browser","1");
            request.Headers.TryAddWithoutValidation("Origin",origin??"http://localhost:4200");
            if(bearer is not null)
            {
                request.Headers.TryAddWithoutValidation("Cookie","__Host-crecisol-c05="+bearer);
                if(csrf)request.Headers.TryAddWithoutValidation("X-Crecisol-CSRF",Convert.ToHexString(
                    HMACSHA256.HashData(tokenKey,Encoding.ASCII.GetBytes("C05/browser/csrf:__Host-crecisol-c05:"+bearer))));
            }
        }
        else
        {
            if(bearer is not null)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
            if(origin is not null)request.Headers.TryAddWithoutValidation("Origin",origin);
        }
        if(extraHeader is not null)request.Headers.TryAddWithoutValidation(extraHeader,"untrusted");
        return await client.SendAsync(request);
    }
    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        try {await app.StopAsync();await app.DisposeAsync();}
        finally
        {
            CryptographicOperations.ZeroMemory(tokenKey);
            foreach(var name in EnvNames)Environment.SetEnvironmentVariable(name,null);
        }
    }
}
