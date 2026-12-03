using KasseAPI_Final.Authorization;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Services.Reports;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>Product, category, and Vienna-day sales report. Display only; not an RKSV payload.</summary>
[Authorize]
[ApiController]
[Route("api/admin/reports")]
[Produces("application/json")]
public sealed class AdminSalesDetailedReportController : ControllerBase
{
    private readonly ISalesDetailedReportService _reports;
    private readonly ICurrentTenantAccessor _tenantAccessor;

    public AdminSalesDetailedReportController(
        ISalesDetailedReportService reports,
        ICurrentTenantAccessor tenantAccessor)
    {
        _reports = reports;
        _tenantAccessor = tenantAccessor;
    }

    /// <summary>GET /api/admin/reports/sales-detailed?fromUtc=&amp;toUtc=&amp;groupBy=product|category|day</summary>
    [HttpGet("sales-detailed")]
    [HasPermission(AppPermissions.ReportView)]
    [ProducesResponseType(typeof(SalesDetailedReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SalesDetailedReportDto>> Get(
        [FromQuery] DateTime fromUtc,
        [FromQuery] DateTime toUtc,
        [FromQuery] string? groupBy = SalesReportGroupBy.Product,
        [FromQuery] Guid? cashRegisterId = null,
        CancellationToken cancellationToken = default)
    {
        if (!HasTenant())
            return NotFound();

        try
        {
            var report = await _reports.GetAsync(
                    fromUtc,
                    toUtc,
                    groupBy,
                    cashRegisterId,
                    FiscalPaymentReportQuery.MaxJsonGroups,
                    cancellationToken)
                .ConfigureAwait(false);
            return Ok(report);
        }
        catch (SalesReportValidationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    /// <summary>GET /api/admin/reports/sales-detailed/export?format=csv|xlsx</summary>
    [HttpGet("sales-detailed/export")]
    [HasPermission(AppPermissions.ReportExport)]
    [Produces("text/csv", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Export(
        [FromQuery] DateTime fromUtc,
        [FromQuery] DateTime toUtc,
        [FromQuery] string? groupBy = SalesReportGroupBy.Product,
        [FromQuery] string? format = "csv",
        [FromQuery] Guid? cashRegisterId = null,
        CancellationToken cancellationToken = default)
    {
        if (!HasTenant())
            return NotFound();

        string kind;
        try
        {
            kind = SalesDetailedReportService.NormalizeFormat(format);
            if (!SalesReportGroupBy.TryNormalize(groupBy, out _))
            {
                throw new SalesReportValidationException(
                    "INVALID_GROUP",
                    "groupBy must be product, category, or day.");
            }

            FiscalPaymentReportQuery.EnsureRange(
                FiscalPaymentReportQuery.AsUtc(fromUtc),
                FiscalPaymentReportQuery.AsUtc(toUtc));
        }
        catch (SalesReportValidationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        var extension = kind == "xlsx" ? "xlsx" : "csv";
        var contentType = kind == "xlsx"
            ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
            : "text/csv; charset=utf-8";

        return new ReportFileStreamResult(
            contentType,
            $"sales-detailed-{stamp}.{extension}",
            (stream, token) => _reports.WriteExportAsync(
                stream, fromUtc, toUtc, groupBy, kind, cashRegisterId, token));
    }

    private bool HasTenant() =>
        _tenantAccessor.TenantId is { } tenantId && tenantId != Guid.Empty;
}
