namespace KasseAPI_Final.DTOs;

public static class SalesReportGroupBy
{
    public const string Product = "product";
    public const string Category = "category";
    public const string Day = "day";

    public static bool TryNormalize(string? raw, out string groupBy)
    {
        groupBy = string.IsNullOrWhiteSpace(raw) ? Product : raw.Trim().ToLowerInvariant();
        return groupBy is Product or Category or Day;
    }
}

/// <summary>Product, category, or Vienna-day sales rollup. Display only; not an RKSV payload.</summary>
public sealed class SalesDetailedReportDto
{
    public DateTime FromUtc { get; init; }

    public DateTime ToUtc { get; init; }

    public string GroupBy { get; init; } = SalesReportGroupBy.Product;

    public IReadOnlyList<SalesDetailedRowDto> Rows { get; init; } = Array.Empty<SalesDetailedRowDto>();

    public SalesDetailedTotalsDto Totals { get; init; } = new();
}

public sealed class SalesDetailedRowDto
{
    /// <summary>Product name, category name, or Vienna calendar date (<c>yyyy-MM-dd</c>).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Set when <see cref="SalesDetailedReportDto.GroupBy"/> is <c>product</c>.</summary>
    public string? ProductName { get; init; }

    public decimal Quantity { get; init; }

    public decimal Gross { get; init; }

    public decimal Net { get; init; }

    public decimal Vat { get; init; }

    /// <summary>Percent (20, 10, 13, 0, 4.9) when every line in the group shares one tax type. Null when rates are mixed.</summary>
    public decimal? VatRate { get; init; }

    /// <summary>Vienna business date. Set for <c>groupBy=day</c>; otherwise null.</summary>
    public DateOnly? Date { get; init; }
}

public sealed class SalesDetailedTotalsDto
{
    public int ReceiptCount { get; init; }

    public decimal Quantity { get; init; }

    public decimal Gross { get; init; }

    public decimal Net { get; init; }

    public decimal Vat { get; init; }
}

/// <summary>On-demand POS day summary for the current tenant (optional cash register).</summary>
public sealed class PosDailySalesDto
{
    public DateOnly BusinessDate { get; init; }

    public decimal TotalSales { get; init; }

    public int ReceiptCount { get; init; }

    public IReadOnlyList<SalesDetailedRowDto> TopProducts { get; init; } = Array.Empty<SalesDetailedRowDto>();

    public IReadOnlyList<PosVatBreakdownDto> VatBreakdown { get; init; } = Array.Empty<PosVatBreakdownDto>();
}

public sealed class PosVatBreakdownDto
{
    public string RateLabel { get; init; } = string.Empty;

    public decimal Net { get; init; }

    public decimal Vat { get; init; }

    public decimal Gross { get; init; }
}
