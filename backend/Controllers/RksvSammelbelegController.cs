using KasseAPI_Final.Authorization;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Security;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Tse;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>
/// RKSV Sammelbeleg for an Ausfall episode. Automatic creation also runs on Wiederinbetriebnahme.
/// </summary>
[Authorize]
[ApiController]
[Route("api/rksv/special-receipts")]
public sealed class RksvSammelbelegController : ControllerBase
{
    private readonly IRksvSammelbelegService _sammelbeleg;
    private readonly ICashRegisterPermissionService _permissions;

    public RksvSammelbelegController(
        IRksvSammelbelegService sammelbeleg,
        ICashRegisterPermissionService permissions)
    {
        _sammelbeleg = sammelbeleg;
        _permissions = permissions;
    }

    [HttpGet("sammelbeleg")]
    [PosPinOverride(AppPermissions.FinanzOnlineManage)]
    [ProducesResponseType(typeof(IReadOnlyList<SammelbelegPreviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<SammelbelegPreviewDto>>> List(
        [FromQuery] Guid cashRegisterId,
        CancellationToken cancellationToken)
    {
        if (cashRegisterId == Guid.Empty)
            return BadRequest(new { message = "Cash register id is required." });

        if (await RejectRegisterAsync(cashRegisterId, cancellationToken).ConfigureAwait(false) is { } denied)
            return denied;

        var rows = await _sammelbeleg.ListForRegisterAsync(cashRegisterId, cancellationToken).ConfigureAwait(false);
        return Ok(rows);
    }

    [HttpPost("sammelbeleg")]
    [HasPermission(AppPermissions.FinanzOnlineManage)]
    [ProducesResponseType(typeof(CreateSammelbelegResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CreateSammelbelegResponse>> Create(
        [FromBody] CreateSammelbelegRequest? request,
        CancellationToken cancellationToken)
    {
        if (request == null || request.EpisodeId == Guid.Empty || request.CashRegisterId == Guid.Empty)
            return BadRequest(new { message = "Episode id and cash register id are required." });

        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        if (await RejectRegisterAsync(request.CashRegisterId, cancellationToken).ConfigureAwait(false) is { } denied)
            return denied;

        try
        {
            var result = await _sammelbeleg
                .CreateAsync(request.EpisodeId, request.CashRegisterId, userId, cancellationToken)
                .ConfigureAwait(false);
            return Ok(result);
        }
        catch (TseUnavailableException ex)
        {
            return BadRequest(new { message = ex.Message, code = "SAMMELBELEG_TSE_UNAVAILABLE" });
        }
        catch (InvalidOperationException ex)
        {
            if (ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
                return NotFound(new { message = ex.Message, code = "SAMMELBELEG_NOT_FOUND" });
            return BadRequest(new { message = ex.Message, code = "SAMMELBELEG_FAILED" });
        }
    }

    private async Task<ActionResult?> RejectRegisterAsync(Guid cashRegisterId, CancellationToken cancellationToken)
    {
        var permission = await _permissions
            .CanCreateSonderbelegAsync(cashRegisterId, User, cancellationToken)
            .ConfigureAwait(false);
        if (permission.IsAllowed)
            return null;
        if (permission.Decision == CashRegisterPermissionDecision.NotFound)
            return NotFound(new { message = "Cash register not found.", code = permission.Code });
        return StatusCode(StatusCodes.Status403Forbidden, new { message = "Cash register operation is not permitted.", code = permission.Code });
    }
}
