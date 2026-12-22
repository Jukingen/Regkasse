using KasseAPI_Final.Security;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.PosPin;
using KasseAPI_Final.Tenancy;

namespace KasseAPI_Final.Authorization;

/// <summary>
/// Validates a POS PIN override header for a PIN-gated endpoint. Used by permission authorization
/// so a valid token can grant access when the caller's role lacks the original permission.
/// </summary>
public static class PosPinOverrideAccess
{
    public static bool IsAdminAppContext(HttpContext http)
    {
        var appContext = http.User.FindFirst(ClientAppPolicy.AppContextClaimType)?.Value
            ?? http.Request.Headers[ClientAppPolicy.AppContextHttpHeader].ToString();
        return string.Equals(appContext, "admin", StringComparison.OrdinalIgnoreCase);
    }

    public static bool EndpointAllowsPinOverride(HttpContext http) =>
        http.GetEndpoint()?.Metadata.GetMetadata<PosPinOverrideAttribute>() != null;

    /// <summary>
    /// True when the current request carries a PIN override token that matches signature, expiry,
    /// scope <c>pos:pin-override</c>, user, and tenant.
    /// </summary>
    public static bool HasValidOverrideToken(HttpContext http)
    {
        if (http.User?.Identity?.IsAuthenticated != true)
            return false;

        if (IsAdminAppContext(http))
            return false;

        if (!EndpointAllowsPinOverride(http))
            return false;

        var pinService = http.RequestServices.GetService<IPosPinService>();
        if (pinService == null)
            return false;

        if (pinService.ResolveRequiredAction(http.Request.Method, http.Request.Path) is null)
            return false;

        var userId = http.User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return false;

        if (!TryResolveTenantId(http, out var tenantId))
            return false;

        var header = http.Request.Headers[PosPinService.OverrideHeaderName].ToString();
        return pinService.TryValidateOverrideToken(header, tenantId, userId, out _);
    }

    private static bool TryResolveTenantId(HttpContext http, out Guid tenantId)
    {
        var accessor = http.RequestServices.GetService<ICurrentTenantAccessor>();
        if (accessor?.TenantId is Guid ambient && ambient != Guid.Empty)
        {
            tenantId = ambient;
            return true;
        }

        var claim = http.User.FindFirst(ScopeCheckService.TenantIdClaim)?.Value;
        return Guid.TryParse(claim, out tenantId) && tenantId != Guid.Empty;
    }
}
