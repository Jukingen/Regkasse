using KasseAPI_Final.Authorization;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Services.Reports;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>
/// On-demand Tagesumsatz for the POS. Not a live feed; the client refreshes when the cashier asks.
/// </summary>
[Authorize]
[ApiController]
[Route("api/pos/reports")]
[Produces("application/json")]
public sealed class PosDailySalesController : ControllerBase
{
    private readonly ISalesDetailedReportService _reports;
    private readonly ICurrentTenantAccessor _tenantAccessor;

    public PosDailySalesController(
        ISalesDetailedReportService reports,
        ICurrentTenantAccessor tenantAccessor)
    {
        _reports = reports;
        _tenantAccessor = tenantAccessor;
    }

    /// <summary>GET /api/pos/reports/tagesumsatz?date=yyyy-MM-dd&amp;cashRegisterId=</summary>
    [HttpGet("tagesumsatz")]
    [HasPermission(AppPermissions.ReportView)]
    [ProducesResponseType(typeof(PosDailySalesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PosDailySalesDto>> GetTagesumsatz(
        [FromQuery] DateOnly? date = null,
        [FromQuery] Guid? cashRegisterId = null,
        CancellationToken cancellationToken = default)
    {
        if (_tenantAccessor.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return NotFound();

        var summary = await _reports
            .GetDailyAsync(date, cashRegisterId, cancellationToken)
            .ConfigureAwait(false);
        return Ok(summary);
    }
}
