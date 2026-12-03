using KasseAPI_Final.Constants;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Rksv;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.FinanzOnlineIntegration;
using KasseAPI_Final.Tenancy;
using KasseAPI_Final.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public class RksvMonatsbelegServiceTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"Monatsbeleg_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(
            options,
            TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
    }

    private static RksvSpecialReceiptService CreateService(
        AppDbContext context,
        Mock<ITseService> tseMock,
        Mock<IReceiptSequenceService> receiptSeqMock)
    {
        var companyProfile = new CompanyProfileOptions
        {
            CompanyName = "Test GmbH",
            TaxNumber = "ATU12345678",
            Street = "S1",
            ZipCode = "1010",
            City = "Wien",
            FooterText = ""
        };
        var tseOptions = new TseOptions { TseMode = "Demo" };

        var receiptService = new ReceiptService(
            context,
            new Mock<ILogger<ReceiptService>>().Object,
            tseMock.Object,
            TenantTestDoubles.CompanyProfileProviderReturning(companyProfile),
            Mock.Of<IUserService>(),
            TenantTestDoubles.PrimaryTenantResolver, TenantTestDoubles.ProductionHostEnvironment);

        return new RksvSpecialReceiptService(
            context,
            tseMock.Object,
            receiptSeqMock.Object,
            receiptService,
            TenantTestDoubles.PrimaryTenantResolver,
            TenantTestDoubles.CompanyProfileProviderReturning(companyProfile),
            Options.Create(tseOptions),
            new Mock<ILogger<RksvSpecialReceiptService>>().Object,
            new RksvSpecialReceiptFinanzOnlineSubmissionTracker(context),
            new FinanzOnlineOutboxService(context, new Mock<ILogger<FinanzOnlineOutboxService>>().Object),
            Mock.Of<IReportPdfCaptureService>(),
            Mock.Of<IOptionsMonitor<FinanzOnlineModeOptions>>(o => o.CurrentValue == new FinanzOnlineModeOptions { Mode = "Test" }),
            Mock.Of<IOptionsMonitor<FinanzOnlineCutoverGuardOptions>>(o => o.CurrentValue == new FinanzOnlineCutoverGuardOptions()));
    }

    private static async Task<(Guid RegisterId, RksvSpecialReceiptService Service, Mock<IReceiptSequenceService> Seq)> SeedAsync(AppDbContext context)
    {
        TenantTestDoubles.EnsurePlatformTenant(context);
        context.Customers.Add(new Customer
        {
            Id = WalkInCustomerConstants.GuestCustomerId,
            Name = "Gast",
            Email = "gast@test",
            Phone = "0",
            IsActive = true
        });
        var regId = Guid.NewGuid();
        context.CashRegisters.Add(new CashRegister
        {
            TenantId = SystemTenantIds.Platform,
            Id = regId,
            RegisterNumber = "KASSE-01",
            Location = "T",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Open,
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        });
        await context.SaveChangesAsync();

        var tseMock = new Mock<ITseService>();
        tseMock.Setup(x => x.CreateInvoiceSignatureAsync(
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<decimal>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<string?>(),
                It.IsAny<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?>()))
            .ReturnsAsync((Guid _, string _, decimal _, string _, string? prev, DateTime? _, string? _, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? _) =>
                new TseSignatureResult(RksvTestSignatures.CreateDemoCompactJws(), prev ?? "chain-root"));
        tseMock.Setup(x => x.GetTseCertificateInfoAsync(It.IsAny<string>()))
            .ReturnsAsync(new TseCertificateInfo { CertificateNumber = "cert-test" });

        var receiptSeqMock = new Mock<IReceiptSequenceService>();
        var n = 0;
        receiptSeqMock
            .Setup(x => x.AllocateNextBelegNrInTransactionAsync(
                It.IsAny<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<DateTime>()))
            .ReturnsAsync(() =>
            {
                n++;
                return $"AT-KASSE-01-{DateTime.UtcNow:yyyyMMdd}-{n}";
            });

        var service = CreateService(context, tseMock, receiptSeqMock);
        return (regId, service, receiptSeqMock);
    }

    [Fact]
    public async Task CreateMonatsbelegAsync_PersistsSignedZeroReceipt_AndKind_AndPeriod()
    {
        await using var context = CreateContext();
        var (regId, service, _) = await SeedAsync(context);
        var (y, m) = GetPreviousViennaMonth();

        var resp = await service.CreateMonatsbelegAsync(
            new CreateMonatsbelegRequest
            {
                CashRegisterId = regId,
                Year = y,
                Month = m,
                Reason = "RKSV Monat"
            },
            "cashier-1",
            forcePastMonth: true);

        Assert.NotEqual(Guid.Empty, resp.PaymentId);
        Assert.False(string.IsNullOrEmpty(resp.ReceiptNumber));

        var payment = await context.PaymentDetails.AsNoTracking().FirstAsync(p => p.Id == resp.PaymentId);
        if (m == 12)
        {
            Assert.Equal(RksvSpecialReceiptKinds.Jahresbeleg, payment.RksvSpecialReceiptKind);
            Assert.Equal(y, payment.RksvSpecialReceiptYear);
            Assert.Null(payment.RksvSpecialReceiptMonth);
        }
        else
        {
            Assert.Equal(RksvSpecialReceiptKinds.Monatsbeleg, payment.RksvSpecialReceiptKind);
            Assert.Equal(y, payment.RksvSpecialReceiptYear);
            Assert.Equal(m, payment.RksvSpecialReceiptMonth);
        }

        Assert.Equal(0m, payment.TotalAmount);
        Assert.False(string.IsNullOrEmpty(payment.PrevSignatureValueUsed));
    }

    [Fact]
    public async Task CreateMonatsbelegAsync_DuplicateMonth_Throws()
    {
        await using var context = CreateContext();
        var (regId, service, _) = await SeedAsync(context);
        var (y, m) = GetPreviousViennaMonth();
        var req = new CreateMonatsbelegRequest { CashRegisterId = regId, Year = y, Month = m };
        var first = await service.CreateMonatsbelegAsync(req, "u1", forcePastMonth: true);

        if (m == 12)
        {
            var ex = await Assert.ThrowsAsync<RksvOperationGuardException>(() =>
                service.CreateMonatsbelegAsync(req, "u1", forcePastMonth: true));
            Assert.Equal(RksvGuardErrorCodes.DuplicateJahresbeleg, ex.ErrorCode);
            Assert.Contains("Jahresbeleg", ex.Message, StringComparison.OrdinalIgnoreCase);
            return;
        }

        var second = await service.CreateMonatsbelegAsync(req, "u1", forcePastMonth: true);
        Assert.True(second.Reissued);
        Assert.Equal(first.PaymentId, second.SupersededPaymentId);
        Assert.NotEqual(first.PaymentId, second.PaymentId);
        Assert.NotEqual(first.ReceiptNumber, second.ReceiptNumber);

        var rows = await context.PaymentDetails
            .Where(p => p.CashRegisterId == regId &&
                        p.RksvSpecialReceiptKind == RksvSpecialReceiptKinds.Monatsbeleg)
            .ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Single(rows, p => p.IsActive);
        var prior = Assert.Single(rows, p => p.Id == first.PaymentId);
        Assert.False(prior.IsActive);
        Assert.Equal(first.ReceiptNumber, prior.ReceiptNumber);
        Assert.False(string.IsNullOrWhiteSpace(prior.TseSignature));
        var current = Assert.Single(rows, p => p.Id == second.PaymentId);
        Assert.True(current.IsActive);
        Assert.False(string.IsNullOrWhiteSpace(current.TseSignature));
    }

    [Fact]
    public async Task CreateMonatsbelegAsync_PastMonthWithoutForce_ThrowsRequiresForce()
    {
        await using var context = CreateContext();
        var (regId, service, _) = await SeedAsync(context);
        var (year, month) = GetPreviousViennaMonth();

        var ex = await Assert.ThrowsAsync<RksvOperationGuardException>(() =>
            service.CreateMonatsbelegAsync(
                new CreateMonatsbelegRequest { CashRegisterId = regId, Year = year, Month = month },
                "u1"));
        Assert.Equal(RksvGuardErrorCodes.MonatsbelegPastMonthRequiresForce, ex.ErrorCode);
    }

    [Fact]
    public async Task CreateMonatsbelegAsync_PastMonthWithForce_Succeeds_AndMarksLate()
    {
        await using var context = CreateContext();
        var (regId, service, _) = await SeedAsync(context);
        var (year, month) = GetPreviousViennaMonth();

        var resp = await service.CreateMonatsbelegAsync(
            new CreateMonatsbelegRequest { CashRegisterId = regId, Year = year, Month = month, Reason = "Admin catch-up" },
            "u1",
            forcePastMonth: true);

        Assert.NotEqual(Guid.Empty, resp.PaymentId);
        Assert.True(resp.IsLateCreated);
        Assert.NotNull(resp.IntendedPeriodDate);
        Assert.Equal(year, resp.Year);
        Assert.Equal(month, resp.Month);
        Assert.True(resp.CreatedAtUtc > DateTime.UtcNow.AddMinutes(-5));

        var row = await context.PaymentDetails.AsNoTracking()
            .SingleAsync(p => p.Id == resp.PaymentId);
        Assert.Equal(RksvSpecialReceiptKinds.Monatsbeleg, row.RksvSpecialReceiptKind);
        Assert.Equal(year, row.RksvSpecialReceiptYear);
        Assert.Equal(month, row.RksvSpecialReceiptMonth);
        Assert.True(row.IsLateCreated);
        Assert.Equal("Admin catch-up", row.LateCreationReason);
        Assert.NotNull(row.IntendedPeriodDate);
    }

    [Fact]
    public async Task CreateMonatsbelegAsync_FutureMonth_ThrowsEvenWithForce()
    {
        await using var context = CreateContext();
        var (regId, service, _) = await SeedAsync(context);
        var (year, month) = PostgreSqlUtcDateTime.GetViennaCurrentYearMonth();
        var futureMonth = month == 12 ? 1 : month + 1;
        var futureYear = month == 12 ? year + 1 : year;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateMonatsbelegAsync(
                new CreateMonatsbelegRequest { CashRegisterId = regId, Year = futureYear, Month = futureMonth },
                "u1",
                forcePastMonth: true));
        Assert.Contains("completed (past) Vienna calendar months", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateMonatsbelegAsync_CurrentMonth_ThrowsEvenWithForce()
    {
        await using var context = CreateContext();
        var (regId, service, _) = await SeedAsync(context);
        var (year, month) = PostgreSqlUtcDateTime.GetViennaCurrentYearMonth();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateMonatsbelegAsync(
                new CreateMonatsbelegRequest { CashRegisterId = regId, Year = year, Month = month },
                "u1",
                forcePastMonth: true));
        Assert.Contains("completed (past) Vienna calendar months", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static (int Year, int Month) GetPreviousViennaMonth()
    {
        var (year, month) = PostgreSqlUtcDateTime.GetViennaCurrentYearMonth();
        if (month == 1)
            return (year - 1, 12);
        return (year, month - 1);
    }

    [Fact]
    public async Task GetStaffPerformanceAsync_ExcludesMonatsbelegFromRowCount()
    {
        await using var context = CreateContext();
        TenantTestDoubles.EnsurePlatformTenant(context);
        context.Customers.Add(new Customer
        {
            Id = WalkInCustomerConstants.GuestCustomerId,
            Name = "Gast",
            Email = "gast@test",
            Phone = "0",
            IsActive = true
        });
        var regId = Guid.NewGuid();
        context.CashRegisters.Add(new CashRegister
        {
            TenantId = SystemTenantIds.Platform,
            Id = regId,
            RegisterNumber = "R1",
            Location = "L",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Open,
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        });
        // Fixed Vienna noon: the sale instant and the report day come from one clock.
        var (t0, reportDay) = SaleOnFixedViennaNoon();
        context.PaymentDetails.Add(new PaymentDetails
        {
            Id = Guid.NewGuid(),
            CustomerId = WalkInCustomerConstants.GuestCustomerId,
            CustomerName = "C",
            TableNumber = 1,
            CashierId = "c1",
            TotalAmount = 10m,
            TaxAmount = 1m,
            PaymentMethodRaw = "0",
            Steuernummer = "ATU12345678",
            CashRegisterId = regId,
            TseSignature = "sig-sale",
            TseTimestamp = t0,
            TaxDetails = System.Text.Json.JsonDocument.Parse("{}"),
            PaymentItems = System.Text.Json.JsonDocument.Parse("[]"),
            ReceiptNumber = "R-SALE-1",
            CreatedAt = t0,
            CreatedBy = "c1",
            IsActive = true,
            RksvSpecialReceiptKind = null
        });
        context.PaymentDetails.Add(new PaymentDetails
        {
            Id = Guid.NewGuid(),
            CustomerId = WalkInCustomerConstants.GuestCustomerId,
            CustomerName = "C",
            TableNumber = 0,
            CashierId = "c1",
            TotalAmount = 0m,
            TaxAmount = 0m,
            PaymentMethodRaw = "0",
            Steuernummer = "ATU12345678",
            CashRegisterId = regId,
            TseSignature = "sig-m",
            TseTimestamp = t0,
            TaxDetails = System.Text.Json.JsonDocument.Parse("{}"),
            PaymentItems = System.Text.Json.JsonDocument.Parse("[]"),
            ReceiptNumber = "R-M-1",
            CreatedAt = t0,
            CreatedBy = "c1",
            IsActive = true,
            RksvSpecialReceiptKind = RksvSpecialReceiptKinds.Monatsbeleg,
            RksvSpecialReceiptYear = t0.Year,
            RksvSpecialReceiptMonth = t0.Month
        });
        await context.SaveChangesAsync();

        var reporting = new OperationalReportingService(
            context,
            new Mock<ILogger<OperationalReportingService>>().Object,
            Mock.Of<IAuditLogService>());

        var staff = await reporting.GetStaffPerformanceAsync(reportDay, reportDay, regId, "c1", null, true, false, CancellationToken.None);
        Assert.Single(staff.ByStaff);
        Assert.Equal(1, staff.ByStaff[0].SaleTransactionCount);
        Assert.Equal(10m, staff.ByStaff[0].GrossSalesAmount);
    }

    private static (DateTime SaleAtUtc, DateTime ReportDay) SaleOnFixedViennaNoon()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 4, 11, 0, 0, DateTimeKind.Utc));
        var saleAtUtc = clock.GetUtcNow().UtcDateTime;
        var local = TimeZoneInfo.ConvertTimeFromUtc(saleAtUtc, PostgreSqlUtcDateTime.AustriaTimeZone);
        var reportDay = PostgreSqlUtcDateTime.ViennaCalendarDateMidnightUnspecified(local.Year, local.Month, local.Day);
        return (saleAtUtc, reportDay);
    }

    private sealed class FixedClock(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }
}
