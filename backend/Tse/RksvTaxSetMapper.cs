using System.Globalization;
using System.Text.Json;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Countries.Strategies;

namespace KasseAPI_Final.Tse;

/// <summary>
/// Maps persisted payment tax details to RKSV Betrag-Satz-* gross buckets.
/// Receipt gross comes from <see cref="CartMoneyHelper"/> line amounts; stored
/// <c>TaxDetails</c> values remain summed line VAT for reports.
/// </summary>
public static class RksvTaxSetMapper
{
    private static readonly JsonSerializerOptions PaymentItemJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static RksvTaxSetAmounts MapFromTaxDetailsJson(string? taxDetailsJson, decimal totalAmount)
    {
        var amounts = RksvTaxSetAmounts.Zero;
        if (string.IsNullOrWhiteSpace(taxDetailsJson) || taxDetailsJson == "{}")
        {
            if (totalAmount != 0m)
                return new RksvTaxSetAmounts { Normal = Round2(totalAmount) };
            return amounts;
        }

        try
        {
            using var doc = JsonDocument.Parse(taxDetailsJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return Fallback(totalAmount);

            var buckets = new Dictionary<int, decimal>();
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!int.TryParse(prop.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var taxType))
                    continue;
                if (prop.Value.ValueKind != JsonValueKind.Number)
                    continue;
                buckets[taxType] = prop.Value.GetDecimal();
            }

            if (buckets.Count == 0)
                return Fallback(totalAmount);

            // Signing may pass gross-by-tax-type JSON. Those values already sum to the receipt total.
            // A few cents of drift still counts as gross: stored VAT sums are far below the receipt total.
            if (totalAmount != 0m && ValuesLookLikeGross(buckets, totalAmount))
                return ToTaxSets(buckets);

            // One RKSV rate on the receipt: the bucket gross is the receipt total.
            // Inverse VAT reconstruction is not unique after CartMoneyHelper rounding
            // (3.05 @ 20% → VAT 0.51 → 3.06).
            if (totalAmount != 0m && buckets.Count == 1)
            {
                var taxType = buckets.Keys.First();
                return ToTaxSets(new Dictionary<int, decimal> { [taxType] = Round2(totalAmount) });
            }

            decimal normal = 0, erm1 = 0, erm2 = 0, zero = 0, besonders = 0;
            foreach (var (taxType, taxAmount) in buckets)
            {
                var gross = TaxAmountToGross(taxType, taxAmount);
                AddToBucket(taxType, gross, ref normal, ref erm1, ref erm2, ref zero, ref besonders);
            }

            return Create(normal, erm1, erm2, zero, besonders);
        }
        catch (JsonException)
        {
            return Fallback(totalAmount);
        }
    }

    /// <summary>
    /// Prefer persisted line gross (<see cref="PaymentItem.TotalPrice"/>). Fall back to
    /// <see cref="MapFromTaxDetailsJson"/> when the payment has no items.
    /// </summary>
    public static RksvTaxSetAmounts MapFromPayment(PaymentDetails payment)
    {
        ArgumentNullException.ThrowIfNull(payment);

        if (TryMapFromPaymentItems(payment.PaymentItems, out var fromItems))
            return fromItems;

        var taxDetailsJson = payment.TaxDetails.RootElement.ValueKind == JsonValueKind.Undefined
            ? null
            : payment.TaxDetails.RootElement.GetRawText();
        return MapFromTaxDetailsJson(taxDetailsJson, payment.TotalAmount);
    }

    public static string SerializeSigningTaxDetailsFromTaxSummary(
        IEnumerable<CartMoneyHelper.TaxSummaryLine> taxSummary)
    {
        ArgumentNullException.ThrowIfNull(taxSummary);
        var grossByType = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var line in taxSummary)
        {
            var key = line.TaxType.ToString(CultureInfo.InvariantCulture);
            grossByType[key] = grossByType.TryGetValue(key, out var current)
                ? Round2(current + line.GrossAmount)
                : Round2(line.GrossAmount);
        }

        return JsonSerializer.Serialize(grossByType);
    }

    public static string SerializeSigningTaxDetailsFromLines(IEnumerable<CartMoneyHelper.LineAmounts> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return SerializeSigningTaxDetailsFromTaxSummary(CartMoneyHelper.BuildTaxSummaryFromLines(lines));
    }

    public static string SerializeSigningTaxDetailsFromLineItems(IReadOnlyList<TaxLineItemInput> lineItems)
    {
        ArgumentNullException.ThrowIfNull(lineItems);
        var computed = new List<CartMoneyHelper.LineAmounts>(lineItems.Count);
        foreach (var item in lineItems)
        {
            computed.Add(item switch
            {
                { TaxType: int taxType } =>
                    CartMoneyHelper.ComputeLine(item.UnitPriceGross, item.Quantity, taxType),
                { VatRatePercent: decimal vatRatePercent } =>
                    CartMoneyHelper.ComputeLine(item.UnitPriceGross, item.Quantity, vatRatePercent),
                _ => throw new ArgumentException(
                    "Line item must carry either a tax type or a VAT percent.",
                    nameof(lineItems)),
            });
        }

        return SerializeSigningTaxDetailsFromLines(computed);
    }

    public static string SerializeSigningTaxDetailsFromPaymentItems(IEnumerable<PaymentItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var grossByType = new Dictionary<int, decimal>();
        foreach (var item in items)
            AddGross(grossByType, item.TaxType, item.TotalPrice);

        return SerializeGrossDictionary(grossByType);
    }

    /// <summary>
    /// Gross JSON for signing from persisted lines. Falls back to stored VAT
    /// <c>TaxDetails</c> when the payment has no items.
    /// </summary>
    public static string SerializeSigningTaxDetailsFromPayment(PaymentDetails payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (TryMapFromPaymentItems(payment.PaymentItems, out _))
        {
            var items = JsonSerializer.Deserialize<List<PaymentItem>>(
                payment.PaymentItems.RootElement.GetRawText(),
                PaymentItemJsonOptions) ?? [];
            return SerializeSigningTaxDetailsFromPaymentItems(items);
        }

        return payment.TaxDetails.RootElement.ValueKind == JsonValueKind.Undefined
            ? "{}"
            : payment.TaxDetails.RootElement.GetRawText();
    }

    public static string SerializeSigningTaxDetailsFromPaymentItemDocuments(
        IEnumerable<JsonDocument> paymentItemsDocuments)
    {
        ArgumentNullException.ThrowIfNull(paymentItemsDocuments);
        var items = new List<PaymentItem>();
        foreach (var document in paymentItemsDocuments)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                continue;
            var parsed = JsonSerializer.Deserialize<List<PaymentItem>>(
                document.RootElement.GetRawText(),
                PaymentItemJsonOptions);
            if (parsed != null)
                items.AddRange(parsed);
        }

        return SerializeSigningTaxDetailsFromPaymentItems(items);
    }

    private static bool TryMapFromPaymentItems(JsonDocument? paymentItems, out RksvTaxSetAmounts amounts)
    {
        amounts = RksvTaxSetAmounts.Zero;
        if (paymentItems == null || paymentItems.RootElement.ValueKind != JsonValueKind.Array)
            return false;

        List<PaymentItem>? items;
        try
        {
            items = JsonSerializer.Deserialize<List<PaymentItem>>(
                paymentItems.RootElement.GetRawText(),
                PaymentItemJsonOptions);
        }
        catch (JsonException)
        {
            return false;
        }

        if (items == null || items.Count == 0)
            return false;

        var grossByType = new Dictionary<int, decimal>();
        foreach (var item in items)
            AddGross(grossByType, item.TaxType, item.TotalPrice);

        amounts = ToTaxSets(grossByType);
        return true;
    }

    private static bool ValuesLookLikeGross(Dictionary<int, decimal> buckets, decimal totalAmount)
    {
        var sum = Round2(buckets.Values.Sum());
        var total = Round2(totalAmount);
        if (sum == total)
            return true;

        // Mixed VAT JSON sums to roughly 10–20% of gross, so a small absolute gap still means gross.
        var tolerance = 0.02m * Math.Max(1, buckets.Count);
        return Math.Abs(sum - total) <= tolerance && Math.Abs(sum) >= Math.Abs(total) * 0.5m;
    }

    private static RksvTaxSetAmounts ToTaxSets(Dictionary<int, decimal> grossByType)
    {
        decimal normal = 0, erm1 = 0, erm2 = 0, zero = 0, besonders = 0;
        foreach (var (taxType, gross) in grossByType)
            AddToBucket(taxType, gross, ref normal, ref erm1, ref erm2, ref zero, ref besonders);
        return Create(normal, erm1, erm2, zero, besonders);
    }

    private static void AddToBucket(
        int taxType,
        decimal gross,
        ref decimal normal,
        ref decimal erm1,
        ref decimal erm2,
        ref decimal zero,
        ref decimal besonders)
    {
        switch (taxType)
        {
            case TaxTypes.Standard:
                normal += gross;
                break;
            case TaxTypes.Reduced:
                erm1 += gross;
                break;
            case TaxTypes.Special:
                erm2 += gross;
                break;
            case TaxTypes.ZeroRate:
                zero += gross;
                break;
            default:
                besonders += gross;
                break;
        }
    }

    private static void AddGross(Dictionary<int, decimal> grossByType, int taxType, decimal lineGross)
    {
        grossByType[taxType] = grossByType.TryGetValue(taxType, out var current)
            ? current + lineGross
            : lineGross;
    }

    private static string SerializeGrossDictionary(Dictionary<int, decimal> grossByType)
    {
        var payload = grossByType.ToDictionary(
            kv => kv.Key.ToString(CultureInfo.InvariantCulture),
            kv => Round2(kv.Value),
            StringComparer.Ordinal);
        return JsonSerializer.Serialize(payload);
    }

    private static RksvTaxSetAmounts Create(
        decimal normal,
        decimal erm1,
        decimal erm2,
        decimal zero,
        decimal besonders) =>
        new()
        {
            Normal = Round2(normal),
            Ermaessigt1 = Round2(erm1),
            Ermaessigt2 = Round2(erm2),
            Null = Round2(zero),
            Besonders = Round2(besonders),
        };

    private static RksvTaxSetAmounts Fallback(decimal totalAmount) =>
        totalAmount == 0m
            ? RksvTaxSetAmounts.Zero
            : new RksvTaxSetAmounts { Normal = Round2(totalAmount) };

    private static decimal TaxAmountToGross(int taxType, decimal taxAmount)
    {
        if (taxAmount == 0m)
            return 0m;
        var rate = TaxTypes.GetTaxRate(taxType);
        if (rate <= 0m)
            return Round2(taxAmount);
        return Round2(taxAmount * (100m + rate) / rate);
    }

    private static decimal Round2(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
