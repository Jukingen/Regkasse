using KasseAPI_Final.Authorization;
using KasseAPI_Final.DTOs.PosTables;
using KasseAPI_Final.Security;
using KasseAPI_Final.Services.PosTables;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>Effective POS table layout for the signed-in cashier. Tenant default stays on pos_tables.</summary>
[Authorize]
[ApiController]
[Route("api/pos/tables")]
[Produces("application/json")]
public sealed class PosTablesController : ControllerBase
{
    private readonly IEffectiveTableLayoutService _layouts;
    private readonly ICurrentTenantAccessor _tenantAccessor;

    public PosTablesController(IEffectiveTableLayoutService layouts, ICurrentTenantAccessor tenantAccessor)
    {
        _layouts = layouts;
        _tenantAccessor = tenantAccessor;
    }

    [HttpGet]
    [HasPermission(AppPermissions.TableView)]
    [ProducesResponseType(typeof(EffectiveTableLayoutResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EffectiveTableLayoutResponse>> Get(CancellationToken cancellationToken)
    {
        if (CurrentTenant() is not Guid tenantId)
            return NotFound();
        if (User.GetActorUserId() is not string userId)
            return Unauthorized();

        var items = await _layouts.GetEffectiveLayoutAsync(tenantId, userId, cancellationToken).ConfigureAwait(false);
        return Ok(new EffectiveTableLayoutResponse(items));
    }

    [HttpPut("layout")]
    [HasPermission(AppPermissions.TableManage)]
    [ProducesResponseType(typeof(EffectiveTableLayoutResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(TableLayoutErrorDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EffectiveTableLayoutResponse>> Replace(
        [FromBody] UpdateUserTableLayoutRequest? request,
        CancellationToken cancellationToken)
    {
        if (CurrentTenant() is not Guid tenantId)
            return NotFound();
        if (User.GetActorUserId() is not string userId)
            return Unauthorized();
        if (request is null)
        {
            return BadRequest(new TableLayoutErrorDto("TABLE_LAYOUT_BODY", "A layout body is required."));
        }

        var result = await _layouts
            .ReplaceUserLayoutAsync(tenantId, userId, request.Items, cancellationToken)
            .ConfigureAwait(false);
        return result switch
        {
            TableLayoutWriteResult.Ok ok => Ok(new EffectiveTableLayoutResponse(ok.Items)),
            TableLayoutWriteResult.Invalid invalid => BadRequest(new TableLayoutErrorDto(invalid.Code, invalid.Message)),
            _ => NotFound(),
        };
    }

    [HttpDelete("layout")]
    [HasPermission(AppPermissions.TableManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Clear(CancellationToken cancellationToken)
    {
        if (CurrentTenant() is not Guid tenantId)
            return NotFound();
        if (User.GetActorUserId() is not string userId)
            return Unauthorized();

        await _layouts.ClearUserLayoutAsync(tenantId, userId, cancellationToken).ConfigureAwait(false);
        return NoContent();
    }

    private Guid? CurrentTenant() =>
        _tenantAccessor.TenantId is Guid tenantId && tenantId != Guid.Empty ? tenantId : null;
}
