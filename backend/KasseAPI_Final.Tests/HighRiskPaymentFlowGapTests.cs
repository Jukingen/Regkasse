using System.Text.Json;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Repositories;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.DTOs;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Countries;
using KasseAPI_Final.Services.Countries.Strategies;
using KasseAPI_Final.Services.Pricing;
using KasseAPI_Final.Services.Vouchers;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Missing high-risk branches on extracted payment services: voucher ledger writes,
/// refund/storno admission, FinanzOnline classification, receipt reprint, benefits, and query reads.
/// </summary>
public sealed class PaymentVoucherLedgerGapTests
{
    [Fact]
    public async Task BuildVoucherRedemptionPlanAsync_HappyPath_ReturnsRedeemableLine()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (_, _, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var voucherId = await PaymentServiceCoverageHarness.AddVoucherAsync(ctx, "GUT-OK", remaining: 20m);
        var sut = new PaymentVoucherLedgerService(ctx, NullLogger.Instance);

        var (error, lines) = await sut.BuildVoucherRedemptionPlanAsync(
            SystemTenantIds.Platform,
            registerId,
            10m,
            new PaymentMethodRequest { Method = "voucher", VoucherCode = "gut-ok" },
            CancellationToken.None);

        Assert.Null(error);
        var line = Assert.Single(lines!);
        Assert.Equal(voucherId, line.Voucher.Id);
        Assert.Equal(10m, line.Amount);
        Assert.Equal(0, await ctx.VoucherLedgerEntries.CountAsync());
    }

    [Fact]
    public async Task BuildVoucherRedemptionPlanAsync_WhenRegisterMissingOrWrongTenant_ReturnsVoucherInvalid()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (_, _, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = new PaymentVoucherLedgerService(ctx, NullLogger.Instance);

        var missing = await sut.BuildVoucherRedemptionPlanAsync(
            SystemTenantIds.Platform,
            Guid.NewGuid(),
            10m,
            new PaymentMethodRequest { Method = "voucher", VoucherCode = "GUT-OK" },
            CancellationToken.None);
        var wrongTenant = await sut.BuildVoucherRedemptionPlanAsync(
            Guid.NewGuid(),
            registerId,
            10m,
            new PaymentMethodRequest { Method = "voucher", VoucherCode = "GUT-OK" },
            CancellationToken.None);

        Assert.Equal("VOUCHER_INVALID", missing.Error!.DiagnosticCode);
        Assert.Equal(VoucherValidationRules.NotValidForLocationMessage, missing.Error.Message);
        Assert.Equal("VOUCHER_INVALID", wrongTenant.Error!.DiagnosticCode);
        Assert.Null(missing.Lines);
        Assert.Null(wrongTenant.Lines);
    }

    [Fact]
    public async Task BuildVoucherRedemptionPlanAsync_WhenMultiRedemptionInvalid_ReturnsVoucherInvalid()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (_, _, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = new PaymentVoucherLedgerService(ctx, NullLogger.Instance);

        var emptyCode = await sut.BuildVoucherRedemptionPlanAsync(
            SystemTenantIds.Platform,
            registerId,
            10m,
            new PaymentMethodRequest
            {
                Method = "voucher",
                VoucherRedemptions = [new VoucherRedemptionRequestItem { Code = "  ", Amount = 10m }]
            },
            CancellationToken.None);
        var nonPositive = await sut.BuildVoucherRedemptionPlanAsync(
            SystemTenantIds.Platform,
            registerId,
            10m,
            new PaymentMethodRequest
            {
                Method = "voucher",
                VoucherRedemptions = [new VoucherRedemptionRequestItem { Code = "GUT-OK", Amount = 0m }]
            },
            CancellationToken.None);
        var mismatch = await sut.BuildVoucherRedemptionPlanAsync(
            SystemTenantIds.Platform,
            registerId,
            10m,
            new PaymentMethodRequest
            {
                Method = "voucher",
                VoucherRedemptions = [new VoucherRedemptionRequestItem { Code = "GUT-OK", Amount = 4m }]
            },
            CancellationToken.None);

        Assert.Equal("VOUCHER_INVALID", emptyCode.Error!.DiagnosticCode);
        Assert.Contains("non-empty code", emptyCode.Error.Message, StringComparison.Ordinal);
        Assert.Equal("VOUCHER_INVALID", nonPositive.Error!.DiagnosticCode);
        Assert.Contains("positive", nonPositive.Error.Message, StringComparison.Ordinal);
        Assert.Equal("VOUCHER_INVALID", mismatch.Error!.DiagnosticCode);
        Assert.Contains("must match", mismatch.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildVoucherRedemptionPlanAsync_WhenCurrencyIsNotEur_ReturnsVoucherInvalid()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (_, _, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var voucherId = await PaymentServiceCoverageHarness.AddVoucherAsync(ctx, "GUT-USD", remaining: 20m);
        var voucher = await ctx.Vouchers.FirstAsync(v => v.Id == voucherId);
        voucher.Currency = "USD";
        await ctx.SaveChangesAsync();
        var sut = new PaymentVoucherLedgerService(ctx, NullLogger.Instance);

        var (error, lines) = await sut.BuildVoucherRedemptionPlanAsync(
            SystemTenantIds.Platform,
            registerId,
            10m,
            new PaymentMethodRequest { Method = "voucher", VoucherCode = "GUT-USD" },
            CancellationToken.None);

        Assert.Null(lines);
        Assert.Equal("VOUCHER_INVALID", error!.DiagnosticCode);
        Assert.Equal(VoucherValidationRules.NotValidForLocationMessage, error.Message);
    }

    [Fact]
    public async Task ApplyVoucherRedemptionsInCurrentTransactionAsync_PartialRedeem_WritesLedgerWithoutSaving()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (_, _, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var voucherId = await PaymentServiceCoverageHarness.AddVoucherAsync(ctx, "GUT-PART", remaining: 20m);
        var voucher = await ctx.Vouchers.FirstAsync(v => v.Id == voucherId);
        var sut = new PaymentVoucherLedgerService(ctx, NullLogger.Instance);
        var payment = new PaymentDetails
        {
            Id = Guid.NewGuid(),
            CustomerName = "Gast",
            CashierId = PaymentServiceCoverageHarness.CashierId,
            CashRegisterId = registerId
        };
        var receiptId = Guid.NewGuid();

        var error = await sut.ApplyVoucherRedemptionsInCurrentTransactionAsync(
            SystemTenantIds.Platform,
            PaymentServiceCoverageHarness.CashierId,
            payment,
            receiptId,
            [new VoucherRedeemLine { Voucher = voucher, Amount = 8m }],
            "idem-part",
            CancellationToken.None);

        Assert.Null(error);
        Assert.Equal(12m, voucher.RemainingAmount);
        Assert.Equal(VoucherStatus.PartiallyRedeemed, voucher.Status);
        Assert.Single(ctx.VoucherLedgerEntries.Local);
        Assert.Equal(0, await ctx.VoucherLedgerEntries.AsNoTracking().CountAsync());

        await ctx.SaveChangesAsync();
        var ledger = await ctx.VoucherLedgerEntries.AsNoTracking().SingleAsync();
        Assert.Equal(VoucherTransactionType.Redeem, ledger.Type);
        Assert.Equal(-8m, ledger.Amount);
        Assert.Equal(12m, ledger.BalanceAfter);
        Assert.Equal(payment.Id, ledger.PaymentId);
        Assert.Equal(receiptId, ledger.ReceiptId);
        Assert.StartsWith("vrk:", ledger.IdempotencyKey);
    }

    [Fact]
    public async Task ApplyVoucherRedemptionsInCurrentTransactionAsync_WhenBalanceDropped_ReturnsVoucherInvalid()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var voucherId = await PaymentServiceCoverageHarness.AddVoucherAsync(ctx, "GUT-RACE", remaining: 10m);
        var voucher = await ctx.Vouchers.FirstAsync(v => v.Id == voucherId);
        voucher.RemainingAmount = 3m;
        await ctx.SaveChangesAsync();
        var sut = new PaymentVoucherLedgerService(ctx, NullLogger.Instance);

        var error = await sut.ApplyVoucherRedemptionsInCurrentTransactionAsync(
            SystemTenantIds.Platform,
            PaymentServiceCoverageHarness.CashierId,
            new PaymentDetails { Id = Guid.NewGuid(), CustomerName = "Gast", CashierId = PaymentServiceCoverageHarness.CashierId },
            Guid.NewGuid(),
            [new VoucherRedeemLine { Voucher = voucher, Amount = 10m }],
            "idem-race",
            CancellationToken.None);

        Assert.Equal("VOUCHER_INVALID", error!.DiagnosticCode);
        Assert.Equal(3m, voucher.RemainingAmount);
        Assert.Equal(0, await ctx.VoucherLedgerEntries.CountAsync());
    }

    [Fact]
    public async Task ApplyVoucherRefundsForStornoAsync_WhenNoRedeemRows_WritesNothing()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = new PaymentVoucherLedgerService(ctx, NullLogger.Instance);

        await sut.ApplyVoucherRefundsForStornoAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            SystemTenantIds.Platform,
            PaymentServiceCoverageHarness.CashierId,
            cancelIdempotencyKey: "storno-empty",
            CancellationToken.None);
        await ctx.SaveChangesAsync();

        Assert.Equal(0, await ctx.VoucherLedgerEntries.CountAsync());
    }

    [Fact]
    public async Task ApplyVoucherRefundsForStornoAsync_WhenRefundKeyAlreadyExists_IsIdempotent()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var voucherId = await PaymentServiceCoverageHarness.AddVoucherAsync(ctx, "GUT-IDEM", remaining: 100m);
        var voucher = await ctx.Vouchers.FirstAsync(v => v.Id == voucherId);
        voucher.RemainingAmount = 80m;
        voucher.Status = VoucherStatus.PartiallyRedeemed;
        var originalPaymentId = Guid.NewGuid();
        ctx.VoucherLedgerEntries.Add(new VoucherLedgerEntry
        {
            TenantId = SystemTenantIds.Platform,
            VoucherId = voucherId,
            PaymentId = originalPaymentId,
            Type = VoucherTransactionType.Redeem,
            Amount = -20m,
            BalanceAfter = 80m,
            CreatedByUserId = PaymentServiceCoverageHarness.CashierId,
            CreatedAtUtc = DateTime.UtcNow
        });
        await ctx.SaveChangesAsync();
        var sut = new PaymentVoucherLedgerService(ctx, NullLogger.Instance);
        var stornoPaymentId = Guid.NewGuid();

        await sut.ApplyVoucherRefundsForStornoAsync(
            originalPaymentId, stornoPaymentId, Guid.NewGuid(), SystemTenantIds.Platform,
            PaymentServiceCoverageHarness.CashierId, "cancel-idem", CancellationToken.None);
        await ctx.SaveChangesAsync();
        await sut.ApplyVoucherRefundsForStornoAsync(
            originalPaymentId, stornoPaymentId, Guid.NewGuid(), SystemTenantIds.Platform,
            PaymentServiceCoverageHarness.CashierId, "cancel-idem", CancellationToken.None);
        await ctx.SaveChangesAsync();

        var restored = await ctx.Vouchers.AsNoTracking().FirstAsync(v => v.Id == voucherId);
        Assert.Equal(100m, restored.RemainingAmount);
        Assert.Equal(1, await ctx.VoucherLedgerEntries.CountAsync(l => l.Type == VoucherTransactionType.Refund));
    }

    [Fact]
    public async Task IsVoucherLegacyPayment_MatchesNumericVoucherMethodOnly()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var sut = new PaymentVoucherLedgerService(ctx, NullLogger.Instance);

        Assert.True(sut.IsVoucherLegacyPayment(((int)PaymentMethod.Voucher).ToString()));
        Assert.False(sut.IsVoucherLegacyPayment("0"));
        Assert.False(sut.IsVoucherLegacyPayment("voucher"));
    }
}

public sealed class PaymentRefundAndStornoGapTests
{
    [Fact]
    public async Task RefundPaymentAsync_WhenReasonTooShort_ReturnsRefundReasonRequired()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);

        var result = await sut.RefundPaymentAsync(Guid.NewGuid(), 5m, "no", PaymentServiceCoverageHarness.CashierId);

        Assert.False(result.Success);
        Assert.Equal("REFUND_REASON_REQUIRED", result.DiagnosticCode);
        Assert.True(result.IsDeterministicFailure);
        Assert.Equal(0, await ctx.PaymentDetails.CountAsync());
    }

    [Fact]
    public async Task RefundPaymentAsync_WhenAmountIsNotPositive_ReturnsDeterministicFailure()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, productId, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);
        var sale = await sut.CreatePaymentAsync(
            PaymentServiceCoverageHarness.SaleRequest(customerId, productId, registerId),
            PaymentServiceCoverageHarness.CashierId);
        Assert.True(sale.Success, sale.Message);

        var zero = await sut.RefundPaymentAsync(
            sale.Payment!.Id, 0m, "Kunde reklamiert Ware", PaymentServiceCoverageHarness.CashierId);
        var negative = await sut.RefundPaymentAsync(
            sale.Payment.Id, -1m, "Kunde reklamiert Ware", PaymentServiceCoverageHarness.CashierId);

        Assert.False(zero.Success);
        Assert.True(zero.IsDeterministicFailure);
        Assert.Contains("greater than zero", zero.Message, StringComparison.Ordinal);
        Assert.False(negative.Success);
        Assert.Equal(0, await ctx.PaymentDetails.CountAsync(p => p.IsRefund));
    }

    [Fact]
    public async Task RefundPaymentAsync_WhenDemoUser_IsRejected()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var sut = PaymentServiceCoverageHarness.CreatePaymentService(
            ctx,
            new PaymentServiceCoverageHarness.Options { DemoUser = true });

        var result = await sut.RefundPaymentAsync(
            Guid.NewGuid(), 5m, "Kunde reklamiert Ware", PaymentServiceCoverageHarness.CashierId);

        Assert.False(result.Success);
        Assert.Equal("DEMO_BY_FLAG", result.DiagnosticCode);
        Assert.Contains("Demo users cannot refund", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RefundPaymentAsync_WhenPaymentMissingOrAlreadyCancelled_ReturnsFailure()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, productId, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);
        var sale = await sut.CreatePaymentAsync(
            PaymentServiceCoverageHarness.SaleRequest(customerId, productId, registerId),
            PaymentServiceCoverageHarness.CashierId);
        Assert.True(sale.Success, sale.Message);
        var storno = await sut.CancelPaymentAsync(
            sale.Payment!.Id,
            "Kunde hat storniert",
            PaymentServiceCoverageHarness.CashierId,
            reasonCode: CancellationReasonCode.CustomerRequest);
        Assert.True(storno.Success, storno.Message);

        var missing = await sut.RefundPaymentAsync(
            Guid.NewGuid(), 5m, "Kunde reklamiert Ware", PaymentServiceCoverageHarness.CashierId);
        var cancelled = await sut.RefundPaymentAsync(
            sale.Payment.Id, 5m, "Kunde reklamiert Ware", PaymentServiceCoverageHarness.CashierId);

        Assert.False(missing.Success);
        Assert.Equal("Payment not found", missing.Message);
        Assert.False(cancelled.Success);
        Assert.Contains("cancelled", cancelled.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await ctx.PaymentDetails.CountAsync(p => p.IsRefund));
    }

    [Fact]
    public async Task RefundPaymentAsync_WhenIdempotencyKeyReplayed_ReturnsExistingRefund()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, productId, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);
        var sale = await sut.CreatePaymentAsync(
            PaymentServiceCoverageHarness.SaleRequest(customerId, productId, registerId),
            PaymentServiceCoverageHarness.CashierId);
        Assert.True(sale.Success, sale.Message);
        const string key = "refund-idem-1";

        var first = await sut.RefundPaymentAsync(
            sale.Payment!.Id, 4m, "Teilreklamation Ware", PaymentServiceCoverageHarness.CashierId, key);
        var second = await sut.RefundPaymentAsync(
            sale.Payment.Id, 4m, "Teilreklamation Ware", PaymentServiceCoverageHarness.CashierId, key);

        Assert.True(first.Success, first.Message);
        Assert.True(second.Success, second.Message);
        Assert.Equal(first.Payment!.Id, second.Payment!.Id);
        Assert.Equal(1, await ctx.PaymentDetails.CountAsync(p => p.IsRefund));
        Assert.Equal(1, await ctx.Invoices.CountAsync(i => i.DocumentType == DocumentType.CreditNote));
    }

    [Fact]
    public async Task RefundPaymentAsync_WhenOutageActive_BlocksReversal()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, productId, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);
        var sale = await sut.CreatePaymentAsync(
            PaymentServiceCoverageHarness.SaleRequest(customerId, productId, registerId),
            PaymentServiceCoverageHarness.CashierId);
        Assert.True(sale.Success, sale.Message);
        await SeedActiveOutageAsync(ctx, registerId);

        var refund = await sut.RefundPaymentAsync(
            sale.Payment!.Id, 5m, "Kunde reklamiert Ware", PaymentServiceCoverageHarness.CashierId);
        var storno = await sut.CancelPaymentAsync(
            sale.Payment.Id, "Kunde hat storniert", PaymentServiceCoverageHarness.CashierId);

        Assert.False(refund.Success);
        Assert.Equal(RksvOutageCodes.ReversalBlocked, refund.DiagnosticCode);
        Assert.False(storno.Success);
        Assert.Equal(RksvOutageCodes.ReversalBlocked, storno.DiagnosticCode);
        Assert.Equal(0, await ctx.PaymentDetails.CountAsync(p => p.IsRefund || p.IsStorno));
    }

    [Fact]
    public async Task CancelPaymentAsync_WhenIdempotencyKeyReplayed_ReturnsExistingStorno()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, productId, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);
        var sale = await sut.CreatePaymentAsync(
            PaymentServiceCoverageHarness.SaleRequest(customerId, productId, registerId),
            PaymentServiceCoverageHarness.CashierId);
        Assert.True(sale.Success, sale.Message);
        const string key = "cancel-idem-1";

        var first = await sut.CancelPaymentAsync(
            sale.Payment!.Id, "Kunde hat storniert", PaymentServiceCoverageHarness.CashierId, key,
            CancellationReasonCode.CustomerRequest);
        var second = await sut.CancelPaymentAsync(
            sale.Payment.Id, "Kunde hat storniert", PaymentServiceCoverageHarness.CashierId, key,
            CancellationReasonCode.CustomerRequest);

        Assert.True(first.Success, first.Message);
        Assert.True(second.Success, second.Message);
        Assert.Equal(first.Payment!.Id, second.Payment!.Id);
        Assert.Equal(1, await ctx.PaymentDetails.CountAsync(p => p.IsStorno));
    }

    [Fact]
    public async Task CancelPaymentAsync_WhenKeyBoundToAnotherSale_ReturnsConflict()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, productId, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);
        var firstSale = await sut.CreatePaymentAsync(
            PaymentServiceCoverageHarness.SaleRequest(customerId, productId, registerId),
            PaymentServiceCoverageHarness.CashierId);
        var secondSale = await sut.CreatePaymentAsync(
            PaymentServiceCoverageHarness.SaleRequest(customerId, productId, registerId),
            PaymentServiceCoverageHarness.CashierId);
        Assert.True(firstSale.Success, firstSale.Message);
        Assert.True(secondSale.Success, secondSale.Message);
        const string key = "cancel-shared";
        var cancelled = await sut.CancelPaymentAsync(
            firstSale.Payment!.Id, "Kunde hat storniert", PaymentServiceCoverageHarness.CashierId, key,
            CancellationReasonCode.CustomerRequest);
        Assert.True(cancelled.Success, cancelled.Message);

        var replay = await sut.CancelPaymentAsync(
            secondSale.Payment!.Id, "Kunde hat storniert", PaymentServiceCoverageHarness.CashierId, key,
            CancellationReasonCode.CustomerRequest);

        // CancelPaymentAsync treats a known cancel key as an idempotent replay of the existing reversal.
        Assert.True(replay.Success, replay.Message);
        Assert.Equal(cancelled.Payment!.Id, replay.Payment!.Id);
        Assert.Equal(firstSale.Payment.Id, replay.Payment.OriginalPaymentId);
        Assert.Equal(1, await ctx.PaymentDetails.CountAsync(p => p.IsStorno && p.OriginalPaymentId == firstSale.Payment.Id));
        Assert.Equal(0, await ctx.PaymentDetails.CountAsync(p => p.IsStorno && p.OriginalPaymentId == secondSale.Payment.Id));

        var originalSecond = await ctx.PaymentDetails.FirstAsync(p => p.Id == secondSale.Payment.Id);
        var conflict = await CreateStornoService(ctx).CreateStornoReversalAsync(
            originalSecond,
            "Kunde hat storniert",
            PaymentServiceCoverageHarness.CashierId,
            key,
            StornoReason.KundeStorniert);

        Assert.False(conflict.Success);
        Assert.Equal("STORNO_IDEMPOTENCY_KEY_CONFLICT", conflict.DiagnosticCode);
        Assert.Equal(0, await ctx.PaymentDetails.CountAsync(p => p.IsStorno && p.OriginalPaymentId == secondSale.Payment.Id));
    }

    [Fact]
    public async Task FindOriginalSalePaymentByReceiptNumberAsync_IgnoresStornoRefundAndSpecialReceipts()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (_, _, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var saleId = Guid.NewGuid();
        ctx.PaymentDetails.AddRange(
            SaleRow(saleId, registerId, "R-100"),
            SaleRow(Guid.NewGuid(), registerId, "R-100", isStorno: true),
            SaleRow(Guid.NewGuid(), registerId, "R-100", isRefund: true),
            SaleRow(Guid.NewGuid(), registerId, "R-100", specialKind: RksvSpecialReceiptKinds.Nullbeleg));
        await ctx.SaveChangesAsync();
        var sut = CreateStornoService(ctx);

        var found = await sut.FindOriginalSalePaymentByReceiptNumberAsync(registerId, "  R-100  ");
        var missing = await sut.FindOriginalSalePaymentByReceiptNumberAsync(registerId, "R-404");

        Assert.Equal(saleId, found!.Id);
        Assert.Null(missing);
        Assert.Equal("Kunde storniert", sut.FormatStornoReasonForAudit(StornoReason.KundeStorniert));
        Assert.Equal("Falscher Betrag", sut.FormatStornoReasonForAudit(StornoReason.FalscherBetrag));
        Assert.Equal("Technischer Fehler", sut.FormatStornoReasonForAudit(StornoReason.TechnischerFehler));
        Assert.Equal("Anderes", sut.FormatStornoReasonForAudit(StornoReason.Anderes));
        Assert.Equal("None", sut.FormatStornoReasonForAudit(StornoReason.None));
    }

    private static async Task SeedActiveOutageAsync(AppDbContext ctx, Guid registerId)
    {
        ctx.RksvAusfallEpisodes.Add(new RksvAusfallEpisode
        {
            TenantId = SystemTenantIds.Platform,
            CashRegisterId = registerId,
            EpisodeType = RksvAusfallEpisodeTypes.Kasse,
            OperationKind = RksvAusfallOperationKinds.Ausfall,
            Begruendung = RksvAusfallBegruendungCodes.Other,
            Status = RksvAusfallEpisodeStatuses.Suggested,
            IsActiveOutage = true,
            BeginnUtc = DateTimeOffset.UtcNow
        });
        await ctx.SaveChangesAsync();
    }

    private static PaymentDetails SaleRow(
        Guid id,
        Guid registerId,
        string receiptNumber,
        bool isStorno = false,
        bool isRefund = false,
        string? specialKind = null) =>
        new()
        {
            Id = id,
            CustomerName = "Gast",
            CashierId = PaymentServiceCoverageHarness.CashierId,
            CashRegisterId = registerId,
            ReceiptNumber = receiptNumber,
            TotalAmount = isStorno || isRefund ? -10m : 10m,
            TaxAmount = 0.91m,
            IsActive = true,
            IsStorno = isStorno,
            IsRefund = isRefund,
            RksvSpecialReceiptKind = specialKind,
            Steuernummer = "ATU12345678"
        };

    private static PaymentStornoService CreateStornoService(AppDbContext ctx)
    {
        PaymentTenantMatch belongs = (_, _) => Task.FromResult(true);
        AllocateCountryBelegNr allocate = (_, _, _, _) => Task.FromResult("AT-TEST-1");
        RunPaymentHook hook = (_, _, _, _, _) => Task.CompletedTask;
        LogPaymentAudit audit = (_, _, _, _, _, _, _, _, _, _) => Task.CompletedTask;
        LogFiskalyCancellationAudit fiskaly = (_, _, _, _) => Task.CompletedTask;
        return new PaymentStornoService(
            ctx,
            new GenericRepository<PaymentDetails>(ctx, NullLogger<GenericRepository<PaymentDetails>>.Instance),
            Mock.Of<IUserService>(),
            Mock.Of<IReceiptService>(),
            Mock.Of<ICompanyProfileProvider>(),
            TenantTestDoubles.PrimaryTenantResolver,
            Mock.Of<ICountryStrategyContext>(),
            new InventoryOptions(),
            Mock.Of<ITseService>(),
            new PaymentVoucherLedgerService(ctx, NullLogger.Instance),
            Mock.Of<IPaymentReversalApprovalService>(),
            NullLogger.Instance,
            cardPaymentService: null,
            preorderService: null,
            belongs,
            allocate,
            hook,
            audit,
            fiskaly);
    }
}

public sealed class PaymentFinanzOnlineClassifyGapTests
{
    [Theory]
    [InlineData(typeof(HttpRequestException), "timeout", FinanzOnlineFailureKind.Transient)]
    [InlineData(typeof(TaskCanceledException), "canceled", FinanzOnlineFailureKind.Transient)]
    [InlineData(typeof(OperationCanceledException), "canceled", FinanzOnlineFailureKind.Transient)]
    public void ClassifyFinanzOnlineFailure_TransportErrors_AreTransient(
        Type exceptionType,
        string message,
        FinanzOnlineFailureKind expected)
    {
        var ex = (Exception)Activator.CreateInstance(exceptionType, message)!;
        Assert.Equal(expected, PaymentFinanzOnlineSubmissionService.ClassifyFinanzOnlineFailure(ex));
    }

    [Theory]
    [InlineData("duplicate invoice")]
    [InlineData("already submitted")]
    [InlineData("validation failed")]
    [InlineData("forbidden")]
    public void ClassifyFinanzOnlineFailure_PermanentMessages(string message)
    {
        Assert.Equal(
            FinanzOnlineFailureKind.Permanent,
            PaymentFinanzOnlineSubmissionService.ClassifyFinanzOnlineFailure(new InvalidOperationException(message)));
    }

    [Fact]
    public void ClassifyFinanzOnlineFailure_UnknownMessage_IsUnknown()
    {
        Assert.Equal(
            FinanzOnlineFailureKind.Unknown,
            PaymentFinanzOnlineSubmissionService.ClassifyFinanzOnlineFailure(new InvalidOperationException("soap fault")));
    }

    [Fact]
    public async Task UpdatePaymentFinanzOnlineStateAsync_TruncatesLongError_AndIgnoresMissingPayment()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var paymentId = Guid.NewGuid();
        ctx.PaymentDetails.Add(new PaymentDetails
        {
            Id = paymentId,
            CustomerName = "Gast",
            CashierId = PaymentServiceCoverageHarness.CashierId,
            CashRegisterId = Guid.NewGuid(),
            TotalAmount = 10m,
            TaxAmount = 0.91m,
            Steuernummer = "ATU12345678",
            FinanzOnlineStatus = "Pending"
        });
        await ctx.SaveChangesAsync();
        var audit = PaymentServiceCoverageHarness.CreateAuditMock();
        var sut = new PaymentFinanzOnlineSubmissionService(
            ctx,
            TenantTestDoubles.CompanyProfileProviderReturning(new CompanyProfileOptions
            {
                CompanyName = "Test GmbH",
                TaxNumber = "ATU12345678",
                Street = "S1",
                ZipCode = "1010",
                City = "Wien"
            }),
            Mock.Of<IFinanzOnlineService>(),
            audit.Object,
            Mock.Of<IUserService>(),
            TenantTestDoubles.PrimaryTenantResolver,
            NullLogger.Instance);
        var longError = new string('x', 600);

        await sut.UpdatePaymentFinanzOnlineStateAsync(
            paymentId,
            new FinanzOnlineSubmitResponse
            {
                Success = false,
                ErrorMessage = longError,
                Status = "Failed",
                SubmittedAt = DateTime.UtcNow,
                FailureKind = FinanzOnlineFailureKind.Permanent
            },
            isRetry: true,
            userIdForAudit: "system");
        await sut.UpdatePaymentFinanzOnlineStateAsync(
            Guid.NewGuid(),
            new FinanzOnlineSubmitResponse { Success = true, Status = "Submitted", SubmittedAt = DateTime.UtcNow },
            isRetry: false);

        var stored = await ctx.PaymentDetails.AsNoTracking().SingleAsync(p => p.Id == paymentId);
        Assert.Equal("Failed", stored.FinanzOnlineStatus);
        Assert.Equal(1, stored.FinanzOnlineRetryCount);
        Assert.Equal(500, stored.FinanzOnlineError!.Length);
        Assert.EndsWith("...", stored.FinanzOnlineError);
        audit.Verify(
            a => a.LogPaymentOperationAsync(
                "FinanzOnlineRetry",
                "Payment",
                paymentId,
                "system",
                "System",
                It.IsAny<decimal?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                AuditLogStatus.Failed,
                It.IsAny<string?>(),
                It.IsAny<double?>()),
            Times.Once);
    }
}

public sealed class PaymentReceiptReadGapTests
{
    [Fact]
    public async Task ConfirmReceiptReprintAsync_WhenReasonInvalid_RejectsWithoutCreatingReceipt()
    {
        var receipts = new Mock<IReceiptService>();
        var audit = PaymentServiceCoverageHarness.CreateAuditMock();
        var sut = Create(receipts.Object, audit.Object);

        var result = await sut.ConfirmReceiptReprintAsync(
            Guid.NewGuid(),
            new ReceiptReprintRequest { ReprintReasonCode = "NOT_A_REASON" },
            PaymentServiceCoverageHarness.CashierId);

        Assert.False(result.Success);
        Assert.Equal("VALIDATION_INVALID_REASON", result.ErrorCode);
        receipts.Verify(r => r.GetReceiptByPaymentIdAsync(It.IsAny<Guid>()), Times.Never);
        audit.Verify(
            a => a.LogPaymentOperationAsync(
                "ReceiptReprintRejected",
                "Payment",
                It.IsAny<Guid?>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<decimal?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                AuditLogStatus.Failed,
                It.IsAny<string?>(),
                It.IsAny<double?>()),
            Times.Once);
    }

    [Fact]
    public async Task ConfirmReceiptReprintAsync_WhenReceiptMissing_ReturnsNotFound()
    {
        var receipts = new Mock<IReceiptService>();
        receipts.Setup(r => r.GetReceiptByPaymentIdAsync(It.IsAny<Guid>())).ReturnsAsync((ReceiptDTO?)null);
        var sut = Create(receipts.Object, PaymentServiceCoverageHarness.CreateAuditMock().Object);
        var paymentId = Guid.NewGuid();

        var result = await sut.ConfirmReceiptReprintAsync(
            paymentId,
            new ReceiptReprintRequest { ReprintReasonCode = ReceiptReprintReasonCodes.PrinterFailure },
            PaymentServiceCoverageHarness.CashierId);

        Assert.False(result.Success);
        Assert.True(result.NotFound);
        Assert.Equal("NOT_FOUND", result.ErrorCode);
    }

    [Fact]
    public async Task ConfirmReceiptReprintAsync_WhenAuditThrows_StillReturnsReceipt()
    {
        var paymentId = Guid.NewGuid();
        var receipts = new Mock<IReceiptService>();
        receipts.Setup(r => r.GetReceiptByPaymentIdAsync(paymentId))
            .ReturnsAsync(new ReceiptDTO { PaymentId = paymentId, ReceiptNumber = "R-9", GrandTotal = 10m });
        var audit = new Mock<IAuditLogService>();
        audit.Setup(a => a.LogPaymentOperationAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<decimal?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<object?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(), It.IsAny<double?>()))
            .ThrowsAsync(new InvalidOperationException("audit down"));
        var sut = Create(receipts.Object, audit.Object);

        var result = await sut.ConfirmReceiptReprintAsync(
            paymentId,
            new ReceiptReprintRequest
            {
                ReprintReasonCode = ReceiptReprintReasonCodes.CustomerRequest,
                Note = new string('n', 600)
            },
            PaymentServiceCoverageHarness.CashierId);

        Assert.True(result.Success);
        Assert.Equal("R-9", result.Receipt!.ReceiptNumber);
        Assert.Null(result.AuditLogId);
    }

    [Fact]
    public async Task GetReceiptDataAsync_WhenReceiptMissingOrServiceThrows_ReturnsNull()
    {
        var missing = new Mock<IReceiptService>();
        missing.Setup(r => r.GetReceiptByPaymentIdAsync(It.IsAny<Guid>())).ReturnsAsync((ReceiptDTO?)null);
        var throwing = new Mock<IReceiptService>();
        throwing.Setup(r => r.GetReceiptByPaymentIdAsync(It.IsAny<Guid>()))
            .ThrowsAsync(new InvalidOperationException("receipt store down"));

        var missingResult = await Create(missing.Object, PaymentServiceCoverageHarness.CreateAuditMock().Object)
            .GetReceiptDataAsync(Guid.NewGuid(), PaymentServiceCoverageHarness.CashierId);
        var throwingResult = await Create(throwing.Object, PaymentServiceCoverageHarness.CreateAuditMock().Object)
            .GetReceiptDataAsync(Guid.NewGuid());

        Assert.Null(missingResult);
        Assert.Null(throwingResult);
    }

    private static PaymentReceiptReadService Create(IReceiptService receipts, IAuditLogService audit)
    {
        var users = new Mock<IUserService>();
        users.Setup(u => u.GetUserByIdAsync(It.IsAny<string>()))
            .ReturnsAsync(new ApplicationUser { Id = PaymentServiceCoverageHarness.CashierId, Role = "Cashier" });
        return new PaymentReceiptReadService(
            receipts,
            Mock.Of<IGenericRepository<PaymentDetails>>(),
            audit,
            users.Object,
            NullLogger.Instance);
    }
}

public sealed class PaymentBenefitAndQueryGapTests
{
    [Fact]
    public async Task ComputeBenefitEligibilityPreviewAsync_WhenRequestOrCustomerInvalid_ReturnsNull()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, productId, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);
        var customer = await ctx.Customers.FirstAsync(c => c.Id == customerId);
        customer.IsActive = false;
        await ctx.SaveChangesAsync();

        Assert.Null(await sut.ComputeBenefitEligibilityPreviewAsync(null!));
        Assert.Null(await sut.ComputeBenefitEligibilityPreviewAsync(new BenefitEligibilityPreviewRequest
        {
            CustomerId = Guid.Empty,
            CashRegisterId = registerId,
            Items = [new BenefitEligibilityPreviewItemRequest { ProductId = productId, Quantity = 1 }]
        }));
        Assert.Null(await sut.ComputeBenefitEligibilityPreviewAsync(new BenefitEligibilityPreviewRequest
        {
            CustomerId = customerId,
            CashRegisterId = registerId,
            Items = [new BenefitEligibilityPreviewItemRequest { ProductId = productId, Quantity = 1 }]
        }));
        Assert.Null(await sut.ComputeBenefitEligibilityPreviewAsync(new BenefitEligibilityPreviewRequest
        {
            CustomerId = Guid.NewGuid(),
            CashRegisterId = registerId,
            Items = [new BenefitEligibilityPreviewItemRequest { ProductId = productId, Quantity = 1 }]
        }));
    }

    [Fact]
    public async Task ApplyBenefitUsageMutationsAsync_CreatesAndIncrementsUsageRow()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, _, _, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var defId = Guid.NewGuid();
        var sut = CreateBenefitService(ctx);
        var day = DateTime.UtcNow.Date;

        await sut.ApplyBenefitUsageMutationsAsync([]);
        await sut.ApplyBenefitUsageMutationsAsync([new DailyUsageDelta(customerId, defId, day, 1)]);
        await ctx.SaveChangesAsync();
        await sut.ApplyBenefitUsageMutationsAsync([new DailyUsageDelta(customerId, defId, day, 2)]);
        await ctx.SaveChangesAsync();

        var usage = await ctx.BenefitDailyUsages.AsNoTracking().SingleAsync();
        Assert.Equal(customerId, usage.CustomerId);
        Assert.Equal(defId, usage.BenefitDefinitionId);
        Assert.Equal(3, usage.QuantityUsed);
        Assert.Equal(2, usage.Version);
    }

    [Fact]
    public async Task GetPaymentStatisticsAsync_WhenNoPayments_ReturnsZeroTotals()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        var sut = CreateQueryService(ctx);
        var start = DateTime.UtcNow.Date.AddDays(-1);
        var end = DateTime.UtcNow.Date.AddDays(1);

        var stats = await sut.GetPaymentStatisticsAsync(start, end);

        Assert.Equal(0, stats.TotalPayments);
        Assert.Equal(0m, stats.TotalAmount);
        Assert.Equal(0m, stats.AverageAmount);
        Assert.Equal(0, stats.TseSignedPayments);
        Assert.Equal(start, stats.StartDate);
        Assert.Equal(end, stats.EndDate);
        Assert.Empty(stats.PaymentsByMethod);
    }

    [Fact]
    public async Task GetPaymentStatisticsAsync_WhenPaymentItemsAreNotAList_StillCountsTotals()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (_, _, registerId, _) = await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx);
        ctx.PaymentDetails.Add(new PaymentDetails
        {
            CustomerName = "Gast",
            CashierId = PaymentServiceCoverageHarness.CashierId,
            CashRegisterId = registerId,
            TotalAmount = 10m,
            TaxAmount = 0.91m,
            PaymentMethodRaw = "xyz",
            Steuernummer = "ATU12345678",
            TseSignature = "sig",
            PaymentItems = JsonDocument.Parse("{\"not\":\"items\"}"),
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        });
        await ctx.SaveChangesAsync();
        var sut = CreateQueryService(ctx);

        var stats = await sut.GetPaymentStatisticsAsync(DateTime.UtcNow.Date.AddDays(-1), DateTime.UtcNow.Date.AddDays(1));

        Assert.Equal(1, stats.TotalPayments);
        Assert.Equal(10m, stats.TotalAmount);
        Assert.Equal(1, stats.TseSignedPayments);
        Assert.Equal(1, stats.PaymentsByMethod["Unknown"]);
        Assert.Empty(stats.PaymentsByTaxType);
    }

    [Fact]
    public async Task GetPaymentAsync_WhenRepositoryThrows_ReturnsNull()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var repo = new Mock<IGenericRepository<PaymentDetails>>();
        repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ThrowsAsync(new InvalidOperationException("db down"));
        var sut = new PaymentQueryService(
            repo.Object,
            ctx,
            Mock.Of<IPaymentMethodCatalogService>(),
            TenantTestDoubles.PrimaryTenantResolver,
            NullLogger.Instance);

        var payment = await sut.GetPaymentAsync(Guid.NewGuid());

        Assert.Null(payment);
    }

    [Fact]
    public async Task GetCustomerPaymentsAsync_WhenRepositoryThrows_ReturnsEmpty()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var repo = new Mock<IGenericRepository<PaymentDetails>>();
        repo.Setup(r => r.GetPagedAsync(
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<System.Linq.Expressions.Expression<Func<PaymentDetails, bool>>>(),
                It.IsAny<System.Linq.Expressions.Expression<Func<PaymentDetails, object>>>(),
                It.IsAny<bool>()))
            .ThrowsAsync(new InvalidOperationException("db down"));
        var sut = new PaymentQueryService(
            repo.Object,
            ctx,
            Mock.Of<IPaymentMethodCatalogService>(),
            TenantTestDoubles.PrimaryTenantResolver,
            NullLogger.Instance);

        var items = await sut.GetCustomerPaymentsAsync(Guid.NewGuid(), pageNumber: -1, pageSize: 500);

        Assert.Empty(items);
    }

    private static PaymentQueryService CreateQueryService(AppDbContext ctx) =>
        new(
            new GenericRepository<PaymentDetails>(ctx, NullLogger<GenericRepository<PaymentDetails>>.Instance),
            ctx,
            new PaymentMethodCatalogService(ctx, TenantTestDoubles.PrimaryTenantResolver),
            TenantTestDoubles.PrimaryTenantResolver,
            NullLogger.Instance);

    private static PaymentBenefitService CreateBenefitService(AppDbContext ctx) =>
        new(
            ctx,
            new GenericRepository<Customer>(ctx, NullLogger<GenericRepository<Customer>>.Instance),
            TenantTestDoubles.PrimaryTenantResolver,
            Mock.Of<ICountryStrategyContext>(),
            Mock.Of<ITaxStrategyResolver>(),
            Mock.Of<IPricingRuleResolver>(),
            Mock.Of<ICountryTaxTypeRegistry>(),
            chMwstRates: null);
}
