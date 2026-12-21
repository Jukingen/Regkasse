using System.Text.Json;
using System.Text.RegularExpressions;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Reports;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class PeriodSalesReportPdfTests
{
    [Fact]
    public async Task Aggregate_MonthWithSales_SplitsVatAndPayments_AndIgnoresSpecialReceipts()
    {
        await using var db = CreateDb();
        var registerId = Guid.NewGuid();
        db.CashRegisters.Add(Register(registerId));

        var inMonth = new DateTime(2026, 10, 15, 10, 0, 0, DateTimeKind.Utc);
        db.PaymentDetails.Add(Sale(registerId, inMonth, 120m, 20m, PaymentMethod.Cash, TaxTypes.Standard));
        db.PaymentDetails.Add(Sale(registerId, inMonth, 55m, 5m, PaymentMethod.Card, TaxTypes.Reduced));
        db.PaymentDetails.Add(new PaymentDetails
        {
            Id = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            CustomerName = "Sonder",
            TableNumber = 0,
            CashierId = "cashier",
            TotalAmount = 0m,
            TaxAmount = 0m,
            PaymentMethodRaw = "0",
            Steuernummer = "ATU12345678",
            CashRegisterId = registerId,
            ReceiptNumber = "MB-1",
            TseSignature = "sig",
            RksvSpecialReceiptKind = RksvSpecialReceiptKinds.Monatsbeleg,
            RksvSpecialReceiptYear = 2026,
            RksvSpecialReceiptMonth = 10,
            CreatedAt = inMonth,
            IsActive = true,
            TaxDetails = JsonDocument.Parse("{}"),
        });
        db.PaymentDetails.Add(Sale(
            registerId,
            new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc),
            999m,
            0m,
            PaymentMethod.Cash,
            TaxTypes.ZeroRate));
        await db.SaveChangesAsync();

        var (fromUtc, toUtc) = RksvClosingPeriodHelper.MonthUtcRange(2026, 10);
        var summary = await PeriodSalesSummaryAggregator.AggregateAsync(
            db,
            registerId,
            fromUtc,
            toUtc,
            PeriodSalesSummaryAggregator.MonthLabel(2026, 10));

        Assert.Equal(2, summary.ReceiptCount);
        Assert.Equal(175m, summary.TotalRevenue);
        Assert.Equal(175m, summary.GrossAmount);
        Assert.Equal(150m, summary.NetAmount);
        Assert.Equal(20m, summary.Vat20);
        Assert.Equal(5m, summary.Vat10);
        Assert.False(summary.ZeroSales);
        Assert.Contains(summary.PaymentMethods, row => row.Label == "Bar" && row.Amount == 120m);
        Assert.Contains(summary.PaymentMethods, row => row.Label == "Karte" && row.Amount == 55m);
        Assert.StartsWith("Monat:", summary.PeriodLabel, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Aggregate_MonthWithoutSales_IsZero()
    {
        await using var db = CreateDb();
        var registerId = Guid.NewGuid();
        db.CashRegisters.Add(Register(registerId));
        await db.SaveChangesAsync();

        var (fromUtc, toUtc) = RksvClosingPeriodHelper.MonthUtcRange(2026, 10);
        var summary = await PeriodSalesSummaryAggregator.AggregateAsync(
            db,
            registerId,
            fromUtc,
            toUtc,
            PeriodSalesSummaryAggregator.MonthLabel(2026, 10));

        Assert.Equal(0, summary.ReceiptCount);
        Assert.Equal(0m, summary.TotalRevenue);
        Assert.True(summary.ZeroSales);
    }

    [Fact]
    public void MonatsbelegPdf_WithSales_IncludesPeriodAndKeepsSignature()
    {
        const string signature = "compact.jws.signature-for-monatsbeleg-pdf-test-full-value";
        var pdf = MonatsbelegPdfGenerator.Generate(new SpecialReceiptPdfData
        {
            CompanyName = "Musterfirma GmbH",
            CompanyAddress = "Hauptstrasse 1",
            CompanyVatId = "ATU12345678",
            ReceiptType = "Monatsbeleg",
            CashRegisterId = Guid.NewGuid().ToString("N"),
            RegisterNumber = "KASSE-01",
            ReceiptNumber = "MB-2026-10",
            IssuedAt = new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc),
            TotalAmount = 0m,
            PaymentMethod = "Cash",
            TseSignature = signature,
            QrContent = "_R1-AT1_UNCHANGED",
            RksvFooterLabel = "RKSV-konform",
            PeriodSales = new PeriodSalesSummary
            {
                PeriodLabel = "Monat: Oktober 2026",
                ReceiptCount = 2,
                TotalRevenue = 175m,
                NetAmount = 150m,
                Vat10 = 5m,
                Vat20 = 20m,
                GrossAmount = 175m,
                PaymentMethods =
                [
                    new PeriodSalesPaymentTotal { Label = "Bar", Amount = 120m },
                    new PeriodSalesPaymentTotal { Label = "Karte", Amount = 55m },
                ],
            },
        });

        AssertPdf(pdf);
        var text = PdfGlyphText.Extract(pdf);
        AssertContainsNormalized(text, "MB-2026-10");
        AssertContainsNormalized(text, "Monat: Oktober 2026");
        AssertContainsNormalized(text, "Umsatzübersicht");
        AssertContainsNormalized(text, "Anzahl der Belege");
        AssertContainsNormalized(text, "175,00");
        AssertContainsNormalized(text, "Bar");
        AssertContainsNormalized(text, "Karte");
        AssertContainsNormalized(text, signature);
        AssertContainsNormalized(text, "TSE-Signatur");
        AssertDoesNotContainNormalized(text, PeriodSalesSummary.ZeroSalesNote);

        var withoutSummary = MonatsbelegPdfGenerator.Generate(new SpecialReceiptPdfData
        {
            CompanyName = "Musterfirma GmbH",
            CompanyAddress = "Hauptstrasse 1",
            CompanyVatId = "ATU12345678",
            ReceiptType = "Monatsbeleg",
            RegisterNumber = "KASSE-01",
            ReceiptNumber = "MB-2026-10",
            IssuedAt = new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc),
            TseSignature = signature,
            QrContent = "_R1-AT1_UNCHANGED",
            RksvFooterLabel = "RKSV-konform",
        });
        AssertPdf(withoutSummary);
        Assert.True(pdf.Length > withoutSummary.Length);
    }

    [Fact]
    public void MonatsbelegPdf_WithoutSales_PrintsZeroSalesNote()
    {
        const string signature = "sig-stays-intact";
        var pdf = MonatsbelegPdfGenerator.Generate(new SpecialReceiptPdfData
        {
            CompanyName = "Firma",
            CompanyAddress = "Wien",
            CompanyVatId = "ATU11111111",
            ReceiptType = "Monatsbeleg",
            RegisterNumber = "K1",
            ReceiptNumber = "MB-EMPTY",
            IssuedAt = DateTime.UtcNow,
            TseSignature = signature,
            RksvFooterLabel = "RKSV-konform",
            PeriodSales = new PeriodSalesSummary
            {
                PeriodLabel = "Monat: Oktober 2026",
                PaymentMethods =
                [
                    new PeriodSalesPaymentTotal { Label = "Bar", Amount = 0m },
                    new PeriodSalesPaymentTotal { Label = "Karte", Amount = 0m },
                ],
            },
        });

        AssertPdf(pdf);
        var text = PdfGlyphText.Extract(pdf);
        AssertContainsNormalized(text, "MB-EMPTY");
        AssertContainsNormalized(text, "Monat: Oktober 2026");
        AssertContainsNormalized(text, PeriodSalesSummary.ZeroSalesNote);
        AssertContainsNormalized(text, signature);
        AssertContainsNormalized(text, "TSE-Signatur");
    }

    [Fact]
    public void Tagesbericht_And_Jahresbericht_Pdfs_IncludePeriodSummary()
    {
        var empty = new PeriodSalesSummary
        {
            PeriodLabel = "Tag: 09.11.2026",
            PaymentMethods =
            [
                new PeriodSalesPaymentTotal { Label = "Bar", Amount = 0m },
                new PeriodSalesPaymentTotal { Label = "Karte", Amount = 0m },
            ],
        };
        var dayPdf = TagesberichtPdfGenerator.Generate("day-1", "KASSE-01", empty);
        AssertPdf(dayPdf);
        var dayText = PdfGlyphText.Extract(dayPdf);
        AssertContainsNormalized(dayText, "Tagesbericht");
        AssertContainsNormalized(dayText, "Tag: 09.11.2026");
        AssertContainsNormalized(dayText, PeriodSalesSummary.ZeroSalesNote);

        var year = new PeriodSalesSummary
        {
            PeriodLabel = "Jahr: 2026",
            ReceiptCount = 4,
            TotalRevenue = 40m,
            NetAmount = 33.33m,
            Vat20 = 6.67m,
            GrossAmount = 40m,
            PaymentMethods =
            [
                new PeriodSalesPaymentTotal { Label = "Bar", Amount = 40m },
                new PeriodSalesPaymentTotal { Label = "Karte", Amount = 0m },
            ],
        };
        var yearPdf = JahresberichtPdfGenerator.Generate("year-1", "KASSE-01", year);
        AssertPdf(yearPdf);
        var yearText = PdfGlyphText.Extract(yearPdf);
        AssertContainsNormalized(yearText, "Jahresbericht");
        AssertContainsNormalized(yearText, "Jahr: 2026");
        AssertContainsNormalized(yearText, "Umsatzübersicht");
        AssertDoesNotContainNormalized(yearText, PeriodSalesSummary.ZeroSalesNote);
    }

    private static void AssertContainsNormalized(string text, string expected)
    {
        var collapsed = Regex.Replace(text, @"\s+", " ");
        var tight = Regex.Replace(text, @"\s+", "");
        var expectedTight = Regex.Replace(expected, @"\s+", "");
        Assert.True(
            collapsed.Contains(expected, StringComparison.Ordinal)
            || tight.Contains(expectedTight, StringComparison.Ordinal),
            $"Missing '{expected}'. Extracted: {collapsed[..Math.Min(collapsed.Length, 900)]}");
    }

    private static void AssertDoesNotContainNormalized(string text, string unexpected)
    {
        var collapsed = Regex.Replace(text, @"\s+", " ");
        Assert.DoesNotContain(unexpected, collapsed, StringComparison.Ordinal);
    }

    private static void AssertPdf(byte[] pdf)
    {
        Assert.True(pdf.Length > 400);
        Assert.Equal((byte)'%', pdf[0]);
        Assert.Equal((byte)'P', pdf[1]);
        Assert.Equal((byte)'D', pdf[2]);
        Assert.Equal((byte)'F', pdf[3]);
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"PeriodSales_{Guid.NewGuid():N}")
            .Options;
        var tenantId = SystemTenantIds.Platform;
        var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(tenantId));
        TenantTestDoubles.EnsurePlatformTenant(db);
        return db;
    }

    private static CashRegister Register(Guid id) => new()
    {
        TenantId = SystemTenantIds.Platform,
        Id = id,
        RegisterNumber = "KASSE-01",
        Location = "Test",
        StartingBalance = 0,
        CurrentBalance = 0,
        LastBalanceUpdate = DateTime.UtcNow,
        Status = RegisterStatus.Open,
        CreatedAt = DateTime.UtcNow,
        IsActive = true,
    };

    private static PaymentDetails Sale(
        Guid registerId,
        DateTime createdAtUtc,
        decimal gross,
        decimal tax,
        PaymentMethod method,
        int taxType) => new()
    {
        Id = Guid.NewGuid(),
        CustomerId = Guid.NewGuid(),
        CustomerName = "Gast",
        TableNumber = 1,
        CashierId = "cashier",
        TotalAmount = gross,
        TaxAmount = tax,
        PaymentMethod = method,
        Steuernummer = "ATU12345678",
        CashRegisterId = registerId,
        ReceiptNumber = $"R-{Guid.NewGuid():N}"[..12],
        TseSignature = "sale-sig",
        CreatedAt = createdAtUtc,
        IsActive = true,
        TaxDetails = JsonDocument.Parse($$"""{"{{taxType}}":{{tax.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}"""),
    };

}
