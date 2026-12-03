namespace KasseAPI_Final.Services.Reports;

public interface IAccountingExportService
{
    /// <summary>
    /// Writes one <c>regkasse-buchungen-v1</c> CSV row per fiscal receipt.
    /// Includes refunds and stornos as signed amounts. Excludes RKSV special receipts.
    /// </summary>
    Task WriteCsvAsync(
        Stream output,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default);
}
