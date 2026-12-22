using KasseAPI_Final.Authorization;
using KasseAPI_Final.Security;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.PosPin;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>Mandanten-Admin POS PIN management. Never returns the PIN or its hash.</summary>
[Authorize]
[ApiController]
[Route("api/admin/pos-pin")]
[Produces("application/json")]
public sealed class AdminPosPinController : ControllerBase
{
    private readonly IPosPinService _pin;
    private readonly ICurrentTenantAccessor _tenant;

    public AdminPosPinController(IPosPinService pin, ICurrentTenantAccessor tenant)
    {
        _pin = pin;
        _tenant = tenant;
    }

    [HttpGet]
    [HasPermission(AppPermissions.SettingsView)]
    [ProducesResponseType(typeof(PosPinStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PosPinStatusDto>> Get(CancellationToken cancellationToken)
    {
        if (_tenant.TenantId is not Guid tenantId)
            return NotFound();
        return Ok(await _pin.GetStatusAsync(tenantId, cancellationToken).ConfigureAwait(false));
    }

    [HttpPut]
    [HasPermission(AppPermissions.PosUiManage)]
    [ProducesResponseType(typeof(PosPinStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PosPinStatusDto>> Put(
        [FromBody] SetPosPinRequest request,
        CancellationToken cancellationToken)
    {
        if (_tenant.TenantId is not Guid tenantId)
            return NotFound();
        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var (ok, error, code) = await _pin.SetPinAsync(
                tenantId,
                request.NewPin ?? string.Empty,
                userId,
                User.GetActorRole() ?? "Unknown",
                cancellationToken)
            .ConfigureAwait(false);
        if (!ok)
            return BadRequest(new { message = error, code });

        return Ok(await _pin.GetStatusAsync(tenantId, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Restores the ambient tenant PIN to the default. Manager: pos.ui.manage on the JWT tenant. SuperAdmin: system.critical against the ambient tenant after impersonation or tenant switch. Tenant id is never taken from the request body.
    /// </summary>
    [HttpPost("reset")]
    [HasPermission(AppPermissions.PosUiManage)]
    [ProducesResponseType(typeof(PosPinStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PosPinStatusDto>> Reset(CancellationToken cancellationToken)
    {
        if (!TryResolveResetTenantId(out var tenantId))
            return NotFound();
        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        await _pin.ResetToDefaultAsync(
                tenantId,
                userId,
                User.GetActorRole() ?? "Unknown",
                cancellationToken)
            .ConfigureAwait(false);
        return Ok(await _pin.GetStatusAsync(tenantId, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// SuperAdmin resets the ambient tenant (impersonation, host, or Development switch).
    /// Manager resets the JWT <c>tenant_id</c> only; a mismatched ambient tenant is HTTP 404.
    /// </summary>
    private bool TryResolveResetTenantId(out Guid tenantId)
    {
        tenantId = default;
        if (_tenant.TenantId is not Guid ambientTenantId)
            return false;

        if (PermissionClaimHelper.IsSuperAdminPrincipal(User))
        {
            tenantId = ambientTenantId;
            return true;
        }

        var jwtRaw = User.FindFirst(ScopeCheckService.TenantIdClaim)?.Value;
        if (!Guid.TryParse(jwtRaw, out var jwtTenantId) || jwtTenantId == Guid.Empty)
            return false;
        if (jwtTenantId != ambientTenantId)
            return false;

        tenantId = jwtTenantId;
        return true;
    }

    [HttpPut("required-actions")]
    [HasPermission(AppPermissions.PosUiManage)]
    [ProducesResponseType(typeof(PosPinStatusDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PosPinStatusDto>> PutRequiredActions(
        [FromBody] UpdatePosPinRequiredActionsRequest request,
        CancellationToken cancellationToken)
    {
        if (_tenant.TenantId is not Guid tenantId)
            return NotFound();
        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        await _pin.SetRequiredActionsAsync(
                tenantId,
                request.RequiredActions ?? [],
                userId,
                cancellationToken)
            .ConfigureAwait(false);
        return Ok(await _pin.GetStatusAsync(tenantId, cancellationToken).ConfigureAwait(false));
    }

    [HttpGet("config")]
    [HasPermission(AppPermissions.SettingsView)]
    [ProducesResponseType(typeof(PosPinAttemptConfigDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PosPinAttemptConfigDto>> GetConfig(CancellationToken cancellationToken)
    {
        if (_tenant.TenantId is not Guid tenantId)
            return NotFound();
        return Ok(await _pin.GetAttemptConfigAsync(tenantId, cancellationToken).ConfigureAwait(false));
    }

    [HttpPut("config")]
    [HasPermission(AppPermissions.PosUiManage)]
    [ProducesResponseType(typeof(PosPinAttemptConfigDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PosPinAttemptConfigDto>> PutConfig(
        [FromBody] UpdatePosPinAttemptConfigRequest request,
        CancellationToken cancellationToken)
    {
        if (_tenant.TenantId is not Guid tenantId)
            return NotFound();
        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var (ok, error, code) = await _pin.SetAttemptConfigAsync(
                tenantId,
                request.MaxAttempts,
                request.LockoutMinutes,
                userId,
                User.GetActorRole() ?? "Unknown",
                cancellationToken)
            .ConfigureAwait(false);
        if (!ok)
            return BadRequest(new { message = error, code });

        return Ok(await _pin.GetAttemptConfigAsync(tenantId, cancellationToken).ConfigureAwait(false));
    }

    [HttpGet("audit")]
    [HasPermission(AppPermissions.SettingsView)]
    [ProducesResponseType(typeof(PosPinAuditPageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PosPinAuditPageDto>> Audit(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? userId = null,
        [FromQuery] string? action = null,
        [FromQuery] bool? success = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (_tenant.TenantId is not Guid tenantId)
            return NotFound();
        return Ok(await _pin.QueryAuditAsync(
                tenantId,
                new PosPinAuditQuery
                {
                    From = from,
                    To = to,
                    UserId = userId,
                    Action = action,
                    Success = success,
                    Page = page,
                    PageSize = pageSize,
                },
                cancellationToken)
            .ConfigureAwait(false));
    }
}
