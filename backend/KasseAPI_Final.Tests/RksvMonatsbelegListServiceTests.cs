using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Read-only Monatsbeleg / Jahresbeleg listing. Creation stays on <see cref="RksvSpecialReceiptService"/>.
/// </summary>
public sealed class RksvMonatsbelegListServiceTests
{
    [Fact]
    public async Task ListAsync_WhenTenantMissing_ReturnsEmptyYearOnly()
    {
        await using var ctx = CreateContext();
        var sut = Create(ctx, Guid.Empty);

        var result = await sut.ListAsync(new MonatsbelegListQuery { Year = 2026 });

        Assert.Equal(2026, result.Year);
        Assert.Equal(0, result.Total);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task ListAsync_ReturnsCreatedRows_AndMasksSignature()
    {
        await using var ctx = CreateContext();
        var registerId = await SeedRegisterAsync(ctx);
        ctx.Users.Add(new ApplicationUser
        {
            Id = "cashier1",
            UserName = "cashier1",
            FirstName = "Ada",
            LastName = "Lovelace"
        });
        var paymentId = Guid.NewGuid();
        ctx.PaymentDetails.Add(SpecialReceipt(
            paymentId,
            registerId,
            RksvSpecialReceiptKinds.Monatsbeleg,
            year: 2026,
            month: 3,
            createdBy: "cashier1",
            signature: "aaaaaaaaBBBBBBBBcccccccc"));
        await ctx.SaveChangesAsync();
        var sut = Create(ctx, SystemTenantIds.Platform);

        var result = await sut.ListAsync(new MonatsbelegListQuery { Year = 2026 });

        var row = Assert.Single(result.Items);
        Assert.Equal(paymentId, row.PaymentId);
        Assert.Equal("created", row.Status);
        Assert.Equal("2026-03", row.Period);
        Assert.Equal("Ada Lovelace", row.CreatedBy);
        Assert.Equal("aaaaaaaa…cccccccc", row.TseSignature);
        Assert.False(row.IsJahresbeleg);
        Assert.Equal(RksvSpecialReceiptFinanzOnlineSubmissionStatuses.NotRequired, row.FonStatus);
        Assert.Equal(1, result.Total);
    }

    [Fact]
    public async Task ListAsync_IncludesFailedAutoRun_AndHonorsStatusFilters()
    {
        await using var ctx = CreateContext();
        var registerId = await SeedRegisterAsync(ctx);
        var jahresId = Guid.NewGuid();
        ctx.PaymentDetails.Add(SpecialReceipt(
            jahresId,
            registerId,
            RksvSpecialReceiptKinds.Jahresbeleg,
            year: 2026,
            month: 12,
            createdBy: AutoMonatsbelegCutoff.SystemActorUserId,
            signature: "sig"));
        ctx.RksvSpecialReceiptFinanzOnlineSubmissions.Add(new RksvSpecialReceiptFinanzOnlineSubmission
        {
            PaymentId = jahresId,
            CashRegisterId = registerId,
            Kind = RksvSpecialReceiptKinds.Jahresbeleg,
            Status = RksvSpecialReceiptFinanzOnlineSubmissionStatuses.Pending
        });
        ctx.MonatsbelegAutoRuns.Add(new MonatsbelegAutoRun
        {
            TenantId = SystemTenantIds.Platform,
            CashRegisterId = registerId,
            Year = 2026,
            Month = 4,
            Status = MonatsbelegAutoRunStatuses.Failed,
            AttemptCount = 3,
            LastError = MonatsbelegOpsService.WindowClosedReason,
            LastAttemptUtc = DateTime.UtcNow,
            CorrelationId = "corr-1"
        });
        await ctx.SaveChangesAsync();
        var sut = Create(ctx, SystemTenantIds.Platform);

        var all = await sut.ListAsync(new MonatsbelegListQuery { Year = 2026, Status = "all" });
        var created = await sut.ListAsync(new MonatsbelegListQuery { Year = 2026, Status = "created" });
        var failed = await sut.ListAsync(new MonatsbelegListQuery { Year = 2026, Status = "FAILED" });
        var fonPending = await sut.ListAsync(new MonatsbelegListQuery { Year = 2026, Status = "fon-pending" });

        Assert.Equal(2, all.Total);
        Assert.True(all.HasFailedAutoCreates);
        Assert.True(all.HasMissedAutoCreates);
        Assert.Single(created.Items);
        Assert.Equal("created", Assert.Single(created.Items).Status);
        var failedRow = Assert.Single(failed.Items);
        Assert.Equal("failed", failedRow.Status);
        Assert.Equal(4, failedRow.Month);
        Assert.Equal(3, failedRow.AttemptCount);
        var pending = Assert.Single(fonPending.Items);
        Assert.True(pending.IsJahresbeleg);
        Assert.Equal(RksvSpecialReceiptFinanzOnlineSubmissionStatuses.Pending, pending.FonStatus);
        Assert.True(pending.AutoCreated);
        Assert.Equal(AutoMonatsbelegCutoff.SystemActorRole, pending.CreatedBy);
    }

    [Fact]
    public async Task ListAsync_WhenYearInvalidOrPageInvalid_UsesSafeDefaults()
    {
        await using var ctx = CreateContext();
        var registerId = await SeedRegisterAsync(ctx);
        var viennaYear = AutoMonatsbelegCutoff.ToVienna(DateTime.UtcNow).Year;
        ctx.PaymentDetails.Add(SpecialReceipt(
            Guid.NewGuid(),
            registerId,
            RksvSpecialReceiptKinds.Monatsbeleg,
            year: viennaYear,
            month: 1,
            createdBy: "cashier1",
            signature: "short"));
        ctx.PaymentDetails.Add(SpecialReceipt(
            Guid.NewGuid(),
            registerId,
            RksvSpecialReceiptKinds.Monatsbeleg,
            year: viennaYear,
            month: 0,
            createdBy: "cashier1",
            signature: "short"));
        await ctx.SaveChangesAsync();
        var sut = Create(ctx, SystemTenantIds.Platform);

        var result = await sut.ListAsync(new MonatsbelegListQuery
        {
            Year = 1999,
            PageNumber = 0,
            PageSize = 0
        });

        Assert.Equal(viennaYear, result.Year);
        Assert.Equal(1, result.Total);
        Assert.Single(result.Items);
        Assert.Equal("short", result.Items[0].TseSignature);
    }

    [Fact]
    public async Task ListAsync_WhenRegisterFilterSet_HidesOtherRegisters()
    {
        await using var ctx = CreateContext();
        var first = await SeedRegisterAsync(ctx, "KASSE-01");
        var second = await SeedRegisterAsync(ctx, "KASSE-02");
        ctx.PaymentDetails.Add(SpecialReceipt(Guid.NewGuid(), first, RksvSpecialReceiptKinds.Monatsbeleg, 2026, 2, "cashier1", "sig"));
        ctx.PaymentDetails.Add(SpecialReceipt(Guid.NewGuid(), second, RksvSpecialReceiptKinds.Monatsbeleg, 2026, 2, "cashier1", "sig"));
        await ctx.SaveChangesAsync();
        var sut = Create(ctx, SystemTenantIds.Platform);

        var result = await sut.ListAsync(new MonatsbelegListQuery { Year = 2026, CashRegisterId = first });

        var row = Assert.Single(result.Items);
        Assert.Equal(first, row.CashRegisterId);
        Assert.Equal("KASSE-01", row.RegisterNumber);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"MonatsList_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
    }

    private static RksvMonatsbelegService Create(AppDbContext ctx, Guid tenantId) =>
        new(ctx, TenantTestDoubles.SettingsResolverReturning(tenantId), TimeProvider.System);

    private static async Task<Guid> SeedRegisterAsync(AppDbContext ctx, string number = "KASSE-01")
    {
        TenantTestDoubles.EnsurePlatformTenant(ctx);
        var id = Guid.NewGuid();
        ctx.CashRegisters.Add(new CashRegister
        {
            TenantId = SystemTenantIds.Platform,
            Id = id,
            RegisterNumber = number,
            Location = "Wien",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Open,
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        });
        await ctx.SaveChangesAsync();
        return id;
    }

    private static PaymentDetails SpecialReceipt(
        Guid id,
        Guid registerId,
        string kind,
        int year,
        int month,
        string createdBy,
        string signature) =>
        new()
        {
            Id = id,
            CustomerName = "Gast",
            CashierId = createdBy,
            CreatedBy = createdBy,
            CashRegisterId = registerId,
            TotalAmount = 0m,
            TaxAmount = 0m,
            Steuernummer = "ATU12345678",
            TseSignature = signature,
            IsActive = true,
            RksvSpecialReceiptKind = kind,
            RksvSpecialReceiptYear = year,
            RksvSpecialReceiptMonth = month,
            CreatedAt = DateTime.UtcNow
        };
}
