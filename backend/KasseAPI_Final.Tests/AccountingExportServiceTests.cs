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

        await using var stream = new MemoryStream();
        await new AccountingExportService(db).WriteCsvAsync(
            stream,
            new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc));

        var text = Encoding.UTF8.GetString(stream.ToArray());
        Assert.StartsWith("\uFEFF", text, StringComparison.Ordinal);
        Assert.StartsWith(
            "Satzart;Belegdatum;Belegnummer;Buchungstext;BetragBrutto;BetragNetto;USt20;USt10;USt13;USt0;USt49;Steuercode;Zahlungsart;Konto;Gegenkonto",
            text.TrimStart('\uFEFF'),
            StringComparison.Ordinal);
        Assert.Contains("BU;15.06.2026;AT-1;Verkauf AT-1;120,00;100,00;20,00;0,00;0,00;0,00;0,00;UST20;Bar;;", text, StringComparison.Ordinal);
        Assert.Contains("Storno AT-1-S;-120,00;-100,00;-20,00;0,00;0,00;0,00;0,00;UST20;Karte;;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MB-1", text, StringComparison.Ordinal);
        Assert.Equal(AccountingExportFormatProbe.Multi, AccountingExportService.TaxCode(new Dictionary<int, decimal>
        {
            [TaxTypes.Standard] = 2m,
            [TaxTypes.Reduced] = 1m,
        }));
    }

    [Fact]
    public void TaxCode_SingleReduced_IsUst10()
    {
        Assert.Equal("UST10", AccountingExportService.TaxCode(new Dictionary<int, decimal>
        {
            [TaxTypes.Reduced] = 1.5m,
        }));
        Assert.Equal("UST0", AccountingExportService.TaxCode(new Dictionary<int, decimal>()));
    }

    private static class AccountingExportFormatProbe
    {
        public const string Multi = "MULTI";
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
