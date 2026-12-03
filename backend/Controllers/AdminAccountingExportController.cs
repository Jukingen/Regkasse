using KasseAPI_Final.Authorization;
using KasseAPI_Final.Services.Reports;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>
/// Receipt-level booking CSV (<c>regkasse-buchungen-v1</c>) for BMD and RZL import assistants.
/// See docs/ACCOUNTING_EXPORT.md.
/// </summary>
[Authorize]
[ApiController]
[Route("api/admin/accounting")]
public sealed class AdminAccountingExportController : ControllerBase
{
    private readonly IAccountingExportService _export;
    private readonly ICurrentTenantAccessor _tenantAccessor;

    public AdminAccountingExportController(
        IAccountingExportService export,
        ICurrentTenantAccessor tenantAccessor)
    {
        _export = export;
        _tenantAccessor = tenantAccessor;
    }

    /// <summary>GET /api/admin/accounting/export?fromUtc=&amp;toUtc=&amp;format=csv</summary>
    [HttpGet("export")]
    [HasPermission(AppPermissions.ReportExport)]
    [Produces("text/csv")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Export(
        [FromQuery] DateTime fromUtc,
        [FromQuery] DateTime toUtc,
        [FromQuery] string format = "csv",
        CancellationToken cancellationToken = default)
    {
        if (_tenantAccessor.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return NotFound();

        if (!string.Equals(format?.Trim(), "csv", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new
            {
                message = "format must be csv.",
                code = "INVALID_FORMAT",
            });
        }

        try
        {
            FiscalPaymentReportQuery.EnsureRange(
                FiscalPaymentReportQuery.AsUtc(fromUtc),
                FiscalPaymentReportQuery.AsUtc(toUtc));
        }
        catch (SalesReportValidationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        return new ReportFileStreamResult(
            "text/csv; charset=utf-8",
            $"buchungen-{stamp}.csv",
            (stream, _) => _export.WriteCsvAsync(stream, fromUtc, toUtc, cancellationToken));
    }
}
