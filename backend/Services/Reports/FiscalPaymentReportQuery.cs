using System.Globalization;
using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Reports;

/// <summary>
/// Tenant-scoped <c>payment_details</c> reads for display reports.
/// Cash-register existence is required so a row whose register is hidden by the tenant filter is excluded.
/// Does not read or write TSE payloads.
/// </summary>
internal static class FiscalPaymentReportQuery
{
    public const int MaxJsonGroups = 10_000;
    public const int MaxExportRows = 100_000;
    public const int MaxRangeDays = 366;

    public static IQueryable<PaymentDetails> Scoped(
        AppDbContext db,
        DateTime fromUtcInclusive,
        DateTime toUtcExclusive,
        Guid? cashRegisterId,
        bool includeReversals)
    {
        var query = db.PaymentDetails.AsNoTracking()
            .Where(p =>
                p.IsActive
                && (p.RksvSpecialReceiptKind == null || p.RksvSpecialReceiptKind == "")
                && p.CreatedAt >= fromUtcInclusive
                && p.CreatedAt < toUtcExclusive);

        if (!includeReversals)
            query = query.Where(p => !p.IsRefund && !p.IsStorno);

        if (cashRegisterId is { } registerId && registerId != Guid.Empty)
        {
            query = query.Where(p =>
                p.CashRegisterId == registerId
                && db.CashRegisters.Any(r => r.Id == registerId));
        }
        else
        {
            query = query.Where(p => db.CashRegisters.Any(r => r.Id == p.CashRegisterId));
        }

        return query;
    }

    public static void EnsureRange(DateTime fromUtc, DateTime toUtc)
    {
        if (fromUtc == default || toUtc == default)
        {
            throw new SalesReportValidationException(
                "INVALID_RANGE",
                "fromUtc and toUtc are required.");
        }

        if (toUtc <= fromUtc)
        {
            throw new SalesReportValidationException(
                "INVALID_RANGE",
                "toUtc must be after fromUtc.");
        }

        if (toUtc - fromUtc > TimeSpan.FromDays(MaxRangeDays))
        {
            throw new SalesReportValidationException(
                "RANGE_TOO_LARGE",
                $"The range must not exceed {MaxRangeDays} days.");
        }
    }

    public static DateTime AsUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };

    public static Dictionary<int, decimal> ReadTaxBuckets(JsonDocument? taxDetails)
    {
        var buckets = new Dictionary<int, decimal>();
        if (taxDetails is null || taxDetails.RootElement.ValueKind != JsonValueKind.Object)
            return buckets;

        foreach (var prop in taxDetails.RootElement.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Number || !prop.Value.TryGetDecimal(out var amount))
                continue;

            if (!int.TryParse(prop.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var taxType))
                continue;

            if (taxType is not (TaxTypes.Standard or TaxTypes.Reduced or TaxTypes.Special or TaxTypes.ZeroRate or TaxTypes.ReducedNew))
                continue;

            buckets[taxType] = buckets.GetValueOrDefault(taxType) + amount;
        }

        return buckets;
    }

    public static decimal Round2(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
