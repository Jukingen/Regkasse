using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Time;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Reports;

/// <summary>
/// Product-level sales rollup from <c>payment_details.PaymentItems</c>.
/// Normal sales only: refunds, stornos, and RKSV special receipts are excluded.
/// </summary>
public sealed class SalesDetailedReportService : ISalesDetailedReportService
{
    public const string UnitemizedName = "Ohne Positionen";
    public const string UnknownProductName = "Unbekannt";
    public const string UncategorizedName = "Ohne Kategorie";

    private static readonly JsonSerializerOptions ItemJson = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    internal static readonly string[] ExportHeaders =
    [
        "Datum",
        "Produkt",
        "Menge",
        "Brutto",
        "Netto",
        "MwSt",
        "MwSt-Satz",
    ];

    private static readonly CultureInfo DeAt = CultureInfo.GetCultureInfo("de-AT");

    private readonly AppDbContext _db;

    public SalesDetailedReportService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<SalesDetailedReportDto> GetAsync(
        DateTime fromUtc,
        DateTime toUtc,
        string? groupBy,
        Guid? cashRegisterId,
        int maxGroups,
        CancellationToken cancellationToken = default)
    {
        var normalizedGroup = NormalizeGroup(groupBy);
        var from = FiscalPaymentReportQuery.AsUtc(fromUtc);
        var to = FiscalPaymentReportQuery.AsUtc(toUtc);
        FiscalPaymentReportQuery.EnsureRange(from, to);

        var loaded = await LoadAsync(from, to, cashRegisterId, includeReversals: false, cancellationToken)
            .ConfigureAwait(false);
        var rows = Aggregate(loaded.Lines, normalizedGroup);
        if (rows.Count > maxGroups)
        {
            throw new SalesReportValidationException(
                "REPORT_TOO_LARGE",
                $"The report has {rows.Count} groups, which exceeds the limit of {maxGroups}.");
        }

        return new SalesDetailedReportDto
        {
            FromUtc = from,
            ToUtc = to,
            GroupBy = normalizedGroup,
            Rows = rows,
            Totals = new SalesDetailedTotalsDto
            {
                ReceiptCount = loaded.ReceiptCount,
                Quantity = FiscalPaymentReportQuery.Round2(rows.Sum(r => r.Quantity)),
                Gross = FiscalPaymentReportQuery.Round2(rows.Sum(r => r.Gross)),
                Net = FiscalPaymentReportQuery.Round2(rows.Sum(r => r.Net)),
                Vat = FiscalPaymentReportQuery.Round2(rows.Sum(r => r.Vat)),
            },
        };
    }

    public async Task WriteExportAsync(
        Stream output,
        DateTime fromUtc,
        DateTime toUtc,
        string? groupBy,
        string? format,
        Guid? cashRegisterId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        var kind = NormalizeFormat(format);
        var report = await GetAsync(
                fromUtc,
                toUtc,
                groupBy,
                cashRegisterId,
                FiscalPaymentReportQuery.MaxExportRows,
                cancellationToken)
            .ConfigureAwait(false);

        if (kind == "xlsx")
        {
            await StreamingXlsxWriter.WriteAsync(
                    output,
                    ExportHeaders,
                    StreamExportRows(report.Rows, cancellationToken),
                    cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await using var writer = new StreamWriter(
            output,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
            bufferSize: 16 * 1024,
            leaveOpen: true);
        await writer.WriteLineAsync(string.Join(';', ExportHeaders)).ConfigureAwait(false);
        await foreach (var row in StreamExportRows(report.Rows, cancellationToken).ConfigureAwait(false))
        {
            await writer.WriteLineAsync(string.Join(';', new[]
            {
                row[0],
                Csv(row[1]),
                row[2],
                row[3],
                row[4],
                row[5],
                row[6],
            })).ConfigureAwait(false);
        }

        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<PosDailySalesDto> GetDailyAsync(
        DateOnly? viennaDate,
        Guid? cashRegisterId,
        CancellationToken cancellationToken = default)
    {
        var day = viennaDate ?? DateOnly.FromDateTime(PostgreSqlUtcDateTime.GetViennaTodayCalendarMidnightUnspecified());
        var (fromUtc, toUtc) = PostgreSqlUtcDateTime.AustriaLocalCalendarDayToUtcRange(
            PostgreSqlUtcDateTime.ViennaCalendarDateMidnightUnspecified(day.Year, day.Month, day.Day));

        var loaded = await LoadAsync(fromUtc, toUtc, cashRegisterId, includeReversals: false, cancellationToken)
            .ConfigureAwait(false);
        var products = Aggregate(loaded.Lines, SalesReportGroupBy.Product)
            .OrderByDescending(row => row.Gross)
            .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToList();

        return new PosDailySalesDto
        {
            BusinessDate = day,
            TotalSales = FiscalPaymentReportQuery.Round2(loaded.HeaderGross),
            ReceiptCount = loaded.ReceiptCount,
            TopProducts = products,
            VatBreakdown = AggregateVat(loaded.Lines),
        };
    }

    private async Task<LoadedSales> LoadAsync(
        DateTime fromUtc,
        DateTime toUtc,
        Guid? cashRegisterId,
        bool includeReversals,
        CancellationToken cancellationToken)
    {
        var payments = await FiscalPaymentReportQuery
            .Scoped(_db, fromUtc, toUtc, cashRegisterId, includeReversals)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var productIds = new HashSet<Guid>();
        var parsed = new List<(PaymentDetails Payment, List<PaymentItem> Items)>(payments.Count);
        foreach (var payment in payments)
        {
            var items = ReadItems(payment.PaymentItems);
            if (items.Count == 0)
            {
                items.Add(new PaymentItem
                {
                    ProductId = Guid.Empty,
                    ProductName = UnitemizedName,
                    Quantity = 1,
                    TotalPrice = payment.TotalAmount,
                    TaxAmount = payment.TaxAmount,
                    LineNet = payment.TotalAmount - payment.TaxAmount,
                    TaxType = InferTaxType(payment),
                });
            }

            foreach (var item in items)
            {
                if (item.ProductId != Guid.Empty)
                    productIds.Add(item.ProductId);
            }

            parsed.Add((payment, items));
        }

        var categories = await LoadCategoriesAsync(productIds, cancellationToken).ConfigureAwait(false);
        var lines = new List<SaleLine>(parsed.Count);
        decimal headerGross = 0m;
        foreach (var (payment, items) in parsed)
        {
            headerGross += payment.TotalAmount;
            var businessDate = ViennaDate(payment.CreatedAt);
            foreach (var item in items)
            {
                var name = string.IsNullOrWhiteSpace(item.ProductName) ? UnknownProductName : item.ProductName.Trim();
                var category = item.ProductId != Guid.Empty && categories.TryGetValue(item.ProductId, out var categoryName)
                    ? categoryName
                    : UncategorizedName;
                var gross = item.TotalPrice;
                var vat = item.TaxAmount;
                var net = item.LineNet == 0m && vat != 0m ? gross - vat : item.LineNet;

                lines.Add(new SaleLine(
                    item.ProductId,
                    name,
                    category,
                    item.Quantity,
                    gross,
                    net,
                    vat,
                    item.TaxType,
                    businessDate));
            }
        }

        return new LoadedSales(lines, payments.Count, headerGross);
    }

    private async Task<Dictionary<Guid, string>> LoadCategoriesAsync(
        HashSet<Guid> productIds,
        CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
            return new Dictionary<Guid, string>();

        var ids = productIds.ToList();
        var products = await _db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.CategoryId, p.Category })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var categoryIds = products.Select(p => p.CategoryId).Where(id => id != Guid.Empty).Distinct().ToList();
        var categoryNames = categoryIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.Categories.AsNoTracking()
                .Where(c => categoryIds.Contains(c.Id))
                .Select(c => new { c.Id, c.Name })
                .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken)
                .ConfigureAwait(false);

        var map = new Dictionary<Guid, string>(products.Count);
        foreach (var product in products)
        {
            if (product.CategoryId != Guid.Empty
                && categoryNames.TryGetValue(product.CategoryId, out var name)
                && !string.IsNullOrWhiteSpace(name))
            {
                map[product.Id] = name.Trim();
            }
            else if (!string.IsNullOrWhiteSpace(product.Category))
            {
                map[product.Id] = product.Category.Trim();
            }
            else
            {
                map[product.Id] = UncategorizedName;
            }
        }

        return map;
    }

    private static List<SalesDetailedRowDto> Aggregate(IReadOnlyList<SaleLine> lines, string groupBy)
    {
        var buckets = new Dictionary<string, MutableGroup>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            string key;
            string name;
            string? productName = null;
            DateOnly? date = null;
            if (groupBy == SalesReportGroupBy.Category)
            {
                name = line.CategoryName;
                key = "cat:" + name;
            }
            else if (groupBy == SalesReportGroupBy.Day)
            {
                date = line.BusinessDate;
                name = line.BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                key = "day:" + name;
            }
            else
            {
                name = line.ProductName;
                productName = name;
                key = line.ProductId == Guid.Empty ? "name:" + name : "id:" + line.ProductId.ToString("N");
            }

            if (!buckets.TryGetValue(key, out var group))
            {
                group = new MutableGroup(name, productName, date);
                buckets[key] = group;
            }

            group.Quantity += line.Quantity;
            group.Gross += line.Gross;
            group.Net += line.Net;
            group.Vat += line.Vat;
            group.NoteTax(line.TaxType);
        }

        IEnumerable<MutableGroup> ordered = groupBy == SalesReportGroupBy.Day
            ? buckets.Values.OrderBy(g => g.Date)
            : buckets.Values.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase);

        return ordered.Select(g => new SalesDetailedRowDto
        {
            Name = g.Name,
            ProductName = g.ProductName,
            Quantity = g.Quantity,
            Gross = FiscalPaymentReportQuery.Round2(g.Gross),
            Net = FiscalPaymentReportQuery.Round2(g.Net),
            Vat = FiscalPaymentReportQuery.Round2(g.Vat),
            VatRate = g.TaxType is int taxType ? TaxTypes.GetTaxRate(taxType) : null,
            Date = g.Date,
        }).ToList();
    }

    private static List<PosVatBreakdownDto> AggregateVat(IReadOnlyList<SaleLine> lines)
    {
        var buckets = new Dictionary<int, (decimal Net, decimal Vat, decimal Gross)>();
        foreach (var line in lines)
        {
            var current = buckets.GetValueOrDefault(line.TaxType);
            buckets[line.TaxType] = (current.Net + line.Net, current.Vat + line.Vat, current.Gross + line.Gross);
        }

        return buckets
            .OrderBy(pair => pair.Key)
            .Select(pair => new PosVatBreakdownDto
            {
                RateLabel = RateLabel(pair.Key),
                Net = FiscalPaymentReportQuery.Round2(pair.Value.Net),
                Vat = FiscalPaymentReportQuery.Round2(pair.Value.Vat),
                Gross = FiscalPaymentReportQuery.Round2(pair.Value.Gross),
            })
            .ToList();
    }

    internal static string RateLabel(int taxType) =>
        taxType switch
        {
            TaxTypes.Standard => "20%",
            TaxTypes.Reduced => "10%",
            TaxTypes.Special => "13%",
            TaxTypes.ZeroRate => "0%",
            TaxTypes.ReducedNew => "4.9%",
            _ => "other",
        };

    private static int InferTaxType(PaymentDetails payment)
    {
        var buckets = FiscalPaymentReportQuery.ReadTaxBuckets(payment.TaxDetails);
        if (buckets.Count == 1)
            return buckets.Keys.First();
        return payment.TaxAmount == 0m ? TaxTypes.ZeroRate : TaxTypes.Standard;
    }

    private static DateOnly ViennaDate(DateTime createdAt)
    {
        var utc = PostgreSqlUtcDateTime.InstantToPersistUtc(createdAt);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, PostgreSqlUtcDateTime.AustriaTimeZone);
        return DateOnly.FromDateTime(local);
    }

    private static List<PaymentItem> ReadItems(JsonDocument? document)
    {
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Array)
            return new List<PaymentItem>();

        try
        {
            return JsonSerializer.Deserialize<List<PaymentItem>>(document.RootElement.GetRawText(), ItemJson)
                ?? new List<PaymentItem>();
        }
        catch (JsonException)
        {
            return new List<PaymentItem>();
        }
    }

    private static string NormalizeGroup(string? groupBy)
    {
        if (!SalesReportGroupBy.TryNormalize(groupBy, out var normalized))
        {
            throw new SalesReportValidationException(
                "INVALID_GROUP",
                "groupBy must be product, category, or day.");
        }

        return normalized;
    }

    internal static string NormalizeFormat(string? format)
    {
        var kind = string.IsNullOrWhiteSpace(format) ? "csv" : format.Trim().ToLowerInvariant();
        if (kind is not ("csv" or "xlsx"))
        {
            throw new SalesReportValidationException(
                "INVALID_FORMAT",
                "format must be csv or xlsx.");
        }

        return kind;
    }

    private static async IAsyncEnumerable<string[]> StreamExportRows(
        IReadOnlyList<SalesDetailedRowDto> rows,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isDay = row.Date is not null;
            yield return
            [
                isDay ? row.Date!.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : string.Empty,
                isDay ? string.Empty : row.Name,
                row.Quantity.ToString("0.###", DeAt),
                Money(row.Gross),
                Money(row.Net),
                Money(row.Vat),
                row.VatRate?.ToString("0.##", DeAt) ?? string.Empty,
            ];
            await Task.Yield();
        }
    }

    private static string Money(decimal value) =>
        FiscalPaymentReportQuery.Round2(value).ToString("0.00", DeAt);

    private static string Csv(string value)
    {
        var safe = value.Length > 0 && value[0] is '=' or '+' or '@' or '\t'
            ? "'" + value
            : value;
        if (safe.Contains(';') || safe.Contains('"') || safe.Contains('\n') || safe.Contains('\r'))
            return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        return safe;
    }

    private sealed class MutableGroup
    {
        public MutableGroup(string name, string? productName, DateOnly? date)
        {
            Name = name;
            ProductName = productName;
            Date = date;
        }

        public string Name { get; }
        public string? ProductName { get; }
        public DateOnly? Date { get; }
        public decimal Quantity { get; set; }
        public decimal Gross { get; set; }
        public decimal Net { get; set; }
        public decimal Vat { get; set; }
        public int? TaxType { get; private set; }
        private bool _mixedTax;

        public void NoteTax(int taxType)
        {
            if (_mixedTax)
                return;

            if (TaxType is null)
            {
                TaxType = taxType;
                return;
            }

            if (TaxType != taxType)
            {
                TaxType = null;
                _mixedTax = true;
            }
        }
    }

    private readonly record struct SaleLine(
        Guid ProductId,
        string ProductName,
        string CategoryName,
        decimal Quantity,
        decimal Gross,
        decimal Net,
        decimal Vat,
        int TaxType,
        DateOnly BusinessDate);

    private sealed record LoadedSales(IReadOnlyList<SaleLine> Lines, int ReceiptCount, decimal HeaderGross);
}
