using KasseAPI_Final.Authorization;
using KasseAPI_Final.Services.Reports;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>
/// Receipt-level booking file for BMD and RZL import assistants.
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

    /// <summary>GET /api/admin/accounting/export?fromUtc=&amp;toUtc=&amp;format=csv|xlsx</summary>
    [HttpGet("export")]
    [HasPermission(AppPermissions.ReportExport)]
    [Produces("text/csv", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Export(
        [FromQuery] DateTime fromUtc,
        [FromQuery] DateTime toUtc,
        [FromQuery] string format = "csv",
        CancellationToken cancellationToken = default)
    {
        if (_tenantAccessor.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return NotFound();

        string kind;
        try
        {
            kind = AccountingExportService.NormalizeFormat(format);
            await _export.EnsureExportableAsync(fromUtc, toUtc, cancellationToken).ConfigureAwait(false);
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
            $"buchungen-{stamp}.{extension}",
            (stream, token) => _export.WriteAsync(stream, fromUtc, toUtc, kind, token));
    }
}
