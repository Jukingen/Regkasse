using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Operations;
using KasseAPI_Final.Services.Vouchers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class VoucherIssuanceAndAdminServiceTests
{
    private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OtherTenantId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task IssueAsync_CreatesVoucherAndIssueLedger()
    {
        await using var db = CreateDb();
        var audit = AuditMock();
        var sut = new VoucherIssuanceService(db, audit.Object, NullLogger<VoucherIssuanceService>.Instance);

        var (response, error) = await sut.IssueAsync(
            TenantId,
            "cashier-1",
            "Cashier",
            new IssueVoucherRequest
            {
                Amount = 25.555m,
                Currency = "eur",
                ValidFrom = DateTime.UtcNow.AddMinutes(-1),
                ValidUntil = DateTime.UtcNow.AddYears(1),
            });

        Assert.Null(error);
        Assert.NotNull(response);
        Assert.Equal(25.56m, response!.Amount);
        Assert.False(string.IsNullOrWhiteSpace(response.FullCode));

        var voucher = await db.Vouchers.SingleAsync();
        Assert.Equal(VoucherStatus.Active, voucher.Status);
        Assert.Equal(25.56m, voucher.RemainingAmount);
        Assert.NotEqual(response.FullCode, voucher.CodeHash);

        var ledger = await db.VoucherLedgerEntries.SingleAsync();
        Assert.Equal(VoucherTransactionType.Issue, ledger.Type);
        Assert.Equal(25.56m, ledger.Amount);
        Assert.Equal(25.56m, ledger.BalanceAfter);
        audit.Verify(
            a => a.LogEntityChangeAsync(
                "ISSUE_NON_FISCAL_VOUCHER",
                nameof(Voucher),
                voucher.Id,
                "cashier-1",
                "Cashier",
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>()),
            Times.Once);
    }

    [Fact]
    public async Task IssueAsync_RejectsCurrencyDatesAndUnknownCustomer()
    {
        await using var db = CreateDb();
        var sut = new VoucherIssuanceService(db, AuditMock().Object, NullLogger<VoucherIssuanceService>.Instance);

        Assert.Equal("UNSUPPORTED_CURRENCY", (await sut.IssueAsync(TenantId, "u", "Cashier", ValidIssue(currency: "USD"))).ErrorCode);
        Assert.Equal("INVALID_DATE_RANGE", (await sut.IssueAsync(TenantId, "u", "Cashier", ValidIssue(until: DateTime.UtcNow.AddDays(-2)))).ErrorCode);
        Assert.Equal("CUSTOMER_NOT_FOUND", (await sut.IssueAsync(TenantId, "u", "Cashier", ValidIssue(customerId: Guid.NewGuid()))).ErrorCode);
    }

    [Fact]
    public async Task IssueAsync_BindsActiveCustomer()
    {
        await using var db = CreateDb();
        var customerId = Guid.NewGuid();
        db.Customers.Add(new Customer { Id = customerId, TenantId = TenantId, Name = "Ada", IsActive = true });
        await db.SaveChangesAsync();
        var sut = new VoucherIssuanceService(db, AuditMock().Object, NullLogger<VoucherIssuanceService>.Instance);

        var (response, error) = await sut.IssueAsync(TenantId, "u", "Cashier", ValidIssue(customerId: customerId));

        Assert.Null(error);
        var voucher = await db.Vouchers.SingleAsync(v => v.Id == response!.VoucherId);
        Assert.Equal(customerId, voucher.CustomerId);
    }

    [Fact]
    public async Task ValidateVoucherByCode_ReturnsBalanceAndRedeemCap()
    {
        await using var db = CreateDb();
        const string code = "GUT-TEST-001";
        await SeedVoucherAsync(db, code, remaining: 20m);

        var sut = new VoucherService(db, NullLogger<VoucherService>.Instance);
        var ok = await sut.ValidateVoucherByCodeAsync(TenantId, " gut-test-001 ", 7.5m);
        Assert.True(ok.IsValid);
        Assert.Equal(20m, ok.RemainingAmount);
        Assert.Equal(7.5m, ok.MaxRedeemableAmount);

        var missing = await sut.ValidateVoucherByCodeAsync(TenantId, "NOPE", null);
        Assert.False(missing.IsValid);

        var empty = await sut.ValidateVoucherByCodeAsync(TenantId, "  ", null);
        Assert.Equal(VoucherValidateErrorCodes.InvalidCode, empty.ErrorCode);
    }

    [Fact]
    public async Task ValidateVoucherByCode_RejectsExpiredCancelledAndZeroBalance()
    {
        await using var db = CreateDb();
        await SeedVoucherAsync(db, "EXP-1", remaining: 10m, expires: DateTime.UtcNow.AddMinutes(-1));
        await SeedVoucherAsync(db, "CAN-1", remaining: 10m, status: VoucherStatus.Cancelled);
        await SeedVoucherAsync(db, "ZERO-1", remaining: 0m, status: VoucherStatus.Redeemed);
        var sut = new VoucherService(db, NullLogger<VoucherService>.Instance);

        Assert.Equal(VoucherValidateErrorCodes.Expired, (await sut.ValidateVoucherByCodeAsync(TenantId, "EXP-1", null)).ErrorCode);
        Assert.False((await sut.ValidateVoucherByCodeAsync(TenantId, "CAN-1", null)).IsValid);
        Assert.Equal(VoucherValidateErrorCodes.NoBalance, (await sut.ValidateVoucherByCodeAsync(TenantId, "ZERO-1", null)).ErrorCode);
        Assert.False((await sut.ValidateVoucherByCodeAsync(OtherTenantId, "EXP-1", null)).IsValid);
    }

    [Fact]
    public async Task AdminCreateListDetailLedgerCancelAndVerify()
    {
        await using var db = CreateDb();
        var ops = new Mock<IOperationLogService>();
        ops.Setup(o => o.LogAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OperationLog());
        var sut = new AdminVoucherService(db, NullLogger<AdminVoucherService>.Instance, ops.Object);

        var (created, createError) = await sut.CreateAsync(
            TenantId,
            "admin-1",
            new CreateAdminVoucherRequest { InitialAmount = 40m, Currency = "EUR", Note = "  promo  " });
        Assert.Null(createError);
        Assert.NotNull(created);

        var list = await sut.ListAsync(TenantId, 1, 20, q: null);
        Assert.Equal(1, list.TotalCount);
        Assert.Equal(created!.Id, list.Items[0].Id);

        var detail = await sut.GetDetailAsync(TenantId, created.Id);
        Assert.Equal("promo", detail!.InternalNote);
        Assert.Null(await sut.GetDetailAsync(OtherTenantId, created.Id));

        var ledger = await sut.GetLedgerAsync(TenantId, created.Id);
        Assert.Single(ledger);
        Assert.Equal("Issue", ledger[0].Type);
        Assert.Empty(await sut.GetLedgerAsync(TenantId, Guid.NewGuid()));

        var verifyOk = await sut.VerifyCodeMatchesAsync(TenantId, created.Id, created.PlaintextCode);
        Assert.True(verifyOk.Response!.Matches);
        var verifyBad = await sut.VerifyCodeMatchesAsync(TenantId, created.Id, "WRONG");
        Assert.False(verifyBad.Response!.Matches);
        Assert.Equal("CODE_REQUIRED", (await sut.VerifyCodeMatchesAsync(TenantId, created.Id, " ")).ErrorCode);
        Assert.Equal("NOT_FOUND", (await sut.VerifyCodeMatchesAsync(TenantId, Guid.NewGuid(), created.PlaintextCode)).ErrorCode);

        Assert.Equal("REASON_TOO_SHORT", (await sut.CancelAsync(TenantId, "admin-1", created.Id, "no")).ErrorCode);
        var cancelled = await sut.CancelAsync(TenantId, "admin-1", created.Id, "customer request");
        Assert.True(cancelled.Ok);

        var after = await db.Vouchers.SingleAsync(v => v.Id == created.Id);
        Assert.Equal(VoucherStatus.Cancelled, after.Status);
        Assert.Equal(0m, after.RemainingAmount);
        Assert.Equal(2, await db.VoucherLedgerEntries.CountAsync(e => e.VoucherId == created.Id));
        Assert.Contains(await db.VoucherLedgerEntries.ToListAsync(), e => e.Type == VoucherTransactionType.Cancel && e.Amount == -40m);

        Assert.Equal("ALREADY_CANCELLED", (await sut.CancelAsync(TenantId, "admin-1", created.Id, "again please")).ErrorCode);
        Assert.Equal("NOT_FOUND", (await sut.CancelAsync(TenantId, "admin-1", Guid.NewGuid(), "missing row")).ErrorCode);
    }

    [Fact]
    public async Task AdminCreate_RejectsCurrencyAndExpiry()
    {
        await using var db = CreateDb();
        var sut = new AdminVoucherService(db, NullLogger<AdminVoucherService>.Instance, Mock.Of<IOperationLogService>());

        Assert.Equal("UNSUPPORTED_CURRENCY", (await sut.CreateAsync(TenantId, "a", new CreateAdminVoucherRequest { InitialAmount = 1, Currency = "CHF" })).ErrorCode);
        Assert.Equal("EXPIRY_REQUIRED", (await sut.CreateAsync(TenantId, "a", new CreateAdminVoucherRequest { InitialAmount = 1, ExpiryMode = "Custom" })).ErrorCode);
        Assert.Equal("EXPIRY_INVALID", (await sut.CreateAsync(TenantId, "a", new CreateAdminVoucherRequest { InitialAmount = 1, ExpiryMode = "Custom", ExpiresAtUtc = DateTime.UtcNow.AddDays(-1) })).ErrorCode);
        Assert.Equal("EXPIRY_MODE_INVALID", (await sut.CreateAsync(TenantId, "a", new CreateAdminVoucherRequest { InitialAmount = 1, ExpiryMode = "Soon" })).ErrorCode);
    }

    [Fact]
    public async Task AdminCancel_RejectsRedeemedVoucher()
    {
        await using var db = CreateDb();
        var voucher = await SeedVoucherAsync(db, "RED-1", remaining: 0m, status: VoucherStatus.Redeemed);
        var sut = new AdminVoucherService(db, NullLogger<AdminVoucherService>.Instance, Mock.Of<IOperationLogService>());
        Assert.Equal("NOT_CANCELLABLE", (await sut.CancelAsync(TenantId, "a", voucher.Id, "too late now")).ErrorCode);
    }

    [Theory]
    [InlineData(true)]
    public void ValidationRules_CoverTenantAndAmount(bool _)
    {
        var voucher = new Voucher
        {
            TenantId = TenantId,
            Status = VoucherStatus.Active,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            ExpiresAtUtc = DateTime.UtcNow.AddDays(1),
            RemainingAmount = 10m,
            InitialAmount = 10m,
        };

        Assert.True(VoucherValidationRules.Evaluate(voucher, DateTime.UtcNow, TenantId, 10m).IsRedeemable);
        Assert.Equal(VoucherValidateErrorCodes.AmountExceedsBalance, VoucherValidationRules.Evaluate(voucher, DateTime.UtcNow, TenantId, 10.02m).ErrorCode);
        Assert.False(VoucherValidationRules.Evaluate(voucher, DateTime.UtcNow, OtherTenantId).IsRedeemable);
        voucher.ValidFromUtc = DateTime.UtcNow.AddDays(1);
        Assert.False(VoucherValidationRules.Evaluate(voucher, DateTime.UtcNow, TenantId).IsRedeemable);
    }

    private static IssueVoucherRequest ValidIssue(
        string currency = "EUR",
        DateTime? until = null,
        Guid? customerId = null) =>
        new()
        {
            Amount = 10m,
            Currency = currency,
            ValidFrom = DateTime.UtcNow.AddMinutes(-5),
            ValidUntil = until ?? DateTime.UtcNow.AddMonths(6),
            CustomerId = customerId,
        };

    private static Mock<IAuditLogService> AuditMock()
    {
        var audit = new Mock<IAuditLogService>();
        audit.Setup(a => a.LogEntityChangeAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(), It.IsAny<string?>()))
            .ReturnsAsync(new AuditLog());
        return audit;
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("VoucherAdm_" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(TenantId));
    }

    private static async Task<Voucher> SeedVoucherAsync(
        AppDbContext db,
        string code,
        decimal remaining,
        DateTime? expires = null,
        VoucherStatus status = VoucherStatus.Active)
    {
        var normalized = VoucherCodeHasher.NormalizeCode(code);
        var voucher = new Voucher
        {
            TenantId = TenantId,
            CodeHash = VoucherCodeHasher.HashNormalized(normalized),
            MaskedCode = "****" + normalized[^3..],
            InitialAmount = Math.Max(remaining, 10m),
            RemainingAmount = remaining,
            Currency = "EUR",
            Status = status,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            ExpiresAtUtc = expires ?? DateTime.UtcNow.AddYears(1),
            CreatedByUserId = "seed",
            CreatedAtUtc = DateTime.UtcNow,
        };
        db.Vouchers.Add(voucher);
        await db.SaveChangesAsync();
        return voucher;
    }
}
