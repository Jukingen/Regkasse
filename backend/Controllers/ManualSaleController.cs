using KasseAPI_Final.Authorization;
using KasseAPI_Final.Controllers.Base;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Services;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>POS re-entry of paper receipts after a total cash-register outage.</summary>
[Route("api/pos/manual-sale")]
[ApiController]
public class ManualSaleController : BaseController
{
    private readonly IManualSaleService _manualSales;

    public ManualSaleController(IManualSaleService manualSales, ILogger<ManualSaleController> logger)
        : base(logger)
    {
        _manualSales = manualSales;
    }

    [HttpPost]
    [HasPermission(AppPermissions.PaymentTake)]
    [ProducesResponseType(typeof(ManualSaleResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateManualSaleRequest request, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (string.IsNullOrEmpty(userId))
            return ErrorResponse("User not authenticated", 401);

        if (!ModelState.IsValid)
            return ErrorResponse("Manual sale request is invalid.", 400, new { code = "MANUAL_SALE_INVALID" });

        var outcome = await _manualSales.CreateAsync(request, userId, cancellationToken);
        if (outcome.Response == null)
        {
            return ErrorResponse(
                outcome.Message ?? "Manual sale failed.",
                outcome.StatusCode,
                new { code = outcome.ErrorCode });
        }

        return SuccessResponse(outcome.Response, "Manual sale signed.");
    }
}
