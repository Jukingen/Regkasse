namespace KasseAPI_Final.Services.Reports;

public interface IAccountingExportService
{
    /// <summary>
    /// Writes one booking row per fiscal receipt (CSV or XLSX).
    /// Includes refunds and stornos as signed amounts. Excludes RKSV special receipts.
    /// </summary>
    Task WriteAsync(
        Stream output,
        DateTime fromUtc,
        DateTime toUtc,
        string? format,
        CancellationToken cancellationToken = default);

    /// <summary>Throws <see cref="SalesReportValidationException"/> before the response starts.</summary>
    Task EnsureExportableAsync(
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default);
}
