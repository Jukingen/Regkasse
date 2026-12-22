using KasseAPI_Final.Security;
using KasseAPI_Final.Services.PosPin;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>POS cashier PIN verify and required-action config. Does not return the PIN.</summary>
[Authorize]
[ApiController]
[Route("api/pos/pin")]
[Produces("application/json")]
public sealed class PosPinController : ControllerBase
{
    private readonly IPosPinService _pin;
    private readonly ICurrentTenantAccessor _tenant;

    public PosPinController(IPosPinService pin, ICurrentTenantAccessor tenant)
    {
        _pin = pin;
        _tenant = tenant;
    }

    [HttpGet("config")]
    [ProducesResponseType(typeof(PosPinConfigDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PosPinConfigDto>> Config(CancellationToken cancellationToken)
    {
        if (_tenant.TenantId is not Guid tenantId)
            return NotFound();
        var actions = await _pin.GetRequiredActionsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return Ok(new PosPinConfigDto { RequiredActions = actions });
    }

    [HttpPost("verify")]
    [ProducesResponseType(typeof(VerifyPosPinResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Verify(
        [FromBody] VerifyPosPinRequest request,
        CancellationToken cancellationToken)
    {
        if (_tenant.TenantId is not Guid tenantId)
            return NotFound();
        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var (ok, response, error, code, status) = await _pin.VerifyAsync(
                tenantId,
                userId,
                User.GetActorRole() ?? "Unknown",
                request.Pin ?? string.Empty,
                request.Action,
                ip,
                cancellationToken)
            .ConfigureAwait(false);

        if (!ok)
            return StatusCode(status, new { message = error, code });

        return Ok(response);
    }
}
