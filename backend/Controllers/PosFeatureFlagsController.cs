using KasseAPI_Final.Authorization;
using KasseAPI_Final.Services.FeatureFlags;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>
/// Tenant-scoped POS UI feature flags. Fiscal and payment-path flags are not returned.
/// Tenant comes from the JWT / ambient accessor; query and body cannot override it.
/// </summary>
[Authorize]
[ApiController]
[Route("api/pos/feature-flags")]
[Produces("application/json")]
[HasPermission(AppPermissions.ProductView)]
public sealed class PosFeatureFlagsController : ControllerBase
{
    private readonly IFeatureFlagService _flags;
    private readonly ICurrentTenantAccessor _tenantAccessor;

    public PosFeatureFlagsController(
        IFeatureFlagService flags,
        ICurrentTenantAccessor tenantAccessor)
    {
        _flags = flags;
        _tenantAccessor = tenantAccessor;
    }

    /// <summary>Effective POS-visible flags for the ambient tenant.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyDictionary<string, bool>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<IReadOnlyDictionary<string, bool>> Get()
    {
        if (_tenantAccessor.TenantId is not Guid tenantId || tenantId == Guid.Empty)
            return NotFound();

        var tenantKey = tenantId.ToString("D");
        var payload = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var name in PosFeatureFlagAllowlist.Names)
            payload[name] = _flags.IsEnabled(name, tenantKey);

        return Ok(payload);
    }
}
