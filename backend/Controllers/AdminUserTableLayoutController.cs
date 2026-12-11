using KasseAPI_Final.Authorization;
using KasseAPI_Final.Services.PosTables;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>Clears one user's personal table layout. Tenant tiles stay.</summary>
[Authorize]
[ApiController]
[Route("api/admin/users")]
[Produces("application/json")]
public sealed class AdminUserTableLayoutController : ControllerBase
{
    private readonly IEffectiveTableLayoutService _layouts;
    private readonly ICurrentTenantAccessor _tenantAccessor;

    public AdminUserTableLayoutController(
        IEffectiveTableLayoutService layouts,
        ICurrentTenantAccessor tenantAccessor)
    {
        _layouts = layouts;
        _tenantAccessor = tenantAccessor;
    }

    [HttpDelete("{userId}/table-layout")]
    [HasPermission(AppPermissions.PosUiManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Clear(string userId, CancellationToken cancellationToken)
    {
        if (_tenantAccessor.TenantId is not Guid tenantId || tenantId == Guid.Empty)
            return NotFound();
        if (string.IsNullOrWhiteSpace(userId))
            return NotFound();

        var cleared = await _layouts
            .ClearUserLayoutForMemberAsync(tenantId, userId, cancellationToken)
            .ConfigureAwait(false);
        return cleared ? NoContent() : NotFound();
    }
}
