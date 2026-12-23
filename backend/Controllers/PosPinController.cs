using KasseAPI_Final.Security;
using KasseAPI_Final.Services.PosPin;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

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

    /// <summary>Fresh remaining attempts and lockout countdown for the signed-in cashier. PIN is not required.</summary>
    [HttpGet("status")]
    [ProducesResponseType(typeof(PosPinAttemptStatusDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PosPinAttemptStatusDto>> Status(CancellationToken cancellationToken)
    {
        if (_tenant.TenantId is not Guid tenantId)
            return NotFound();
        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var status = await _pin.GetAttemptStatusAsync(tenantId, userId, cancellationToken).ConfigureAwait(false);
        return Ok(status);
    }

    [HttpPost("verify")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(VerifyPosPinResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(PosPinVerifyFailureDto), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(PosPinVerifyFailureDto), StatusCodes.Status429TooManyRequests)]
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
        {
            var attempt = await _pin.GetAttemptStatusAsync(tenantId, userId, cancellationToken).ConfigureAwait(false);
            var errorCode = string.Equals(code, PosPinService.PinLockedCode, StringComparison.Ordinal)
                ? PosPinService.PinLockedCode
                : PosPinService.PinWrongCode;
            return StatusCode(status, new PosPinVerifyFailureDto
            {
                Message = error ?? "Invalid PIN.",
                Code = code ?? PosPinService.PinInvalidCode,
                ErrorCode = errorCode,
                RemainingAttempts = attempt.RemainingAttempts,
                IsLocked = attempt.IsLocked,
                LockoutRemainingSeconds = attempt.LockoutRemainingSeconds,
            });
        }

        return Ok(response);
    }
}
