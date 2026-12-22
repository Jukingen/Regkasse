using System.Security.Claims;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Services.PosPin;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// PIN override grants PIN-gated permission policies when the role lacks the original permission.
/// </summary>
public sealed class PosPinOverrideAuthorizationTests
{
    private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private const string UserId = "waiter-pin";

    [Fact]
    public async Task Waiter_without_pin_is_denied_monatsbeleg_permission()
    {
        var (auth, http, user) = CreateGatedContext(tokenValid: false, header: null);

        var result = await auth.AuthorizeAsync(user, http, PermissionPolicy(AppPermissions.RksvMonatsbelegCreate));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Waiter_with_valid_pin_token_is_allowed_monatsbeleg_permission()
    {
        var (auth, http, user) = CreateGatedContext(tokenValid: true, header: "good-token");

        var result = await auth.AuthorizeAsync(user, http, PermissionPolicy(AppPermissions.RksvMonatsbelegCreate));

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Waiter_with_invalid_pin_token_is_denied_monatsbeleg_permission()
    {
        var (auth, http, user) = CreateGatedContext(tokenValid: false, header: "bad-token");

        var result = await auth.AuthorizeAsync(user, http, PermissionPolicy(AppPermissions.RksvMonatsbelegCreate));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Pin_token_does_not_grant_non_gated_settings_permission()
    {
        var pin = new Mock<IPosPinService>(MockBehavior.Strict);
        var (auth, http, user) = CreateContext(
            pin.Object,
            roles: [Roles.Waiter],
            path: "/api/company/settings",
            method: "GET",
            metadata: [new HasPermissionAttribute(AppPermissions.SettingsView)],
            header: "good-token");

        var result = await auth.AuthorizeAsync(user, http, PermissionPolicy(AppPermissions.SettingsView));

        Assert.False(result.Succeeded);
    }

    private static (IAuthorizationService Auth, DefaultHttpContext Http, ClaimsPrincipal User) CreateGatedContext(
        bool tokenValid,
        string? header)
    {
        var pin = new Mock<IPosPinService>();
        pin.Setup(p => p.ResolveRequiredAction("POST", It.IsAny<PathString>()))
            .Returns(PosPinActions.Monatsbeleg);
        pin.Setup(p => p.TryValidateOverrideToken(
                It.IsAny<string>(),
                TenantId,
                UserId,
                out It.Ref<ClaimsPrincipal?>.IsAny))
            .Returns(tokenValid);

        return CreateContext(
            pin.Object,
            roles: [Roles.Waiter],
            path: "/api/rksv/special-receipts/monatsbeleg",
            method: "POST",
            metadata: [new PosPinOverrideAttribute(AppPermissions.RksvMonatsbelegCreate)],
            header: header);
    }

    private static (IAuthorizationService Auth, DefaultHttpContext Http, ClaimsPrincipal User) CreateContext(
        IPosPinService pinService,
        string[] roles,
        string path,
        string method,
        object[] metadata,
        string? header)
    {
        var tenant = new CurrentTenantAccessor { TenantId = TenantId };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICurrentTenantAccessor>(tenant);
        services.AddSingleton(pinService);
        services.AddAppAuthorization();
        var provider = services.BuildServiceProvider();

        var identity = new ClaimsIdentity("Test");
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, UserId));
        identity.AddClaim(new Claim("userId", UserId));
        identity.AddClaim(new Claim("tenant_id", TenantId.ToString("D")));
        identity.AddClaim(new Claim(ClientAppPolicy.AppContextClaimType, "pos"));
        foreach (var role in roles)
            identity.AddClaim(new Claim(ClaimTypes.Role, role));
        var user = new ClaimsPrincipal(identity);

        var http = new DefaultHttpContext
        {
            RequestServices = provider,
            User = user,
        };
        http.Request.Method = method;
        http.Request.Path = path;
        if (!string.IsNullOrEmpty(header))
            http.Request.Headers[PosPinService.OverrideHeaderName] = header;

        var endpointMetadata = new List<object>(metadata) { new AuthorizeAttribute() };
        http.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(endpointMetadata),
            "test"));

        return (provider.GetRequiredService<IAuthorizationService>(), http, user);
    }

    private static string PermissionPolicy(string permission) => PermissionCatalog.PolicyPrefix + permission;
}
