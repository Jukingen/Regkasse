using KasseAPI_Final.Constants;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Rksv;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.FinanzOnlineIntegration;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public class RksvStartbelegServiceTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"Startbeleg_{Guid.NewGuid():N}")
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

    private static async Task<(Guid RegisterId, RksvSpecialReceiptService Service)> SeedAsync(
        AppDbContext context,
        RegisterStatus status = RegisterStatus.Closed,
        Guid? registerTenantId = null)
    {
        var seeded = await SeedWithMocksAsync(context, status, registerTenantId);
        return (seeded.RegisterId, seeded.Service);
    }

    private static async Task<(
        Guid RegisterId,
        RksvSpecialReceiptService Service,
        Mock<ITseService> TseMock,
        Mock<IReceiptSequenceService> SequenceMock,
        string AllocatedReceiptNumber,
        string CompactJws)> SeedWithMocksAsync(
        AppDbContext context,
        RegisterStatus status = RegisterStatus.Closed,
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

        const string allocatedReceiptNumber = "AT-KASSE-01-20260503-1";
        var compactJws = RksvTestSignatures.CreateDemoCompactJws();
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
            .ReturnsAsync(new TseSignatureResult(compactJws, "prev-sb"));
        tseMock.Setup(x => x.GetTseCertificateInfoAsync(It.IsAny<string>()))
            .ReturnsAsync(new TseCertificateInfo { CertificateNumber = "cert-test" });

        var receiptSeqMock = new Mock<IReceiptSequenceService>();
        receiptSeqMock
            .Setup(x => x.AllocateNextBelegNrInTransactionAsync(
                It.IsAny<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<DateTime>()))
            .ReturnsAsync(allocatedReceiptNumber);

        var service = CreateService(context, tseMock, receiptSeqMock);
        return (regId, service, tseMock, receiptSeqMock, allocatedReceiptNumber, compactJws);
    }

    [Fact]
    public async Task CreateStartbelegAsync_PersistsSignedZeroReceipt_AndKind()
    {
        await using var context = CreateContext();
        var (regId, service) = await SeedAsync(context);

        var resp = await service.CreateStartbelegAsync(
            new CreateStartbelegRequest
            {
                CashRegisterId = regId,
                Reason = "RKSV Start",
                CorrelationId = "pos-session-1"
            },
            "cashier-1");

        Assert.NotEqual(Guid.Empty, resp.PaymentId);
        Assert.False(string.IsNullOrEmpty(resp.ReceiptNumber));
        Assert.False(string.IsNullOrEmpty(resp.QrData));

        var payment = await context.PaymentDetails.AsNoTracking().FirstAsync(p => p.Id == resp.PaymentId);
        Assert.Equal(RksvSpecialReceiptKinds.Startbeleg, payment.RksvSpecialReceiptKind);
        Assert.Null(payment.RksvSpecialReceiptYear);
        Assert.Null(payment.RksvSpecialReceiptMonth);
        Assert.Equal(0m, payment.TotalAmount);
        Assert.Equal("pos-session-1", payment.CorrelationId);

        var fonRow = await context.RksvSpecialReceiptFinanzOnlineSubmissions.AsNoTracking()
            .SingleAsync(x => x.PaymentId == resp.PaymentId);
        Assert.Equal(RksvSpecialReceiptKinds.Startbeleg, fonRow.Kind);
        Assert.Equal(RksvSpecialReceiptFinanzOnlineSubmissionStatuses.Pending, fonRow.Status);
        Assert.Equal(regId, fonRow.CashRegisterId);
        Assert.Equal(resp.ReceiptId, fonRow.ReceiptId);
        Assert.Equal(0, fonRow.AttemptCount);

        var outbox = await context.FinanzOnlineOutboxMessages.AsNoTracking()
            .SingleAsync(x => x.MessageType == FinanzOnlineRksvSpecialReceiptOutboxMessageTypes.RksvStartbelegSubmission);
        Assert.Equal(FinanzOnlineOutboxStatuses.Pending, outbox.Status);
        Assert.Equal("RksvSpecialReceipt", outbox.AggregateType);
        Assert.Equal(resp.ReceiptId, outbox.AggregateId);
        Assert.Contains(resp.ReceiptNumber, outbox.PayloadJson, StringComparison.Ordinal);
        Assert.Contains(resp.PaymentId.ToString("N"), outbox.PayloadJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateStartbelegAsync_Duplicate_Throws()
    {
        await using var context = CreateContext();
        var (regId, service) = await SeedAsync(context);
        var req = new CreateStartbelegRequest { CashRegisterId = regId };
        await service.CreateStartbelegAsync(req, "u1");

        var ex = await Assert.ThrowsAsync<RksvOperationGuardException>(() => service.CreateStartbelegAsync(req, "u1"));
        Assert.Equal(RksvGuardErrorCodes.DuplicateStartbeleg, ex.ErrorCode);
        Assert.Contains("Startbeleg already exists", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateStartbelegAsync_AllocatesNormalSequence_AndPersistsReceiptNumber()
    {
        await using var context = CreateContext();
        var seeded = await SeedWithMocksAsync(context);

        var resp = await seeded.Service.CreateStartbelegAsync(
            new CreateStartbelegRequest { CashRegisterId = seeded.RegisterId },
            "cashier-1");

        seeded.SequenceMock.Verify(
            x => x.AllocateNextBelegNrInTransactionAsync(
                It.IsAny<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction>(),
                seeded.RegisterId,
                "KASSE-01",
                It.IsAny<DateTime>()),
            Times.Once);
        Assert.Equal(seeded.AllocatedReceiptNumber, resp.ReceiptNumber);

        var payment = await context.PaymentDetails.AsNoTracking().SingleAsync(p => p.Id == resp.PaymentId);
        Assert.Equal(seeded.AllocatedReceiptNumber, payment.ReceiptNumber);
    }

    [Fact]
    public async Task CreateStartbelegAsync_PersistsTseSignatureAndPreviousSignature()
    {
        await using var context = CreateContext();
        var seeded = await SeedWithMocksAsync(context);

        var resp = await seeded.Service.CreateStartbelegAsync(
            new CreateStartbelegRequest { CashRegisterId = seeded.RegisterId },
            "cashier-1");

        var payment = await context.PaymentDetails.AsNoTracking().SingleAsync(p => p.Id == resp.PaymentId);
        Assert.Equal(seeded.CompactJws, payment.TseSignature);
        Assert.Equal("prev-sb", payment.PrevSignatureValueUsed);
        seeded.TseMock.Verify(
            x => x.CreateInvoiceSignatureAsync(
                seeded.RegisterId,
                seeded.AllocatedReceiptNumber,
                0m,
                "KASSE-01",
                It.IsAny<string?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<string?>(),
                It.IsAny<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateStartbelegAsync_SetsCashRegisterStartbelegCreatedAt()
    {
        await using var context = CreateContext();
        var (regId, service) = await SeedAsync(context);

        var before = await context.CashRegisters.AsNoTracking().SingleAsync(r => r.Id == regId);
        Assert.Null(before.StartbelegCreatedAt);

        var resp = await service.CreateStartbelegAsync(
            new CreateStartbelegRequest { CashRegisterId = regId },
            "cashier-1");

        var register = await context.CashRegisters.AsNoTracking().SingleAsync(r => r.Id == regId);
        var payment = await context.PaymentDetails.AsNoTracking().SingleAsync(p => p.Id == resp.PaymentId);
        Assert.NotNull(register.StartbelegCreatedAt);
        Assert.Equal(payment.CreatedAt, register.StartbelegCreatedAt);
    }

    [Fact]
    public async Task CreateStartbelegAsync_DecommissionedRegister_ThrowsAndCreatesNoRow()
    {
        await using var context = CreateContext();
        var (regId, service) = await SeedAsync(context, RegisterStatus.Decommissioned);

        var ex = await Assert.ThrowsAsync<RksvOperationGuardException>(() =>
            service.CreateStartbelegAsync(new CreateStartbelegRequest { CashRegisterId = regId }, "u1"));

        Assert.Equal(RksvGuardErrorCodes.RegisterDecommissioned, ex.ErrorCode);
        Assert.Empty(await context.PaymentDetails.ToListAsync());
        var register = await context.CashRegisters.AsNoTracking().SingleAsync(r => r.Id == regId);
        Assert.Null(register.StartbelegCreatedAt);
    }

    [Fact]
    public async Task CreateStartbelegAsync_OtherTenantRegister_ThrowsAndCreatesNoRow()
    {
        await using var context = CreateContext();
        var otherTenantId = Guid.NewGuid();
        var (regId, service) = await SeedAsync(context, RegisterStatus.Closed, otherTenantId);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateStartbelegAsync(new CreateStartbelegRequest { CashRegisterId = regId }, "u1"));

        Assert.Contains("Cash register not found for the current tenant", ex.Message, StringComparison.Ordinal);
        Assert.Empty(await context.PaymentDetails.IgnoreQueryFilters().ToListAsync());
        var register = await context.CashRegisters.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(r => r.Id == regId);
        Assert.Equal(otherTenantId, register.TenantId);
        Assert.Null(register.StartbelegCreatedAt);
    }

    [Fact]
    public async Task CreateStartbelegAsync_OpenRegister_Succeeds()
    {
        await using var context = CreateContext();
        var (regId, service) = await SeedAsync(context, RegisterStatus.Open);

        var resp = await service.CreateStartbelegAsync(
            new CreateStartbelegRequest { CashRegisterId = regId },
            "cashier-1");

        Assert.NotEqual(Guid.Empty, resp.PaymentId);
        var payment = await context.PaymentDetails.AsNoTracking().SingleAsync(p => p.Id == resp.PaymentId);
        Assert.Equal(RksvSpecialReceiptKinds.Startbeleg, payment.RksvSpecialReceiptKind);
        var register = await context.CashRegisters.AsNoTracking().SingleAsync(r => r.Id == regId);
        Assert.Equal(RegisterStatus.Open, register.Status);
        Assert.NotNull(register.StartbelegCreatedAt);
    }

    [Fact]
    public async Task HasStartbelegForRegisterAsync_FalseUntilMarkerIsSet()
    {
        await using var context = CreateContext();
        var (regId, service) = await SeedAsync(context);
        var policy = new RksvStartbelegPolicy(context, Options.Create(new TseOptions { TseMode = "Demo" }));

        Assert.False(await policy.HasStartbelegForRegisterAsync(regId));

        await service.CreateStartbelegAsync(
            new CreateStartbelegRequest { CashRegisterId = regId },
            "cashier-1");

        Assert.True(await policy.HasStartbelegForRegisterAsync(regId));
    }
}
