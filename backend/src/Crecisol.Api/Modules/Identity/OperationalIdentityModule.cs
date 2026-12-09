using System.Text.Json;
using System.Security.Cryptography;
using Crecisol.Api.Configuration;
using Crecisol.Api.Contracts;
using Crecisol.Application.Identity;
using Crecisol.CredentialSecurity;
using Crecisol.Infrastructure.Identity;

namespace Crecisol.Api.Modules.Identity;

public static class OperationalIdentityModule
{
    private static readonly System.Text.UTF8Encoding StrictRequestUtf8 = new(false, true);
    private static readonly IReadOnlyDictionary<string, string[]> Operations = new Dictionary<string, string[]>
    {
        ["login"] = ["mailbox", "password"],
        ["mfa/enroll"] = ["challenge"],
        ["mfa/verify"] = ["challenge", "code"],
        ["sessions"] = [], ["sessions/keepalive"] = [], ["sessions/rotate"] = [], ["logout"] = [],
        ["sessions/revoke"] = ["sessionId"],
        ["recovery/request"] = ["mailbox"],
        ["recovery/complete"] = ["token", "code", "newPassword"],
        ["password/change"] = ["currentPassword", "newPassword", "code"],
        ["factor/replace"] = ["currentPassword", "code"],
        ["mailbox/request"] = ["mailbox", "code"],
        ["mailbox/complete"] = ["token", "code"],
        ["memberships/pending"] = ["cursor"],
        ["memberships/decide"] = ["membershipId", "decision", "reason", "code"],
        ["memberships/request"] = ["mailbox", "password", "code", "proofId", "proofCode", "version", "hash", "accepted"],
        ["private/read"] = ["branchId", "resourceId"]
        , ["passkeys/options"] = [], ["passkeys/login"] = ["challenge", "response"],
        ["passkeys/register-options"] = ["code"],
        ["passkeys/register"] = ["challenge", "response"],
        ["passkeys"] = [], ["passkeys/revoke"] = ["factorId", "code"],
        ["terms"] = [], ["terms/accept"] = ["version", "hash", "accepted"],
        ["invitations/issue"] = ["mailbox", "code"],
        ["invitations/accept"] = ["mailbox", "password", "code", "token", "version", "hash", "accepted"],
        ["browser/restore"] = [], ["sessions/revoke-all"] = ["code"],
        ["pairings/start"] = ["publicKey", "signature"],
        ["pairings/approve"] = ["token", "fingerprint", "confirmed", "code"],
        ["pairings/complete"] = ["token", "signature"],
        ["incidents/report"] = ["token"], ["security/events"] = [],
        ["platform/login"] = ["mailbox", "password"], ["platform/mfa"] = ["challenge", "code"],
        ["platform/session"] = [], ["platform/restore"] = [], ["platform/logout"] = [],
        ["platform/sessions"] = [], ["platform/sessions/keepalive"] = [], ["platform/sessions/rotate"] = [],
        ["platform/session-policy"] = [], ["platform/session-policy/update"] = ["minutes", "expectedRevision", "code"],
        ["platform/sessions/revoke"] = ["sessionId"], ["platform/sessions/revoke-all"] = ["code"],
        ["platform/case"] = ["caseId"],
        ["platform/cases/find"] = ["mailbox", "realm", "reason", "code"],
        ["platform/abuse-summary"] = [],
        ["platform/profile/read"] = [], ["platform/profile/save"] = ["displayName", "language", "timeZone"],
        ["platform/profile/photo"] = [], ["platform/profile/photo-upload"] = ["pixels"], ["platform/profile/photo-remove"] = [],
        ["platform/release-share"] = ["caseId", "code"],
        ["platform/password/change"] = ["currentPassword", "newPassword", "code"],
        ["platform/factor/replace"] = ["currentPassword", "code"],
        ["platform/factor/confirm"] = ["challenge", "code"],
        ["platform/mailbox/request"] = ["mailbox", "code"], ["platform/mailbox/complete"] = ["token", "code"],
        ["platform/operator-recovery/request"] = ["mailbox", "automaticMethodsUnavailable"],
        ["platform/operator-recovery/complete"] = ["caseId", "shareA", "shareB", "newPassword"],
        ["platform/operator-recovery/enroll"] = ["caseId", "token", "code"],
        ["platform/incidents/report"] = ["token"],
        ["platform/review"] = ["caseId", "decision", "identityVerified", "evidenceHash", "reason", "code"],
        ["assisted/request"] = ["mailbox", "automaticMethodsUnavailable"],
        ["assisted/complete"] = ["caseId", "token", "newPassword"],
        ["assisted/handoff-complete"] = ["caseId", "shareA", "shareB", "newPassword"],
        ["factor/recover-passkey"] = ["token", "newPassword"],
        ["profile/read"] = [], ["profile/save"] = ["displayName", "language", "timeZone"],
        ["profile/photo"] = [], ["profile/photo-upload"] = ["pixels"], ["profile/photo-remove"] = []
    };

    public static IServiceCollection AddLocalOperationalIdentity(this IServiceCollection services, string dsn)
    {
        if (Environment.GetEnvironmentVariable("CRECISOL_C05_KEY_VERSION") != "1")
            throw new InvalidOperationException("Operational identity requires key version 1 in this isolated composition.");
        static byte[] Key(string name)
        {
            var bytes = Convert.FromHexString(Environment.GetEnvironmentVariable(name) ?? "");
            if (bytes.Length != 32) throw new InvalidOperationException("C05 operational keys required.");
            return bytes;
        }
        services.AddSingleton<IOperationalIdentityCrypto, OperationalIdentityCrypto>();
        services.AddSingleton<IOperationalPasskeyCrypto, OperationalPasskeyCrypto>();
        services.AddSingleton(_ => new OperationalBrowserSessionTransport(Key("CRECISOL_C05_TOKEN_HMAC_KEY")));
        services.AddSingleton(_ => new OperationalPlatformBrowserTransport(new OperationalBrowserSessionTransport(
            Key("CRECISOL_C05_TOKEN_HMAC_KEY"), "__Host-crecisol-platform-c05")));
        services.AddSingleton(sp =>
        {
            var tokenKey = Key("CRECISOL_C05_TOKEN_HMAC_KEY");
            var encryptionKey = Key("CRECISOL_C05_FACTOR_ENCRYPTION_KEY");
            var loginKey = Key("CRECISOL_C05_LOGIN_LOOKUP_HMAC_KEY");
            var mailboxKey = Key("CRECISOL_C05_MAILBOX_HMAC_KEY");
            try { return new MySqlOperationalIdentityFlow(dsn, tokenKey, encryptionKey, loginKey, sp.GetRequiredService<IOperationalIdentityCrypto>(), sp.GetRequiredService<IOperationalPasskeyCrypto>(), mailboxKey); }
            finally
            {
                CryptographicOperations.ZeroMemory(tokenKey);
                CryptographicOperations.ZeroMemory(encryptionKey);
                CryptographicOperations.ZeroMemory(loginKey);
                CryptographicOperations.ZeroMemory(mailboxKey);
            }
        });
        services.AddSingleton<IOperationalIdentityFlow>(sp => sp.GetRequiredService<MySqlOperationalIdentityFlow>());
        services.AddHostedService<LocalSensitiveProofDelivery>();
        return services;
    }

    // C06-06 is a separate, explicitly enabled local-only surface. The
    // historic Operations dictionary and its contracts are not replaced.
    private static readonly IReadOnlyDictionary<string, string[]> C06BreakglassOperations = new Dictionary<string, string[]>
    {
        ["platform/breakglass/open"] = ["tenantId", "branchId", "resourceId", "reason", "code"],
        ["platform/breakglass/approve"] = ["exceptionId", "tenantId", "branchId", "resourceId", "reason", "reviewReason", "code"],
        ["platform/breakglass/read"] = ["exceptionId", "code"],
        ["platform/breakglass/close"] = ["exceptionId"],
    };

    public static void MapLocalOperationalIdentity(this IEndpointRouteBuilder endpoints)
    {
        // Validate all configuration and crypto before accepting any request.
        _ = endpoints.ServiceProvider.GetRequiredService<IOperationalIdentityFlow>();
        if (!C06IdentityResponseProjection.Operations.ToHashSet(StringComparer.Ordinal).SetEquals(Operations.Keys.Concat(C06BreakglassOperations.Keys)))
            throw new InvalidOperationException("Identity response inventory mismatch.");
        foreach (var operation in Operations.Keys)
        {
            var selected = operation;
            endpoints.MapPost(selected.StartsWith("platform/", StringComparison.Ordinal)
                ? "/api/v1/platform-identity/" + selected[9..] : "/api/v1/identity/" + selected,
                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
        }
        if (Environment.GetEnvironmentVariable("CRECISOL_C06_BREAKGLASS_ENABLED") == "true")
            foreach (var operation in C06BreakglassOperations.Keys)
            {
                var selected = operation;
                endpoints.MapPost("/api/v1/platform-identity/" + selected[9..],
                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
            }
        // Owner administration is a separate, default-disabled laboratory
        // surface. It neither registers a normative action nor confers authority.
        if (C06OwnerAdminHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06OwnerAdminHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06OwnerAdminHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||
            C06OwnerAdminHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||
            C06OwnerAdminHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||
            C06OwnerAdminHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains))
            throw new InvalidOperationException("Owner administration route inventory collision.");
        foreach (var operation in C06OwnerAdminHttpContract.Operations.Where(C06OwnerAdminHttpContract.EnabledFor))
        {
            var selected = operation;
            endpoints.MapPost("/api/v1/identity/" + selected,
                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
        }
        // Structured publication has its own independent HTTP gate. The
        // subject's read surface and the review overlay confer no resolver authority.
        if (C06PrivacyNoticeWriteHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||
            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||
            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||
            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||
            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains))
            throw new InvalidOperationException("Privacy notice publication route inventory collision.");
        if (C06PrivacyNoticeWriteHttpContract.Enabled)
            foreach (var operation in C06PrivacyNoticeWriteHttpContract.Operations)
            {
                var selected = operation;
                endpoints.MapPost("/api/v1/identity/" + selected,
                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
            }
        // Profile access is its own default-off subject-only projection.
        if (C06PrivacyProfileAccessHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06PrivacyProfileAccessHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06PrivacyProfileAccessHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||
            C06PrivacyProfileAccessHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||
            C06PrivacyProfileAccessHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||
            C06PrivacyProfileAccessHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||
            C06PrivacyProfileAccessHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||
            C06PrivacyProfileAccessHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains))
            throw new InvalidOperationException("Privacy profile access route inventory collision.");
        if (C06PrivacyProfileAccessHttpContract.Enabled)
            foreach (var operation in C06PrivacyProfileAccessHttpContract.Operations)
            {
                var selected = operation;
                endpoints.MapPost("/api/v1/identity/" + selected,
                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
            }
        // Profile resolver has a separate opt-in surface from subject access.
        if (C06PrivacyProfileResolverHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06PrivacyProfileResolverHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06PrivacyProfileResolverHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||
            C06PrivacyProfileResolverHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||
            C06PrivacyProfileResolverHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||
            C06PrivacyProfileResolverHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||
            C06PrivacyProfileResolverHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||
            C06PrivacyProfileResolverHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains) ||
            C06PrivacyProfileResolverHttpContract.Operations.Any(C06PrivacyProfileAccessHttpContract.Operations.Contains))
            throw new InvalidOperationException("Privacy profile resolver route inventory collision.");
        if (C06PrivacyProfileResolverHttpContract.Enabled)
            foreach (var operation in C06PrivacyProfileResolverHttpContract.Operations)
            {
                var selected = operation;
                endpoints.MapPost("/api/v1/identity/" + selected,
                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
            }
        // Rectification resolver and subject receipt are independently opt-in.
        if (C06PrivacyProfileRectificationHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||
            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||
            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||
            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||
            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||
            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains) ||
            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyProfileAccessHttpContract.Operations.Contains) ||
            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyProfileResolverHttpContract.Operations.Contains))
            throw new InvalidOperationException("Privacy rectification route inventory collision.");
        foreach (var operation in C06PrivacyProfileRectificationHttpContract.Operations)
        {
            if(!C06PrivacyProfileRectificationHttpContract.EnabledFor(operation))continue;
            var selected=operation;
            endpoints.MapPost("/api/v1/identity/" + selected,
                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
        }
        // Optional photo minimization resolver and receipt are separately opt-in.
        if (C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyProfileAccessHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyProfileResolverHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyProfileRectificationHttpContract.Operations.Contains))
            throw new InvalidOperationException("Privacy photo minimization route inventory collision.");
        foreach (var operation in C06PrivacyProfilePhotoMinimizationHttpContract.Operations)
        {
            if(!C06PrivacyProfilePhotoMinimizationHttpContract.EnabledFor(operation))continue;
            var selected=operation;
            endpoints.MapPost("/api/v1/identity/" + selected,
                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
        }
        // Optional photo restriction resolver and receipt are separately opt-in.
        if (C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyProfileAccessHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyProfileResolverHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyProfileRectificationHttpContract.Operations.Contains) ||
            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Contains))
            throw new InvalidOperationException("Privacy photo restriction route inventory collision.");
        foreach (var operation in C06PrivacyProfilePhotoRestrictionHttpContract.Operations)
        {
            if(!C06PrivacyProfilePhotoRestrictionHttpContract.EnabledFor(operation))continue;
            var selected=operation;
            endpoints.MapPost("/api/v1/identity/" + selected,
                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
        }
        // Exact membership resolver and subject data use independent default-off flags.
        if (C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyProfileAccessHttpContract.Operations.Contains) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyProfileResolverHttpContract.Operations.Contains) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyProfileRectificationHttpContract.Operations.Contains) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Contains) ||
            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Contains))
            throw new InvalidOperationException("Privacy identity membership route inventory collision.");
        foreach (var operation in C06PrivacyIdentityMembershipAccessHttpContract.Operations)
        {
            if(!C06PrivacyIdentityMembershipAccessHttpContract.EnabledFor(operation))continue;
            var selected=operation;
            endpoints.MapPost("/api/v1/identity/" + selected,
                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
        }
        // Notice discovery is a separate read-only laboratory surface.
        if (C06PrivacyNoticeHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06PrivacyNoticeHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06PrivacyNoticeHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||
            C06PrivacyNoticeHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||
            C06PrivacyNoticeHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains))
            throw new InvalidOperationException("Privacy notice route inventory collision.");
        if (C06PrivacyNoticeHttpContract.Enabled)
            foreach (var operation in C06PrivacyNoticeHttpContract.Operations)
            {
                var selected = operation;
                endpoints.MapPost("/api/v1/identity/" + selected,
                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
            }
        // Review is independent of intake, delegation and platform roles.
        if (C06PrivacyReviewHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06PrivacyReviewHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06PrivacyReviewHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||
            C06PrivacyReviewHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains))
            throw new InvalidOperationException("Privacy review route inventory collision.");
        if (C06PrivacyReviewHttpContract.Enabled)
            foreach (var operation in C06PrivacyReviewHttpContract.Operations)
            {
                var selected = operation;
                endpoints.MapPost("/api/v1/identity/" + selected,
                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
            }
        // Separate self-service privacy intake overlay. No delegation or
        // platform claim can authorize a request about another subject.
        if (C06PrivacyRequestHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06PrivacyRequestHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||
            C06PrivacyRequestHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains))
            throw new InvalidOperationException("Privacy request route inventory collision.");
        if (C06PrivacyRequestHttpContract.Enabled)
            foreach (var operation in C06PrivacyRequestHttpContract.Operations)
            {
                var selected = operation;
                endpoints.MapPost("/api/v1/identity/" + selected,
                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
            }
        // C06-11 overlay: exact separate inventory, opt-in only.
        if (C06DelegationHttpContract.Operations.Any(Operations.ContainsKey) ||
            C06DelegationHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey))
            throw new InvalidOperationException("Delegation route inventory collision.");
        if (C06DelegationHttpContract.Enabled)
            foreach (var operation in C06DelegationHttpContract.Operations)
            {
                var selected = operation;
                endpoints.MapPost("/api/v1/identity/" + selected,
                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));
            }
    }

    private static async Task<IResult> Handle(HttpContext context, IOperationalIdentityFlow flow, string operation, CancellationToken ct)
    {
        var request = context.Request;
        var exceptional = C06BreakglassOperations.TryGetValue(operation, out var exceptionalFields);
        if (exceptional && Environment.GetEnvironmentVariable("CRECISOL_C06_BREAKGLASS_ENABLED") != "true")
            return Results.NotFound();
        var delegated = C06DelegationHttpContract.TryFields(operation, out var delegatedFields);
        var privacy = C06PrivacyRequestHttpContract.TryFields(operation, out var privacyFields);
        var review = C06PrivacyReviewHttpContract.TryFields(operation, out var reviewFields);
        var notice = C06PrivacyNoticeHttpContract.TryFields(operation, out var noticeFields);
        var ownerAdmin = C06OwnerAdminHttpContract.TryFields(operation, out var ownerFields);
        var noticeWrite = C06PrivacyNoticeWriteHttpContract.TryFields(operation, out var noticeWriteFields);
        var profileAccess = C06PrivacyProfileAccessHttpContract.TryFields(operation, out var profileAccessFields);
        var profileResolver = C06PrivacyProfileResolverHttpContract.TryFields(operation, out var profileResolverFields);
        var rectification = C06PrivacyProfileRectificationHttpContract.TryFields(operation, out var rectificationFields);
        var minimization = C06PrivacyProfilePhotoMinimizationHttpContract.TryFields(operation, out var minimizationFields);
        var restriction = C06PrivacyProfilePhotoRestrictionHttpContract.TryFields(operation, out var restrictionFields);
        var membershipAccess = C06PrivacyIdentityMembershipAccessHttpContract.TryFields(operation, out var membershipAccessFields);
        var expectedFields = membershipAccess ? membershipAccessFields! : restriction ? restrictionFields! : minimization ? minimizationFields! : rectification ? rectificationFields! : profileResolver ? profileResolverFields! : profileAccess ? profileAccessFields! : noticeWrite ? noticeWriteFields! : ownerAdmin ? ownerFields! : notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];
        // All identity responses, including denials and neutral receipts, are private.
        context.Response.Headers.CacheControl = "no-store, private";
        context.Response.Headers.Pragma = "no-cache";
        if (delegated && !C06DelegationHttpContract.Enabled) return Results.NotFound();
        if (privacy && !C06PrivacyRequestHttpContract.Enabled) return Results.NotFound();
        if (review && !C06PrivacyReviewHttpContract.Enabled) return Results.NotFound();
        if (notice && !C06PrivacyNoticeHttpContract.Enabled) return Results.NotFound();
        if (noticeWrite && !C06PrivacyNoticeWriteHttpContract.Enabled) return Results.NotFound();
        if (profileAccess && !C06PrivacyProfileAccessHttpContract.Enabled) return Results.NotFound();
        if (profileResolver && !C06PrivacyProfileResolverHttpContract.Enabled) return Results.NotFound();
        if (rectification && !C06PrivacyProfileRectificationHttpContract.EnabledFor(operation)) return Results.NotFound();
        if (minimization && !C06PrivacyProfilePhotoMinimizationHttpContract.EnabledFor(operation)) return Results.NotFound();
        if (restriction && !C06PrivacyProfilePhotoRestrictionHttpContract.EnabledFor(operation)) return Results.NotFound();
        if (membershipAccess && !C06PrivacyIdentityMembershipAccessHttpContract.EnabledFor(operation)) return Results.NotFound();
        if (ownerAdmin && !C06OwnerAdminHttpContract.EnabledFor(operation)) return Results.NotFound();
        var browser = OperationalBrowserSessionTransport.IsBrowser(request);
        try
        {
            if (context.Connection.RemoteIpAddress is null || !System.Net.IPAddress.IsLoopback(context.Connection.RemoteIpAddress) ||
                !StrictVerifiedHostTransport.TryReadDirectHost(request, out var host) || host is null ||
                !host.Value.EndsWith(".example.test", StringComparison.Ordinal) ||
                request.QueryString.HasValue || request.ContentLength is null or < 2 or > 32768 ||
                !string.Equals(request.ContentType, "application/json", StringComparison.OrdinalIgnoreCase) ||
                request.Headers.Keys.Any(h => h.StartsWith("X-Tenant", StringComparison.OrdinalIgnoreCase) ||
                    h.StartsWith("X-Actor", StringComparison.OrdinalIgnoreCase) || h.Equals("X-Role", StringComparison.OrdinalIgnoreCase) ||
                    h.Contains("Method", StringComparison.OrdinalIgnoreCase)) ||
                (!browser && request.Headers.ContainsKey("Cookie")) || request.Headers.ContainsKey("Transfer-Encoding") ||
                request.Headers.ContainsKey("Content-Encoding") ||
                (request.Headers.TryGetValue("Sec-Fetch-Site", out var site) && site == "cross-site"))
                return Results.BadRequest();
            // No CORS and no ambient credentials. Origin is checked separately
            // from the server-verified host because Angular's local dev proxy
            // uses a loopback origin and a reserved test Host on its backend hop.
            if (request.Headers.TryGetValue("Origin", out var origin) &&
                origin != "http://127.0.0.1:4200" && origin != "http://localhost:4200" &&
                origin != "http://127.0.0.1:4201" && origin != "http://localhost:4201" &&
                origin != "http://" + host.Value && origin != "https://" + host.Value)
                return Results.BadRequest();
            var bearer = request.Headers.Authorization.ToString();
            var browserTransport = operation.StartsWith("platform/", StringComparison.Ordinal)
                ? context.RequestServices.GetRequiredService<OperationalPlatformBrowserTransport>().Value
                : context.RequestServices.GetRequiredService<OperationalBrowserSessionTransport>();
            string? browserSession = null;
            if (browser)
            {
                if (!browserTransport.TryRead(context, operation, out browserSession)) return Results.BadRequest();
                bearer = browserSession is null ? "" : "Bearer " + browserSession;
                // The local cookie is removed even if the database is down or
                // the session expired; server revocation still runs below.
                if (operation is "logout" or "platform/logout") browserTransport.Clear(context);
            }
            else if (operation is "browser/restore" or "platform/restore") return Results.BadRequest();
            if (bearer.Length > 0 && (!bearer.StartsWith("Bearer ", StringComparison.Ordinal) || bearer.Length != 71 || !bearer[7..].All(Uri.IsHexDigit)))
                return Results.BadRequest();
            var bytes = new byte[checked((int)request.ContentLength.Value)];
            Dictionary<string, string> fields;
            try
            {
                await request.Body.ReadExactlyAsync(bytes, ct);
                // Validate the bounded wire bytes before materializing JSON strings.
                // Invalid Unicode is a syntactic denial, not a neutral report
                // receipt or an application failure. Do not widen historical limits.
                try { _ = StrictRequestUtf8.GetCharCount(bytes); }
                catch (System.Text.DecoderFallbackException) { return Results.BadRequest(); }
                using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 2 });
                if (json.RootElement.ValueKind != JsonValueKind.Object) return Results.BadRequest();
                fields = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var property in json.RootElement.EnumerateObject())
                {
                    if (property.Value.ValueKind != JsonValueKind.String) return Results.BadRequest();
                    string name;
                    string? value;
                    try
                    {
                        name = property.Name;
                        value = property.Value.GetString();
                    }
                    catch (InvalidOperationException) { return Results.BadRequest(); }
                    if (value is null || !expectedFields.Contains(name) || !fields.TryAdd(name, value) ||
                        value.Length < 1 || value.Length > (name is "response" or "pixels" ? 24000 : 512))
                        return Results.BadRequest();
                }
                if (fields.Count != expectedFields.Length &&
                    !(ownerAdmin && operation == "owner/roles/catalog" && fields.Count == 0)) return Results.BadRequest();
                if (ownerAdmin && operation == "owner/roles/catalog" &&
                    !C06OwnerAdminHttpContract.IsValidCatalogRequest(fields)) return Results.BadRequest();
                foreach (var (name, value) in fields)
                {
                    if ((name is "challenge" or "token") && (value.Length != 64 || !value.All(Uri.IsHexDigit))) return Results.BadRequest();
                    if (review && name == "code" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))
                        return Results.BadRequest();
                    if (ownerAdmin && name == "code" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))
                        return Results.BadRequest();
                    if (noticeWrite && name == "code" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))
                        return Results.BadRequest();
                    if ((delegated || privacy) && name == "code" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))
                        return Results.BadRequest();
                    if (name == "code" && !(operation == "invitations/accept" && value == "enroll") && !((value.Length == 6 && value.All(char.IsAsciiDigit)) ||
                        (value.Length == 32 && value.All(Uri.IsHexDigit)))) return Results.BadRequest();
                    if (name.Contains("Password", StringComparison.OrdinalIgnoreCase) && value.Length > 128) return Results.BadRequest();
                    // The review justification is a security/audit contract, not only
                    // an HTML minlength control that an API caller can bypass.
                    if (operation == "memberships/decide" && name == "reason" &&
                        (value.Trim().Length < 8 || value.Length > 240)) return Results.BadRequest();
                    // Publication revisions use the independent canonical Int64
                    // parser below; preserve the historic limits for other routes.
                    if (noticeWrite && name == "expectedRevision") continue;
                    if (profileResolver && name == "expectedRevision") continue;
                    if (rectification && name == "expectedRevision") continue;
                    if (minimization && name == "expectedRevision") continue;
                    if (restriction && name == "expectedRevision") continue;
                    if (membershipAccess && name == "expectedRevision") continue;
                    if (name is "minutes" or "expectedRevision" &&
                        (value.Length > (review && name == "expectedRevision" ? 19 : 10) || !value.All(char.IsAsciiDigit))) return Results.BadRequest();
                }
                if (noticeWrite && !C06PrivacyNoticeWriteHttpContract.IsValidIntent(operation, fields))
                    return Results.BadRequest();
                if (profileAccess && !C06PrivacyProfileAccessHttpContract.IsValidIntent(operation, fields))
                    return Results.BadRequest();
                if (profileResolver && !C06PrivacyProfileResolverHttpContract.IsValidIntent(operation, fields))
                    return Results.BadRequest();
                if (rectification && !C06PrivacyProfileRectificationHttpContract.IsValidIntent(operation, fields))
                    return Results.BadRequest();
                if (minimization && !C06PrivacyProfilePhotoMinimizationHttpContract.IsValidIntent(operation, fields))
                    return Results.BadRequest();
                if (restriction && !C06PrivacyProfilePhotoRestrictionHttpContract.IsValidIntent(operation, fields))
                    return Results.BadRequest();
                if (membershipAccess && !C06PrivacyIdentityMembershipAccessHttpContract.IsValidIntent(operation, fields))
                    return Results.BadRequest();
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
            var peer = context.Connection.RemoteIpAddress?.MapToIPv6().ToString();
            if (peer is null) return Results.BadRequest();
            var result = await flow.ExecuteAsync(new(host.Value, peer, operation, fields,
                bearer.Length == 0 ? null : bearer[7..], DeviceLabel(request.Headers.UserAgent.ToString())), ct);
            if (operation is "recovery/request" or "incidents/report" or "memberships/request") return Results.Accepted(value: new { accepted = true });
            if (operation is "assisted/request" or "platform/operator-recovery/request")
                return Results.Accepted(value: C06IdentityResponseProjection.NeutralAssisted(result));
            if (operation == "platform/incidents/report") return Results.Accepted(value: new { accepted = true });
            if (ownerAdmin)
            {
                if (!C06OwnerAdminHttpContract.TryApply(operation, fields, result, out var ownerSafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, ownerSafe, browserSession);
                return ownerSafe.Allowed ? Results.Ok(ownerSafe.Value) : Results.Unauthorized();
            }
            if (rectification)
            {
                if (!C06PrivacyProfileRectificationHttpContract.TryApply(operation, fields, result, out var rectificationSafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, rectificationSafe, browserSession);
                return rectificationSafe.Allowed ? Results.Ok(rectificationSafe.Value) : Results.Unauthorized();
            }
            if (minimization)
            {
                if (!C06PrivacyProfilePhotoMinimizationHttpContract.TryApply(operation, fields, result, out var minimizationSafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, minimizationSafe, browserSession);
                return minimizationSafe.Allowed ? Results.Ok(minimizationSafe.Value) : Results.Unauthorized();
            }
            if (restriction)
            {
                if (!C06PrivacyProfilePhotoRestrictionHttpContract.TryApply(operation, fields, result, out var restrictionSafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, restrictionSafe, browserSession);
                return restrictionSafe.Allowed ? Results.Ok(restrictionSafe.Value) : Results.Unauthorized();
            }
            if (membershipAccess)
            {
                if (!C06PrivacyIdentityMembershipAccessHttpContract.TryApply(operation, fields, result, out var membershipSafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, membershipSafe, browserSession);
                return membershipSafe.Allowed ? Results.Ok(membershipSafe.Value) : Results.Unauthorized();
            }
            if (profileResolver)
            {
                if (!C06PrivacyProfileResolverHttpContract.TryApply(operation, fields, result, out var profileResolverSafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, profileResolverSafe, browserSession);
                return profileResolverSafe.Allowed ? Results.Ok(profileResolverSafe.Value) : Results.Unauthorized();
            }
            if (profileAccess)
            {
                if (!C06PrivacyProfileAccessHttpContract.TryApply(operation, fields, result, out var profileAccessSafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, profileAccessSafe, browserSession);
                return profileAccessSafe.Allowed ? Results.Ok(profileAccessSafe.Value) : Results.Unauthorized();
            }
            if (noticeWrite)
            {
                if (!C06PrivacyNoticeWriteHttpContract.TryApply(operation, fields, result, out var publicationSafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, publicationSafe, browserSession);
                return publicationSafe.Allowed ? Results.Ok(publicationSafe.Value) : Results.Unauthorized();
            }
            if (notice)
            {
                if (!C06PrivacyNoticeHttpContract.TryApply(operation, fields["requestId"], result, out var noticeSafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, noticeSafe, browserSession);
                return noticeSafe.Allowed ? Results.Ok(noticeSafe.Value) : Results.Unauthorized();
            }
            if (review)
            {
                if (!C06PrivacyReviewHttpContract.TryApply(operation, result, out var reviewSafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, reviewSafe, browserSession);
                return reviewSafe.Allowed ? Results.Ok(reviewSafe.Value) : Results.Unauthorized();
            }
            if (privacy)
            {
                if (!C06PrivacyRequestHttpContract.TryApply(operation, result, out var privacySafe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, privacySafe, browserSession);
                return privacySafe.Allowed ? Results.Ok(privacySafe.Value) : Results.Unauthorized();
            }
            if (!delegated)
            {
                if (!C06IdentityResponseProjection.TryApply(operation, result, out var safe))
                    return Results.Unauthorized();
                if (browser) return browserTransport.Receipt(context, operation, safe, browserSession);
                return safe.Allowed ? Results.Ok(safe.Value) : Results.Unauthorized();
            }
            if (!C06DelegationHttpContract.TryApply(operation, result, out var delegationSafe))
                return Results.Unauthorized();
            if (browser) return browserTransport.Receipt(context, operation, delegationSafe, browserSession);
            return delegationSafe.Allowed ? Results.Ok(delegationSafe.Value) : Results.Unauthorized();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (JsonException) { return Results.BadRequest(); }
        catch (EndOfStreamException) { return Results.BadRequest(); }
        catch (Exception)
        {
            // No exception, SQL, secret, mailbox or private payload enters logs.
            if (operation is "assisted/request" or "platform/operator-recovery/request") return Results.Accepted(value: new OperationalAssistedReceipt(Guid.NewGuid()));
            if (operation == "platform/incidents/report") return Results.Accepted(value: new { accepted = true });
            return operation is "recovery/request" or "incidents/report" or "memberships/request" ? Results.Accepted(value: new { accepted = true }) : Results.Unauthorized();
        }
    }

    private static string DeviceLabel(string agent) => agent.Contains("Chrome/", StringComparison.Ordinal) || agent.Contains("Chromium/", StringComparison.Ordinal)
        ? "Chromium" : agent.Contains("Firefox/", StringComparison.Ordinal) ? "Firefox" : agent.Contains("Safari/", StringComparison.Ordinal) ? "Safari" : "API";
}

internal sealed class LocalSensitiveProofDelivery(MySqlOperationalIdentityFlow flow) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var port = int.Parse(Environment.GetEnvironmentVariable("CRECISOL_C05_LOCAL_SMTP_PORT")!);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await flow.DispatchOneAsync(port, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { /* Durable row remains pending; never log its payload. */ }
            await Task.Delay(1000, stoppingToken);
        }
    }
}
