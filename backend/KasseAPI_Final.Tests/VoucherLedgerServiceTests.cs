using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Vouchers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class VoucherLedgerServiceTests
{
    private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public void IsVoucherLegacyPayment_MatchesNumericVoucherMethod()
    {
        using var db = CreateDb();
        var sut = new PaymentVoucherLedgerService(db, NullLogger.Instance);
        Assert.True(sut.IsVoucherLegacyPayment(((int)PaymentMethod.Voucher).ToString()));
        Assert.False(sut.IsVoucherLegacyPayment("0"));
    }

    [Fact]
    public async Task BuildPlan_RedeemsSingleAndSplitCodes()
    {
        await using var db = CreateDb();
        var registerId = await SeedRegisterAsync(db);
        await SeedVoucherAsync(db, "AAA-111", 30m);
        await SeedVoucherAsync(db, "BBB-222", 20m);
        var sut = new PaymentVoucherLedgerService(db, NullLogger.Instance);

        var single = await sut.BuildVoucherRedemptionPlanAsync(
            TenantId,
            registerId,
            12m,
            new PaymentMethodRequest { Method = "voucher", VoucherCode = "aaa-111" },
            CancellationToken.None);
        Assert.Null(single.Error);
        Assert.Single(single.Lines!);
        Assert.Equal(12m, single.Lines![0].Amount);

        var split = await sut.BuildVoucherRedemptionPlanAsync(
            TenantId,
            registerId,
            15m,
            new PaymentMethodRequest
            {
                Method = "voucher",
                VoucherRedemptions =
                [
                    new VoucherRedemptionRequestItem { Code = "AAA-111", Amount = 10m },
                    new VoucherRedemptionRequestItem { Code = "BBB-222", Amount = 5m },
                ],
            },
            CancellationToken.None);
        Assert.Null(split.Error);
        Assert.Equal(2, split.Lines!.Count);
    }

    [Fact]
    public async Task BuildPlan_RejectsMismatchedTotalMissingRegisterAndBadCurrency()
    {
        await using var db = CreateDb();
        var registerId = await SeedRegisterAsync(db);
        await SeedVoucherAsync(db, "AAA-111", 30m);
        var sut = new PaymentVoucherLedgerService(db, NullLogger.Instance);

        var mismatch = await sut.BuildVoucherRedemptionPlanAsync(
            TenantId, registerId, 10m,
            new PaymentMethodRequest
            {
                VoucherRedemptions = [new VoucherRedemptionRequestItem { Code = "AAA-111", Amount = 4m }],
            },
            CancellationToken.None);
        Assert.False(mismatch.Error!.Success);

        var noRegister = await sut.BuildVoucherRedemptionPlanAsync(
            TenantId, Guid.NewGuid(), 10m,
            new PaymentMethodRequest { VoucherCode = "AAA-111" },
            CancellationToken.None);
        Assert.False(noRegister.Error!.Success);

        var voucher = await db.Vouchers.SingleAsync();
        voucher.Currency = "CHF";
        await db.SaveChangesAsync();
        var currency = await sut.BuildVoucherRedemptionPlanAsync(
            TenantId, registerId, 10m,
            new PaymentMethodRequest { VoucherCode = "AAA-111" },
            CancellationToken.None);
        Assert.False(currency.Error!.Success);
    }

    [Fact]
    public async Task ApplyRedemption_WritesRedeemLedgerAndUpdatesBalance()
    {
        await using var db = CreateDb();
        var voucher = await SeedVoucherAsync(db, "AAA-111", 30m);
        var payment = new PaymentDetails { Id = Guid.NewGuid(), TotalAmount = 12m };
        var receiptId = Guid.NewGuid();
        var sut = new PaymentVoucherLedgerService(db, NullLogger.Instance);

        var error = await sut.ApplyVoucherRedemptionsInCurrentTransactionAsync(
            TenantId,
            "cashier-1",
            payment,
            receiptId,
            [new VoucherRedeemLine { Voucher = voucher, Amount = 12m }],
            "pay-1",
            CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Null(error);
        var updated = await db.Vouchers.SingleAsync();
        Assert.Equal(18m, updated.RemainingAmount);
        Assert.Equal(VoucherStatus.PartiallyRedeemed, updated.Status);
        var ledger = await db.VoucherLedgerEntries.SingleAsync();
        Assert.Equal(VoucherTransactionType.Redeem, ledger.Type);
        Assert.Equal(-12m, ledger.Amount);
        Assert.Equal(18m, ledger.BalanceAfter);
        Assert.Equal(payment.Id, ledger.PaymentId);
        Assert.Equal(receiptId, ledger.ReceiptId);
    }

    [Fact]
    public async Task ApplyRedemption_FullAmountMarksRedeemed_AndRejectsOverdraft()
    {
        await using var db = CreateDb();
        var voucher = await SeedVoucherAsync(db, "AAA-111", 10m);
        var sut = new PaymentVoucherLedgerService(db, NullLogger.Instance);

        var over = await sut.ApplyVoucherRedemptionsInCurrentTransactionAsync(
            TenantId, "u", new PaymentDetails { Id = Guid.NewGuid() }, Guid.NewGuid(),
            [new VoucherRedeemLine { Voucher = voucher, Amount = 11m }],
            null, CancellationToken.None);
        Assert.NotNull(over);

        var ok = await sut.ApplyVoucherRedemptionsInCurrentTransactionAsync(
            TenantId, "u", new PaymentDetails { Id = Guid.NewGuid() }, Guid.NewGuid(),
            [new VoucherRedeemLine { Voucher = voucher, Amount = 10m }],
            null, CancellationToken.None);
        await db.SaveChangesAsync();
        Assert.Null(ok);
        Assert.Equal(VoucherStatus.Redeemed, (await db.Vouchers.SingleAsync()).Status);
        Assert.Equal(0m, (await db.Vouchers.SingleAsync()).RemainingAmount);
    }

    [Fact]
    public async Task StornoRefund_RestoresBalanceAndIsIdempotent()
    {
        await using var db = CreateDb();
        var voucher = await SeedVoucherAsync(db, "AAA-111", 30m);
        var originalPaymentId = Guid.NewGuid();
        var sut = new PaymentVoucherLedgerService(db, NullLogger.Instance);

        await sut.ApplyVoucherRedemptionsInCurrentTransactionAsync(
            TenantId, "u", new PaymentDetails { Id = originalPaymentId }, Guid.NewGuid(),
            [new VoucherRedeemLine { Voucher = voucher, Amount = 10m }],
            "orig", CancellationToken.None);
        await db.SaveChangesAsync();

        var stornoPaymentId = Guid.NewGuid();
        var stornoReceiptId = Guid.NewGuid();
        await sut.ApplyVoucherRefundsForStornoAsync(
            originalPaymentId, stornoPaymentId, stornoReceiptId, TenantId, "u", "storno-1", CancellationToken.None);
        await db.SaveChangesAsync();

        var restored = await db.Vouchers.SingleAsync();
        Assert.Equal(30m, restored.RemainingAmount);
        Assert.Equal(VoucherStatus.Active, restored.Status);
        Assert.Equal(1, await db.VoucherLedgerEntries.CountAsync(e => e.Type == VoucherTransactionType.Refund));

        await sut.ApplyVoucherRefundsForStornoAsync(
            originalPaymentId, stornoPaymentId, stornoReceiptId, TenantId, "u", "storno-1", CancellationToken.None);
        await db.SaveChangesAsync();
        Assert.Equal(1, await db.VoucherLedgerEntries.CountAsync(e => e.Type == VoucherTransactionType.Refund));
        Assert.Equal(30m, (await db.Vouchers.SingleAsync()).RemainingAmount);
    }

    [Fact]
    public async Task StornoRefund_NoRedeemRows_IsNoOp()
    {
        await using var db = CreateDb();
        var sut = new PaymentVoucherLedgerService(db, NullLogger.Instance);
        await sut.ApplyVoucherRefundsForStornoAsync(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), TenantId, "u", null, CancellationToken.None);
        Assert.Equal(0, await db.VoucherLedgerEntries.CountAsync());
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("VoucherLed_" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(TenantId));
    }

    private static async Task<Guid> SeedRegisterAsync(AppDbContext db)
    {
        var id = Guid.NewGuid();
        db.CashRegisters.Add(new CashRegister
        {
            Id = id,
            TenantId = TenantId,
            RegisterNumber = "K1",
            Location = "Wien",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Closed,
            IsActive = true,
        });
        await db.SaveChangesAsync();
        return id;
    }

    private static async Task<Voucher> SeedVoucherAsync(AppDbContext db, string code, decimal remaining)
    {
        var normalized = VoucherCodeHasher.NormalizeCode(code);
        var voucher = new Voucher
        {
            TenantId = TenantId,
            CodeHash = VoucherCodeHasher.HashNormalized(normalized),
            MaskedCode = "****111",
            InitialAmount = remaining,
            RemainingAmount = remaining,
            Currency = "EUR",
            Status = VoucherStatus.Active,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            ExpiresAtUtc = DateTime.UtcNow.AddYears(1),
            CreatedByUserId = "seed",
            CreatedAtUtc = DateTime.UtcNow,
        };
        db.Vouchers.Add(voucher);
        await db.SaveChangesAsync();
        return voucher;
    }
}
