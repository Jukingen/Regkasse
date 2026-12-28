using System.ComponentModel.DataAnnotations;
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
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public class RksvNullbelegServiceTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"Nullbeleg_{Guid.NewGuid():N}")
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

        var loggerReceipt = new Mock<ILogger<ReceiptService>>().Object;
        var receiptService = new ReceiptService(
            context,
            loggerReceipt,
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

    private static async Task<(Guid RegisterId, RksvSpecialReceiptService Service, Mock<ITseService> Tse, Mock<IReceiptSequenceService> Seq)> SeedAndBuildAsync(
        AppDbContext context,
        RegisterStatus status = RegisterStatus.Open,
        Guid? registerTenantId = null)
    {
        TenantTestDoubles.EnsurePlatformTenant(context);
        var ownerTenantId = registerTenantId ?? SystemTenantIds.Platform;
        if (ownerTenantId != SystemTenantIds.Platform)
            TenantTestDoubles.EnsureTenant(context, ownerTenantId);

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
            TenantId = ownerTenantId,
            Id = regId,
            RegisterNumber = "KASSE-01",
            Location = "T",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = status,
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        });
        await context.SaveChangesAsync();

        var demoJws = RksvTestSignatures.CreateDemoCompactJws();
        var tseMock = new Mock<ITseService>();
        tseMock.Setup(x => x.CreateInvoiceSignatureAsync(
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<decimal>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<string?>(),
                It.IsAny<IDbContextTransaction?>()))
            .ReturnsAsync(new TseSignatureResult(demoJws, "chain-prev"));
        tseMock.Setup(x => x.GetTseCertificateInfoAsync(It.IsAny<string>()))
            .ReturnsAsync(new TseCertificateInfo { CertificateNumber = "cert-test" });

        var receiptSeqMock = new Mock<IReceiptSequenceService>();
        receiptSeqMock
            .Setup(x => x.AllocateNextBelegNrInTransactionAsync(
                It.IsAny<IDbContextTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<DateTime>()))
            .ReturnsAsync("AT-KASSE-01-20260131-42");

        var service = CreateService(context, tseMock, receiptSeqMock);
        return (regId, service, tseMock, receiptSeqMock);
    }

    [Fact]
    public async Task CreateNullbelegAsync_PersistsPaymentInvoiceReceipt_AndMarksKind()
    {
        await using var context = CreateContext();
        var (regId, service, tseMock, receiptSeqMock) = await SeedAndBuildAsync(context);

        var anchor = new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Unspecified);
        var req = new CreateNullbelegRequest
        {
            CashRegisterId = regId,
            Year = 2026,
            Month = 1,
            Reason = "Monats-Nullbeleg"
        };

        var resp = await service.CreateNullbelegAsync(req, "manager-1");

        Assert.NotEqual(Guid.Empty, resp.PaymentId);
        Assert.NotEqual(Guid.Empty, resp.InvoiceId);
        Assert.NotEqual(Guid.Empty, resp.ReceiptId);
        Assert.Equal("AT-KASSE-01-20260131-42", resp.ReceiptNumber);
        Assert.False(resp.ActsAsJahresbeleg);

        var payment = await context.PaymentDetails.AsNoTracking().FirstAsync(p => p.Id == resp.PaymentId);
        Assert.Equal(RksvSpecialReceiptKinds.Nullbeleg, payment.RksvSpecialReceiptKind);
        Assert.Equal(2026, payment.RksvSpecialReceiptYear);
        Assert.Equal(1, payment.RksvSpecialReceiptMonth);
        Assert.Equal(0m, payment.TotalAmount);
        Assert.Equal(0m, payment.TaxAmount);
        Assert.Equal("[]", payment.PaymentItems.RootElement.GetRawText());

        var invoice = await context.Invoices.AsNoTracking().FirstAsync(i => i.Id == resp.InvoiceId);
        Assert.Equal(payment.Id, invoice.SourcePaymentId);
        Assert.Equal(0m, invoice.TotalAmount);

        var receipt = await context.Receipts.AsNoTracking().FirstAsync(r => r.ReceiptId == resp.ReceiptId);
        Assert.Equal("AT-KASSE-01-20260131-42", receipt.ReceiptNumber);
        Assert.False(string.IsNullOrEmpty(receipt.QrCodePayload));
        Assert.Equal("chain-prev", receipt.PrevSignatureValue);

        receiptSeqMock.Verify(
            x => x.AllocateNextBelegNrInTransactionAsync(
                It.IsAny<IDbContextTransaction>(),
                regId,
                "KASSE-01",
                anchor),
            Times.Once);

        tseMock.Verify(
            x => x.CreateInvoiceSignatureAsync(
                regId,
                "AT-KASSE-01-20260131-42",
                0m,
                "KASSE-01",
                It.IsAny<string?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<string?>(),
                It.IsAny<IDbContextTransaction?>()),
            Times.Once);
    }

    [Fact]
    public async Task Nullbeleg_WithFiskaly_CreatesZeroReceipt()
    {
        await using var context = CreateContext();
        var (regId, _, _, receiptSeqMock) = await SeedAndBuildAsync(context);
        const string fiskalyCode =
            "_R1-AT1_KASSE-01_0_2026-01-31T12:00:00_0,00_0,00_0,00_0,00_0,00_abc_123_0_sig";
        var tseMock = new Mock<ITseService>();
        tseMock.Setup(x => x.CreateInvoiceSignatureAsync(
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<decimal>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<string?>(),
                It.IsAny<IDbContextTransaction?>()))
            .ReturnsAsync(new TseSignatureResult(
                fiskalyCode,
                "fiskaly-prev",
                CertificateThumbprint: "fiskaly-thumb",
                FiskalyQrCodeData: fiskalyCode,
                SigningProvider: "Fiskaly"));
        tseMock.Setup(x => x.GetTseCertificateInfoAsync(It.IsAny<string>()))
            .ReturnsAsync(new TseCertificateInfo { CertificateNumber = "fiskaly-cert" });

        var service = CreateService(context, tseMock, receiptSeqMock);
        var resp = await service.CreateNullbelegAsync(
            new CreateNullbelegRequest
            {
                CashRegisterId = regId,
                Year = 2026,
                Month = 2,
                Reason = "Fiskaly-Nullbeleg"
            },
            "manager-1");

        var payment = await context.PaymentDetails.AsNoTracking().FirstAsync(p => p.Id == resp.PaymentId);
        Assert.Equal(RksvSpecialReceiptKinds.Nullbeleg, payment.RksvSpecialReceiptKind);
        Assert.Equal(0m, payment.TotalAmount);
        Assert.Equal(fiskalyCode, payment.TseSignature);
        tseMock.Verify(
            x => x.CreateInvoiceSignatureAsync(
                regId,
                It.IsAny<string>(),
                0m,
                "KASSE-01",
                It.IsAny<string?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<string?>(),
                It.IsAny<IDbContextTransaction?>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateNullbelegAsync_December_DefaultsActsAsJahresbeleg()
    {
        await using var context = CreateContext();
        var (regId, service, _, receiptSeqMock) = await SeedAndBuildAsync(context);
        receiptSeqMock
            .Setup(x => x.AllocateNextBelegNrInTransactionAsync(
                It.IsAny<IDbContextTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<DateTime>()))
            .ReturnsAsync("AT-KASSE-01-20261231-1");

        var resp = await service.CreateNullbelegAsync(
            new CreateNullbelegRequest { CashRegisterId = regId, Year = 2026, Month = 12 },
            "manager-1");

        Assert.True(resp.ActsAsJahresbeleg);
        var payment = await context.PaymentDetails.AsNoTracking().FirstAsync(p => p.Id == resp.PaymentId);
        Assert.True(payment.RksvNullbelegActsAsJahresbeleg);
    }

    [Fact]
    public async Task CreateNullbelegAsync_OmitsYearAndMonth_DefaultsToCurrentViennaPeriod()
    {
        await using var context = CreateContext();
        var (regId, service, _, _) = await SeedAndBuildAsync(context);

        var (viennaYear, viennaMonth) = KasseAPI_Final.Time.PostgreSqlUtcDateTime.GetViennaCurrentYearMonth();
        var resp = await service.CreateNullbelegAsync(
            new CreateNullbelegRequest { CashRegisterId = regId, Reason = "default period" },
            "manager-1");

        var payment = await context.PaymentDetails.AsNoTracking().FirstAsync(p => p.Id == resp.PaymentId);
        Assert.Equal(viennaYear, payment.RksvSpecialReceiptYear);
        Assert.Equal(viennaMonth, payment.RksvSpecialReceiptMonth);
    }

    [Fact]
    public async Task CreateNullbelegAsync_DuplicateMonth_Throws()
    {
        await using var context = CreateContext();
        var (regId, service, _, _) = await SeedAndBuildAsync(context);

        var req = new CreateNullbelegRequest { CashRegisterId = regId, Year = 2026, Month = 3 };
        await service.CreateNullbelegAsync(req, "u1");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateNullbelegAsync(req, "u1"));
        Assert.Contains("Nullbeleg already exists", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CreatePaymentRequest_ZeroTotalAmount_FailsDataAnnotations()
    {
        var req = new CreatePaymentRequest
        {
            CustomerId = Guid.NewGuid(),
            Items = new List<PaymentItemRequest>
            {
                new() { ProductId = Guid.NewGuid(), Quantity = 1, TaxType = TaxType.Standard }
            },
            Payment = new PaymentMethodRequest { Method = "cash", TseRequired = true },
            TableNumber = 1,
            TotalAmount = 0m,
            CashRegisterId = Guid.NewGuid(),
            Steuernummer = "ATU12345678"
        };
        var results = new List<ValidationResult>();
        var ok = Validator.TryValidateObject(req, new ValidationContext(req), results, validateAllProperties: true);
        Assert.False(ok);
        Assert.Contains(results, r => r.MemberNames.Contains(nameof(CreatePaymentRequest.TotalAmount)));
    }

    [Fact]
    public async Task CreateNullbelegAsync_DecommissionedRegister_ThrowsAndCreatesNoRow()
    {
        await using var context = CreateContext();
        var (regId, service, _, _) = await SeedAndBuildAsync(context, RegisterStatus.Decommissioned);

        var ex = await Assert.ThrowsAsync<RksvOperationGuardException>(() =>
            service.CreateNullbelegAsync(
                new CreateNullbelegRequest { CashRegisterId = regId, Year = 2026, Month = 1 },
                "u1"));

        Assert.Equal(RksvGuardErrorCodes.RegisterDecommissioned, ex.ErrorCode);
        Assert.Empty(await context.PaymentDetails.ToListAsync());
    }

    [Fact]
    public async Task CreateNullbelegAsync_OtherTenantRegister_ThrowsAndCreatesNoRow()
    {
        await using var context = CreateContext();
        var otherTenantId = Guid.NewGuid();
        var (regId, service, _, _) = await SeedAndBuildAsync(context, RegisterStatus.Open, otherTenantId);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateNullbelegAsync(
                new CreateNullbelegRequest { CashRegisterId = regId, Year = 2026, Month = 1 },
                "u1"));

        Assert.Contains("Cash register not found for the current tenant", ex.Message, StringComparison.Ordinal);
        Assert.Empty(await context.PaymentDetails.IgnoreQueryFilters().ToListAsync());
        var register = await context.CashRegisters.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(r => r.Id == regId);
        Assert.Equal(otherTenantId, register.TenantId);
    }

    [Fact]
    public async Task CreateNullbelegAsync_PersistsTseSignatureAndPreviousSignature()
    {
        await using var context = CreateContext();
        var (regId, service, tseMock, _) = await SeedAndBuildAsync(context);

        var resp = await service.CreateNullbelegAsync(
            new CreateNullbelegRequest { CashRegisterId = regId, Year = 2026, Month = 1 },
            "manager-1");

        var payment = await context.PaymentDetails.AsNoTracking().SingleAsync(p => p.Id == resp.PaymentId);
        Assert.False(string.IsNullOrEmpty(payment.TseSignature));
        Assert.Equal("chain-prev", payment.PrevSignatureValueUsed);
        tseMock.Verify(
            x => x.CreateInvoiceSignatureAsync(
                regId,
                "AT-KASSE-01-20260131-42",
                0m,
                "KASSE-01",
                It.IsAny<string?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<string?>(),
                It.IsAny<IDbContextTransaction?>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateNullbelegAsync_December_ExplicitActsAsJahresbelegFalse()
    {
        await using var context = CreateContext();
        var (regId, service, _, receiptSeqMock) = await SeedAndBuildAsync(context);
        receiptSeqMock
            .Setup(x => x.AllocateNextBelegNrInTransactionAsync(
                It.IsAny<IDbContextTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<DateTime>()))
            .ReturnsAsync("AT-KASSE-01-20261231-1");

        var resp = await service.CreateNullbelegAsync(
            new CreateNullbelegRequest
            {
                CashRegisterId = regId,
                Year = 2026,
                Month = 12,
                ActsAsJahresbeleg = false
            },
            "manager-1");

        Assert.False(resp.ActsAsJahresbeleg);
        var payment = await context.PaymentDetails.AsNoTracking().FirstAsync(p => p.Id == resp.PaymentId);
        Assert.False(payment.RksvNullbelegActsAsJahresbeleg);
        Assert.Equal(RksvSpecialReceiptKinds.Nullbeleg, payment.RksvSpecialReceiptKind);
    }

    [Fact]
    public async Task CreateNullbelegAsync_NonDecember_ExplicitActsAsJahresbelegTrue()
    {
        await using var context = CreateContext();
        var (regId, service, _, _) = await SeedAndBuildAsync(context);

        var resp = await service.CreateNullbelegAsync(
            new CreateNullbelegRequest
            {
                CashRegisterId = regId,
                Year = 2026,
                Month = 1,
                ActsAsJahresbeleg = true
            },
            "manager-1");

        Assert.True(resp.ActsAsJahresbeleg);
        var payment = await context.PaymentDetails.AsNoTracking().FirstAsync(p => p.Id == resp.PaymentId);
        Assert.True(payment.RksvNullbelegActsAsJahresbeleg);
        Assert.Equal(RksvSpecialReceiptKinds.Nullbeleg, payment.RksvSpecialReceiptKind);
    }

    [Fact]
    public async Task CreateJahresbelegAsync_SucceedsAfterDecemberNullbelegActsAsJahresbeleg()
    {
        await using var context = CreateContext();
        var (regId, service, _, receiptSeqMock) = await SeedAndBuildAsync(context);
        var n = 0;
        receiptSeqMock
            .Setup(x => x.AllocateNextBelegNrInTransactionAsync(
                It.IsAny<IDbContextTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<DateTime>()))
            .ReturnsAsync(() =>
            {
                n++;
                return $"AT-KASSE-01-20261231-{n}";
            });

        var (year, _) = PostgreSqlUtcDateTime.GetViennaCurrentYearMonth();
        var nullbeleg = await service.CreateNullbelegAsync(
            new CreateNullbelegRequest
            {
                CashRegisterId = regId,
                Year = year,
                Month = 12,
                ActsAsJahresbeleg = true
            },
            "manager-1");

        Assert.True(nullbeleg.ActsAsJahresbeleg);

        var jahres = await service.CreateJahresbelegAsync(
            new CreateJahresbelegRequest { CashRegisterId = regId, Year = year },
            "manager-1");

        Assert.NotEqual(Guid.Empty, jahres.PaymentId);
        Assert.NotEqual(nullbeleg.PaymentId, jahres.PaymentId);

        var rows = await context.PaymentDetails.AsNoTracking()
            .Where(p => p.CashRegisterId == regId)
            .ToListAsync();
        Assert.Contains(rows, p => p.Id == nullbeleg.PaymentId && p.RksvSpecialReceiptKind == RksvSpecialReceiptKinds.Nullbeleg);
        Assert.Contains(rows, p => p.Id == jahres.PaymentId && p.RksvSpecialReceiptKind == RksvSpecialReceiptKinds.Jahresbeleg);
    }

    [Fact]
    public async Task GetStaffPerformanceAsync_ExcludesNullbelegFromRowCount()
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
            TseSignature = "sig-n",
            TseTimestamp = t0,
            TaxDetails = System.Text.Json.JsonDocument.Parse("{}"),
            PaymentItems = System.Text.Json.JsonDocument.Parse("[]"),
            ReceiptNumber = "R-N-1",
            CreatedAt = t0,
            CreatedBy = "c1",
            IsActive = true,
            RksvSpecialReceiptKind = RksvSpecialReceiptKinds.Nullbeleg,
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
