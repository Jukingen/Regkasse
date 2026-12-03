using KasseAPI_Final.DTOs;

namespace KasseAPI_Final.Services.Reports;

public interface ISalesDetailedReportService
{
    Task<SalesDetailedReportDto> GetAsync(
        DateTime fromUtc,
        DateTime toUtc,
        string? groupBy,
        Guid? cashRegisterId,
        int maxGroups,
        CancellationToken cancellationToken = default);

    Task WriteExportAsync(
        Stream output,
        DateTime fromUtc,
        DateTime toUtc,
        string? groupBy,
        string? format,
        Guid? cashRegisterId,
        CancellationToken cancellationToken = default);

    Task<PosDailySalesDto> GetDailyAsync(
        DateOnly? viennaDate,
        Guid? cashRegisterId,
        CancellationToken cancellationToken = default);
}
