using System.Text;
using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.Reports;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class AccountingExportServiceTests
{
    [Fact]
    public async Task Csv_IncludesSignedStorno_AndSkipsSpecialReceipts()
    {
        await using var db = CreateDb();
        var registerId = Guid.NewGuid();
        db.CashRegisters.Add(new CashRegister
        {
            TenantId = SystemTenantIds.Platform,
            Id = registerId,
            RegisterNumber = "KASSE-01",
            Location = "Test",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Open,
            CreatedAt = DateTime.UtcNow,
            IsActive = true,
        });

        db.PaymentDetails.Add(Payment(registerId, "AT-1", 120m, 20m, PaymentMethod.Cash, TaxTypes.Standard, false, false));
        db.PaymentDetails.Add(Payment(registerId, "AT-1-S", -120m, -20m, PaymentMethod.Card, TaxTypes.Standard, true, false));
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
            CreatedAt = new DateTime(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc),
            IsActive = true,
            TaxDetails = JsonDocument.Parse("{}"),
            PaymentItems = JsonDocument.Parse("[]"),
        });
        await db.SaveChangesAsync();

        var service = new AccountingExportService(db);
        var from = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc);
        await using var stream = new MemoryStream();
        await service.WriteAsync(stream, from, to, "csv");

        var text = Encoding.UTF8.GetString(stream.ToArray());
        Assert.StartsWith("\uFEFF", text, StringComparison.Ordinal);
        Assert.StartsWith(
            "Datum;Beleg-Nr.;Kassen-ID;Brutto;Netto;MwSt-Satz;MwSt-Betrag;Zahlungsart",
            text.TrimStart('\uFEFF'),
            StringComparison.Ordinal);
        Assert.Contains(
            $"15.06.2026;AT-1;{registerId:D};120,00;100,00;20;20,00;Bar",
            text,
            StringComparison.Ordinal);
        Assert.Contains(
            $"15.06.2026;AT-1-S;{registerId:D};-120,00;-100,00;20;-20,00;Karte",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("MB-1", text, StringComparison.Ordinal);
        Assert.Equal("MULTI", AccountingExportService.TaxRateLabel(new Dictionary<int, decimal>
        {
            [TaxTypes.Standard] = 2m,
            [TaxTypes.Reduced] = 1m,
        }));

        await using var xlsx = new MemoryStream();
        await service.WriteAsync(xlsx, from, to, "xlsx");
        var sheet = ExportFileProbe.ReadSheet(xlsx);
        Assert.Contains("Beleg-Nr.", sheet, StringComparison.Ordinal);
        Assert.Contains("Zahlungsart", sheet, StringComparison.Ordinal);
        Assert.Contains("AT-1", sheet, StringComparison.Ordinal);
        Assert.DoesNotContain("MB-1", sheet, StringComparison.Ordinal);
    }

    [Fact]
    public void TaxRateLabel_SingleReduced_Is10()
    {
        Assert.Equal("10", AccountingExportService.TaxRateLabel(new Dictionary<int, decimal>
        {
            [TaxTypes.Reduced] = 1.5m,
        }));
        Assert.Equal("0", AccountingExportService.TaxRateLabel(new Dictionary<int, decimal>()));
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"AccountingExport_{Guid.NewGuid():N}")
            .Options;
        var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
        TenantTestDoubles.EnsurePlatformTenant(db);
        return db;
    }

    private static PaymentDetails Payment(
        Guid registerId,
        string receiptNumber,
        decimal gross,
        decimal tax,
        PaymentMethod method,
        int taxType,
        bool storno,
        bool refund) => new()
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
        ReceiptNumber = receiptNumber,
        TseSignature = "sig",
        CreatedAt = new DateTime(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc),
        IsActive = true,
        IsStorno = storno,
        IsRefund = refund,
        TaxDetails = JsonDocument.Parse(
            $$"""{"{{taxType}}":{{tax.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}"""),
        PaymentItems = JsonDocument.Parse("[]"),
    };
}
