using KasseAPI_Final.Constants;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Pricing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace KasseAPI_Final.Tests;

public class ManualSaleServiceTests
{
    [Fact]
    public async Task Create_SignsOneSale_StoresPaperNumber_AndDoesNotCreateSammelbeleg()
    {
        await using var db = PaymentServiceCoverageHarness.CreateContext();
        var seeded = await PaymentServiceCoverageHarness.SeedCatalogAsync(
            db,
            unitPrice: 10m,
            customerId: WalkInCustomerConstants.GuestCustomerId);
        var payments = PaymentServiceCoverageHarness.CreatePaymentService(db);
        var sut = new ManualSaleService(db, payments, new PricingRuleResolver(db, TenantTestDoubles.PrimaryTenantResolver));
        var saleDay = new DateTime(2026, 3, 2);

        var outcome = await sut.CreateAsync(
            new CreateManualSaleRequest
            {
                CashRegisterId = seeded.CashRegisterId,
                PaymentMethod = "cash",
                ManualReceiptNumber = "PAPIER-17",
                SaleDate = saleDay,
                Notes = "Kasse ausgefallen",
                Items = [new ManualSaleItemRequest { ProductId = seeded.ProductId, Quantity = 2 }],
            },
            PaymentServiceCoverageHarness.CashierId,
            CancellationToken.None);

        Assert.Null(outcome.ErrorCode);
        Assert.NotNull(outcome.Response);
        Assert.True(outcome.Response!.Signed);
        Assert.True(outcome.Response.Created);
        Assert.Equal("PAPIER-17", outcome.Response.ManualReceiptNumber);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Response.ReceiptNumber));

        var row = await db.PaymentDetails.AsNoTracking().SingleAsync(p => p.Id == outcome.Response.PaymentId);
        Assert.False(string.IsNullOrWhiteSpace(row.TseSignature));
        Assert.True(row.IsManualReentry);
        Assert.Equal("PAPIER-17", row.ManualReceiptNumber);
        Assert.Equal(saleDay, row.ManualSaleDate);
        Assert.Equal("Kasse ausgefallen", row.Notes);
        Assert.False(row.OutageFlag);
        Assert.Null(row.RksvSpecialReceiptKind);
        Assert.True(row.CreatedAt >= saleDay.AddDays(1));

        var sammel = await db.PaymentDetails.AsNoTracking()
            .CountAsync(p => p.RksvSpecialReceiptKind == RksvSpecialReceiptKinds.Sammelbeleg);
        Assert.Equal(0, sammel);
    }
}
