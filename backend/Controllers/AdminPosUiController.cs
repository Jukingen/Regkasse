using System.ComponentModel.DataAnnotations;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Security;
using KasseAPI_Final.Services.VerticalProfiles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>Ambient-tenant POS cashier flags and cart side. Stored on <c>tenant_vertical_overrides</c>.</summary>
[Authorize]
[ApiController]
[Route("api/admin/pos-ui")]
[Produces("application/json")]
public sealed class AdminPosUiController : ControllerBase
{
    private readonly IVerticalProfileService _profiles;

    public AdminPosUiController(IVerticalProfileService profiles)
    {
        _profiles = profiles;
    }

    [HttpGet]
    [HasPermission(AppPermissions.SettingsView)]
    [ProducesResponseType(typeof(PosUiConfigDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PosUiConfigDto>> Get(CancellationToken cancellationToken)
    {
        var profile = await _profiles.GetForCurrentTenantAsync(cancellationToken).ConfigureAwait(false);
        return profile is null ? NotFound() : Ok(PosUiConfigMapper.FromEffective(profile));
    }

    [HttpPut]
    [HasPermission(AppPermissions.PosUiManage)]
    [ProducesResponseType(typeof(PosUiConfigDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PosUiConfigDto>> Put(
        [FromBody] UpdatePosUiConfigRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        var (config, error) = await _profiles.UpdatePosUiForCurrentTenantAsync(
                request.Storno,
                request.Voucher,
                request.CartPosition,
                userId,
                User.GetActorRole() ?? string.Empty,
                request.HiddenCategories,
                request.QuickCashButtons,
                request.CategoryOrder,
                request.TableCount,
                request.TableNames,
                request.FavoriteProductIds,
                request.Tips,
                request.TipOptions,
                cancellationToken)
            .ConfigureAwait(false);

        if (error is null && config is not null)
            return Ok(config);

        return error?.Code switch
        {
            VerticalProfileUpdateErrorCodes.InvalidOverrides => BadRequest(new { code = error.Code, message = error.Message }),
            _ => NotFound(new { code = error?.Code ?? VerticalProfileUpdateErrorCodes.TenantNotFound, message = error?.Message }),
        };
    }
}

public sealed class UpdatePosUiConfigRequest
{
    public bool Storno { get; set; } = true;

    public bool Voucher { get; set; } = true;

    [Required]
    [MaxLength(8)]
    public string CartPosition { get; set; } = PosChromeKeys.Left;

    public List<string> HiddenCategories { get; set; } = new();

    public List<decimal> QuickCashButtons { get; set; } = new(PosChromeKeys.DefaultQuickCashButtons);

    public List<string> CategoryOrder { get; set; } = new();

    [Range(PosChromeKeys.MinTableCount, PosChromeKeys.MaxTableCount)]
    public int TableCount { get; set; } = PosChromeKeys.DefaultTableCount;

    public List<string> TableNames { get; set; } = new();

    public List<string> FavoriteProductIds { get; set; } = new();

    public bool Tips { get; set; }

    public List<decimal> TipOptions { get; set; } = new(PosChromeKeys.DefaultTipOptions);
}
