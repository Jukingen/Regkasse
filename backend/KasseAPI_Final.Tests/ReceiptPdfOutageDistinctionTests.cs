using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class ReceiptPdfOutageDistinctionTests
{
    [Fact]
    public async Task GeneratePdf_OutageReceipt_PrintsNotice_AndOmitsSignatureAndQr()
    {
        var signature = "eyJhbGciOiJFUzI1NiJ9.outage.must.not.appear.signature";
        var pdf = await GenerateAsync(
            isOutage: true,
            tseSignature: signature,
            receiptSignature: signature,
            qrPayload: "_R1-AT1_OUTAGE_SHOULD_NOT_PRINT");

        var text = PdfGlyphText.Extract(pdf);
        Assert.Contains("Sicherheitseinrichtung ausgefallen", text);
        Assert.DoesNotContain(signature, text);
        Assert.DoesNotContain("Sig:", text);
        Assert.DoesNotContain("_R1-AT1_OUTAGE_SHOULD_NOT_PRINT", text);
    }

    [Fact]
    public async Task GeneratePdf_SignedReceipt_PrintsSignature_AndOmitsOutageNotice()
    {
        var signature = "eyJhbGciOiJFUzI1NiJ9.online.replay.signature.value";
        var pdf = await GenerateAsync(
            isOutage: false,
            tseSignature: signature,
            receiptSignature: signature,
            qrPayload: null);

        var text = PdfGlyphText.Extract(pdf);
        Assert.Contains("Sig:", text);
        Assert.Contains(signature[..20], text);
        Assert.DoesNotContain("Sicherheitseinrichtung ausgefallen", text);
    }

    private static async Task<byte[]> GenerateAsync(
        bool isOutage,
        string tseSignature,
        string receiptSignature,
        string? qrPayload)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ReceiptPdfOutage_{Guid.NewGuid():N}")
            .Options;
        var tenantId = SystemTenantIds.Platform;
        await using var context = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(tenantId));
        TenantTestDoubles.EnsurePlatformTenant(context);

        var registerId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        context.CashRegisters.Add(new CashRegister
        {
            TenantId = tenantId,
            Id = registerId,
            RegisterNumber = "KASSE-PDF",
            Location = "Test",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Open,
            CreatedAt = DateTime.UtcNow,
            IsActive = true,
        });

        context.PaymentDetails.Add(new PaymentDetails
        {
            Id = paymentId,
            CustomerId = Guid.NewGuid(),
            CustomerName = "Gast",
            TableNumber = 1,
            CashierId = "cashier1",
            TotalAmount = 12.50m,
            TaxAmount = 1.14m,
            PaymentMethodRaw = ((int)PaymentMethod.Cash).ToString(),
            Steuernummer = "ATU87654321",
            CashRegisterId = registerId,
            TseSignature = tseSignature,
            TseTimestamp = DateTime.UtcNow,
            OutageFlag = isOutage,
            CreatedAt = DateTime.UtcNow,
            IsActive = true,
        });

        context.Receipts.Add(new Receipt
        {
            ReceiptId = Guid.NewGuid(),
            TenantId = tenantId,
            PaymentId = paymentId,
            ReceiptNumber = isOutage ? "TEMP-OUTAGE" : "AT-KASSE-PDF-1",
            IssuedAt = DateTime.UtcNow,
            CashRegisterId = registerId,
            SubTotal = 11.36m,
            TaxTotal = 1.14m,
            GrandTotal = 12.50m,
            QrCodePayload = qrPayload,
            SignatureValue = receiptSignature,
            IsOutageReceipt = isOutage,
            CreatedAt = DateTime.UtcNow,
        });
        await context.SaveChangesAsync();

        var qr = new Mock<IQrImageService>();
        qr.Setup(q => q.GetQrPngFromExactPayload(It.IsAny<string?>())).Returns((byte[]?)null);
        qr.Setup(q => q.GenerateQrCodeImage(It.IsAny<string?>())).Returns((byte[]?)null);

        var company = TenantTestDoubles.CompanyProfileProviderReturning(new CompanyProfileOptions
        {
            CompanyName = "Live GmbH",
            TaxNumber = "ATU00000000",
            Street = "Live Strasse 1",
            ZipCode = "1020",
            City = "Wien",
        });

        var svc = new ReceiptPdfService(
            context,
            qr.Object,
            TenantTestDoubles.PrimaryTenantResolver,
            company,
            TenantTestDoubles.ProductionHostEnvironment,
            Options.Create(new TseOptions()),
            NullLogger<ReceiptPdfService>.Instance);

        return await svc.GeneratePdfAsync(paymentId, includeReprintWatermark: false);
    }
}
