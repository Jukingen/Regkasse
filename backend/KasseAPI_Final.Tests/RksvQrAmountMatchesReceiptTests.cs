using System.Globalization;
using System.Text.Json;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Countries;
using KasseAPI_Final.Rksv;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Countries;
using KasseAPI_Final.Services.Countries.Strategies;
using KasseAPI_Final.Services.Countries.Strategies.Austria;
using KasseAPI_Final.Tse;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// RKSV QR Betrag-Satz amounts must equal the receipt gross totals produced by
/// <see cref="CartMoneyHelper"/>. Payment tender (cash / card / mixed) is not part of the QR payload.
/// </summary>
public sealed class RksvQrAmountMatchesReceiptTests
{
    private static readonly byte[] DevAesKey = new SoftwareTseKeyProvider().GetTurnoverCounterAesKeyBytes()!;
    private static readonly AustriaTaxStrategy TaxStrategy = new();
    private static readonly ICountryProfileRegistry Registry = new CountryProfileRegistry();

    public static TheoryData<string, string, TaxLineItemInput[]> Sales() => new()
    {
        {
            "cash",
            "0",
            [TaxLineItemInput.FromTaxType(3.05m, 1, TaxTypes.Standard)]
        },
        {
            "card",
            "1",
            [TaxLineItemInput.FromTaxType(3.05m, 1, TaxTypes.Standard)]
        },
        {
            "mixed-tender-mixed-vat",
            "split",
            [
                TaxLineItemInput.FromTaxType(3.05m, 1, TaxTypes.Standard),
                TaxLineItemInput.FromTaxType(6.90m, 1, TaxTypes.Reduced),
                TaxLineItemInput.FromTaxType(0.99m, 3, TaxTypes.Standard),
            ]
        },
        {
            "cash-reduced-rounding",
            "0",
            [TaxLineItemInput.FromTaxType(6.90m, 1, TaxTypes.Reduced)]
        },
        {
            "card-zero-rate",
            "1",
            [TaxLineItemInput.FromTaxType(4.00m, 1, TaxTypes.ZeroRate)]
        },
    };

    [Theory]
    [MemberData(nameof(Sales))]
    public void QrTaxBuckets_EqualReceiptGross_ForCashCardAndMixed(
        string scenario,
        string paymentMethodRaw,
        TaxLineItemInput[] lines)
    {
        _ = scenario;
        _ = paymentMethodRaw;

        var tax = TaxStrategy.CalculateTax(lines, Context());
        var receiptGross = tax.Totals.TotalGross;
        var signingJson = RksvTaxSetMapper.SerializeSigningTaxDetailsFromTaxSummary(tax.TaxSummary);
        var taxSets = RksvTaxSetMapper.MapFromTaxDetailsJson(signingJson, receiptGross);

        Assert.Equal(receiptGross, taxSets.TotalGross);
        foreach (var summary in tax.TaxSummary)
            Assert.Equal(summary.GrossAmount, BucketFor(taxSets, summary.TaxType));

        var qr = BuildQr(taxSets);
        var parsed = RksvQrParser.ParseOrThrow(qr);
        Assert.Equal(FormatQrAmount(taxSets.Normal), parsed.TaxBuckets[0].Amount);
        Assert.Equal(FormatQrAmount(taxSets.Ermaessigt1), parsed.TaxBuckets[1].Amount);
        Assert.Equal(FormatQrAmount(taxSets.Ermaessigt2), parsed.TaxBuckets[2].Amount);
        Assert.Equal(FormatQrAmount(taxSets.Null), parsed.TaxBuckets[3].Amount);
        Assert.Equal(FormatQrAmount(taxSets.Besonders), parsed.TaxBuckets[4].Amount);

        var qrGross = parsed.TaxBuckets.Sum(b =>
            decimal.Parse(b.Amount.Replace(',', '.'), CultureInfo.InvariantCulture));
        Assert.Equal(receiptGross, qrGross);
    }

    [Fact]
    public void StoredVatJson_Standard305_MapsToReceiptGross_NotInverseVat()
    {
        var line = CartMoneyHelper.ComputeLine(3.05m, 1, TaxTypes.Standard);
        Assert.Equal(3.05m, line.LineGross);
        Assert.Equal(0.51m, line.LineTax);

        var storedVatJson = """{"1":0.51}""";
        var taxSets = RksvTaxSetMapper.MapFromTaxDetailsJson(storedVatJson, line.LineGross);

        Assert.Equal(3.05m, taxSets.Normal);
        Assert.Equal(3.05m, taxSets.TotalGross);
        Assert.NotEqual(3.06m, taxSets.Normal);
    }

    [Fact]
    public void PaymentItems_MixedVat_MapToReceiptLineGross()
    {
        var items = new List<PaymentItem>
        {
            Item(3.05m, TaxTypes.Standard),
            Item(6.90m, TaxTypes.Reduced),
        };
        var payment = new PaymentDetails
        {
            TotalAmount = 9.95m,
            TaxDetails = JsonDocument.Parse("""{"1":0.51,"2":0.63}"""),
            PaymentItems = JsonDocument.Parse(JsonSerializer.Serialize(items)),
        };

        var taxSets = RksvTaxSetMapper.MapFromPayment(payment);
        Assert.Equal(3.05m, taxSets.Normal);
        Assert.Equal(6.90m, taxSets.Ermaessigt1);
        Assert.Equal(9.95m, taxSets.TotalGross);
    }

    private static PaymentItem Item(decimal gross, int taxType)
    {
        var line = CartMoneyHelper.ComputeLine(gross, 1, taxType);
        return new PaymentItem
        {
            ProductId = Guid.NewGuid(),
            ProductName = "item",
            Quantity = 1,
            UnitPrice = gross,
            TotalPrice = line.LineGross,
            TaxType = taxType,
            TaxRate = line.TaxRate,
            TaxAmount = line.LineTax,
            LineNet = line.LineNet,
        };
    }

    private static TaxCalculationContext Context() => new()
    {
        CountryProfile = Registry.Get(CountryProfileCodes.Austria),
        VatRegime = VatRegime.AT_RKSV_STANDARD,
    };

    private static decimal BucketFor(RksvTaxSetAmounts sets, int taxType) => taxType switch
    {
        TaxTypes.Standard => sets.Normal,
        TaxTypes.Reduced => sets.Ermaessigt1,
        TaxTypes.Special => sets.Ermaessigt2,
        TaxTypes.ZeroRate => sets.Null,
        _ => sets.Besonders,
    };

    private static string BuildQr(RksvTaxSetAmounts taxSets)
    {
        var payload = BelegdatenPayloadBuilder.Build(
            "KASSE-QR-AMT",
            "AT-KASSE-QR-AMT-20261222-1",
            new DateTime(2026, 12, 22, 21, 0, 0, DateTimeKind.Utc),
            taxSets,
            taxSets.TotalGrossCents,
            previousCompactJws: null,
            certificateSerialNumber: "CERT-QR-AMT",
            DevAesKey);

        var pipeline = new SignaturePipeline(
            new SoftwareTseKeyProvider(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SignaturePipeline>.Instance);
        var jws = pipeline.Sign(payload, "qr-amount");
        return RksvReceiptQrPayloadBuilder.BuildFromCompactJwsOrNull(jws)
            ?? throw new InvalidOperationException("QR payload was not built.");
    }

    private static string FormatQrAmount(decimal amount) =>
        amount.ToString("0.00", CultureInfo.GetCultureInfo("de-DE"));
}
