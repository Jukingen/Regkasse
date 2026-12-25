using System.Text.Json;
using FluentAssertions;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Repositories;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Limits;
using KasseAPI_Final.Services.Pricing;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// POS offline replay must not resolve a foreign or missing cash register across tenants.
/// </summary>
public sealed class OfflineTransactionReplayTenantIsolationTests
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task Replay_ForeignCashRegisterId_ReturnsNotFound_WithoutCrossTenantSideEffects()
    {
        var dbName = $"OfflineReplayTenantIso_{Guid.NewGuid():N}";
        var registerA = Guid.NewGuid();
        var registerB = Guid.NewGuid();
        await SeedTwoTenantsAsync(dbName, registerA, registerB);

        await using var context = CreateContext(dbName, TenantA);
        var countABefore = await context.OfflineTransactions.CountAsync();
        var countBBefore = await context.OfflineTransactions.IgnoreQueryFilters()
            .CountAsync(o => o.TenantId == TenantB);

        var guard = new Mock<ITenantLimitGuard>(MockBehavior.Strict);
        guard.Setup(g => g.EnsureCanQueueOfflineTransactionAsync(TenantB, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new LimitExceededException(
                TenantLimitKeys.MaxOfflineTransactions,
                1,
                1,
                "Offline queue limit of 1 reached"));

        var payment = new Mock<IPaymentService>(MockBehavior.Strict);
        var offlineService = CreateOfflineService(context, payment.Object, guard.Object);

        var offlineId = Guid.NewGuid();
        var resp = await offlineService.ReplayOfflineTransactionsAsync(
            BuildReplayRequest(offlineId, registerB),
            "u1",
            "Cashier");

        resp.Items.Should().ContainSingle();
        resp.Items[0].ErrorCode.Should().Be(CashRegisterResolutionCodes.NotFound);
        resp.Items[0].Error.Should().Be("Cash register not found.");
        resp.Items[0].Status.Should().Be(OfflineTransactionStatus.Failed.ToString());

        (await context.OfflineTransactions.CountAsync()).Should().Be(countABefore);
        (await context.OfflineTransactions.IgnoreQueryFilters().CountAsync(o => o.TenantId == TenantB))
            .Should().Be(countBBefore);
        (await context.OfflineTransactions.IgnoreQueryFilters().AnyAsync(o => o.Id == offlineId))
            .Should().BeFalse();

        guard.Verify(
            g => g.EnsureCanQueueOfflineTransactionAsync(TenantB, It.IsAny<CancellationToken>()),
            Times.Never);
        guard.Verify(
            g => g.EnsureCanQueueOfflineTransactionAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);

        (await context.ActivityEvents.IgnoreQueryFilters()
                .CountAsync(e => e.TenantId == TenantB && e.Type == ActivityEventType.LimitExceeded))
            .Should().Be(0);

        payment.Verify(
            p => p.CreatePaymentAsync(
                It.IsAny<CreatePaymentRequest>(),
                It.IsAny<string>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>()),
            Times.Never);
    }

    [Fact]
    public async Task Replay_MissingOrInvalidCashRegisterId_IsRejected_WithoutCreatingRow()
    {
        var dbName = $"OfflineReplayTenantIso_{Guid.NewGuid():N}";
        await SeedTwoTenantsAsync(dbName, Guid.NewGuid(), Guid.NewGuid());

        await using var context = CreateContext(dbName, TenantA);
        var guard = new Mock<ITenantLimitGuard>(MockBehavior.Strict);
        var payment = new Mock<IPaymentService>(MockBehavior.Strict);
        var offlineService = CreateOfflineService(context, payment.Object, guard.Object);

        var emptyResp = await offlineService.ReplayOfflineTransactionsAsync(
            BuildReplayRequest(Guid.NewGuid(), Guid.Empty),
            "u1",
            "Cashier");

        emptyResp.Items.Should().ContainSingle();
        emptyResp.Items[0].ErrorCode.Should().Be("INVALID_CASH_REGISTER");
        emptyResp.Items[0].Error.Should().Be("CashRegisterId must not be empty.");

        var missingRegisterId = Guid.NewGuid();
        var missingOfflineId = Guid.NewGuid();
        var missingResp = await offlineService.ReplayOfflineTransactionsAsync(
            BuildReplayRequest(missingOfflineId, missingRegisterId),
            "u1",
            "Cashier");

        missingResp.Items.Should().ContainSingle();
        missingResp.Items[0].ErrorCode.Should().Be(CashRegisterResolutionCodes.NotFound);
        missingResp.Items[0].Error.Should().Be("Cash register not found.");
        (await context.OfflineTransactions.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        guard.Verify(
            g => g.EnsureCanQueueOfflineTransactionAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Replay_SameTenantCashRegister_CreatesRow_AndChecksAmbientLimit()
    {
        await using var context = CreateContext($"OfflineReplayTenantIso_{Guid.NewGuid():N}", SystemTenantIds.Platform);
        var (customerId, productId, cashRegisterId) = await SeedPlatformCashSaleAsync(context, 12.50m);

        var companyProfile = new CompanyProfileOptions
        {
            CompanyName = "Test",
            TaxNumber = "ATU12345678",
            Street = "S1",
            ZipCode = "1010",
            City = "Wien",
            FooterText = ""
        };

        var auditMock = CreateAuditMock();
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
            .ReturnsAsync(new TseSignatureResult("eyJ.eyJ.sign", "prev"));
        tseMock.Setup(x => x.GetTseCertificateInfoAsync(It.IsAny<string>()))
            .ReturnsAsync(new TseCertificateInfo { CertificateNumber = "cert123" });

        var receiptSeqMock = new Mock<IReceiptSequenceService>();
        var seq = 0;
        receiptSeqMock.Setup(x => x.AllocateNextBelegNrAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTime>()))
            .ReturnsAsync((Guid _, string reg, DateTime d) => $"AT-{reg}-{d:yyyyMMdd}-{++seq}");
        receiptSeqMock.Setup(x => x.AllocateNextBelegNrInTransactionAsync(
                It.IsAny<IDbContextTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<DateTime>()))
            .ReturnsAsync((IDbContextTransaction _, Guid _, string reg, DateTime d) => $"AT-{reg}-{d:yyyyMMdd}-{++seq}");

        var guard = new Mock<ITenantLimitGuard>();
        guard.Setup(g => g.EnsureCanQueueOfflineTransactionAsync(
                SystemTenantIds.Platform,
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var paymentService = CreatePaymentService(context, companyProfile, auditMock, tseMock, receiptSeqMock);
        var offlineService = new OfflineTransactionService(
            context,
            paymentService,
            auditMock.Object,
            new Mock<ILogger<OfflineTransactionService>>().Object,
            new EphemeralDataProtectionProvider(),
            tenantLimitGuard: guard.Object);

        var offlineId = Guid.NewGuid();
        var paymentRequest = new CreatePaymentRequest
        {
            CustomerId = customerId,
            TableNumber = 1,
            TotalAmount = 12.50m,
            Steuernummer = "ATU12345678",
            CashRegisterId = cashRegisterId,
            Payment = new PaymentMethodRequest { Method = "cash", TseRequired = false },
            Items = [new PaymentItemRequest { ProductId = productId, Quantity = 1, TaxType = TaxType.Reduced }],
            IdempotencyKey = Guid.NewGuid().ToString("N")
        };

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(paymentRequest));
        var resp = await offlineService.ReplayOfflineTransactionsAsync(
            new ReplayOfflineTransactionsRequest
            {
                Transactions =
                [
                    new ReplayOfflineTransactionItem
                    {
                        OfflineTransactionId = offlineId,
                        CreatedAtUtc = DateTime.UtcNow,
                        CashRegisterId = cashRegisterId,
                        Payload = doc.RootElement.Clone()
                    }
                ]
            },
            "u1",
            "Cashier");

        resp.Items.Should().ContainSingle();
        resp.Items[0].ErrorCode.Should().NotBe(CashRegisterResolutionCodes.NotFound);
        resp.Items[0].Status.Should().Be("Synced");

        var row = await context.OfflineTransactions.AsNoTracking().SingleAsync(x => x.Id == offlineId);
        row.CashRegisterId.Should().Be(cashRegisterId);
        row.TenantId.Should().Be(SystemTenantIds.Platform);
        row.Status.Should().Be(OfflineTransactionStatus.Synced);

        guard.Verify(
            g => g.EnsureCanQueueOfflineTransactionAsync(SystemTenantIds.Platform, It.IsAny<CancellationToken>()),
            Times.Once);
        guard.Verify(
            g => g.EnsureCanQueueOfflineTransactionAsync(
                It.Is<Guid>(id => id != SystemTenantIds.Platform),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private static AppDbContext CreateContext(string dbName, Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(tenantId));
    }

    private static async Task SeedTwoTenantsAsync(string dbName, Guid registerA, Guid registerB)
    {
        await using (var seedA = CreateContext(dbName, TenantA))
        {
            seedA.Tenants.AddRange(
                new Tenant { Id = TenantA, Name = "A", Slug = "ta-" + TenantA.ToString("N")[..8], IsActive = true },
                new Tenant { Id = TenantB, Name = "B", Slug = "tb-" + TenantB.ToString("N")[..8], IsActive = true });
            seedA.CashRegisters.Add(NewRegister(registerA, TenantA, "K-A"));
            await seedA.SaveChangesAsync();
        }

        await using var seedB = CreateContext(dbName, TenantB);
        seedB.CashRegisters.Add(NewRegister(registerB, TenantB, "K-B"));
        await seedB.SaveChangesAsync();
    }

    private static CashRegister NewRegister(Guid id, Guid tenantId, string number) => new()
    {
        Id = id,
        TenantId = tenantId,
        RegisterNumber = number,
        Location = "T",
        StartingBalance = 0,
        CurrentBalance = 0,
        LastBalanceUpdate = DateTime.UtcNow,
        Status = RegisterStatus.Open,
        CreatedAt = DateTime.UtcNow,
        IsActive = true
    };

    private static OfflineTransactionService CreateOfflineService(
        AppDbContext context,
        IPaymentService payment,
        ITenantLimitGuard guard) =>
        new(
            context,
            payment,
            Mock.Of<IAuditLogService>(),
            Mock.Of<ILogger<OfflineTransactionService>>(),
            new EphemeralDataProtectionProvider(),
            tenantLimitGuard: guard);

    private static PaymentService CreatePaymentService(
        AppDbContext context,
        CompanyProfileOptions companyProfile,
        Mock<IAuditLogService> auditMock,
        Mock<ITseService> tseMock,
        Mock<IReceiptSequenceService> receiptSeqMock)
    {
        var paymentRepo = new GenericRepository<PaymentDetails>(context, Mock.Of<ILogger<GenericRepository<PaymentDetails>>>());
        var productRepo = new GenericRepository<Product>(context, Mock.Of<ILogger<GenericRepository<Product>>>());
        var customerRepo = new GenericRepository<Customer>(context, Mock.Of<ILogger<GenericRepository<Customer>>>());

        var finanzMock = new Mock<IFinanzOnlineService>();
        finanzMock.Setup(x => x.SubmitInvoiceAsync(It.IsAny<Invoice>()))
            .ReturnsAsync(new FinanzOnlineSubmitResponse { Success = true });

        var userMock = new Mock<IUserService>();
        userMock.Setup(x => x.GetUserByIdAsync(It.IsAny<string>()))
            .ReturnsAsync(new ApplicationUser { Id = "u1", UserName = "cashier", Role = "Cashier", IsDemo = false });

        var receiptService = new ReceiptService(
            context,
            new Mock<ILogger<ReceiptService>>().Object,
            tseMock.Object,
            TenantTestDoubles.CompanyProfileProviderReturning(companyProfile),
            userMock.Object,
            TenantTestDoubles.PrimaryTenantResolver,
            TenantTestDoubles.ProductionHostEnvironment);

        var cashRegResolver = new CashRegisterResolutionService(
            context,
            Mock.Of<ILogger<CashRegisterResolutionService>>(),
            TenantTestDoubles.PrimaryTenantResolver,
            RksvStartbelegTestDoubles.GateOff(),
            RksvMonatsbelegTestDoubles.GateOff());

        return new PaymentService(
            context,
            paymentRepo,
            productRepo,
            customerRepo,
            tseMock.Object,
            finanzMock.Object,
            userMock.Object,
            new NoOpProductModifierValidationService(),
            receiptSeqMock.Object,
            receiptService,
            auditMock.Object,
            TenantTestDoubles.CompanyProfileProviderReturning(companyProfile),
            Options.Create(new TseOptions { TseMode = "Demo" }),
            Options.Create(new InventoryOptions()),
            Mock.Of<ILogger<PaymentService>>(),
            cashRegResolver,
            Mock.Of<IHttpContextAccessor>(),
            new PaymentMethodCatalogService(context, TenantTestDoubles.PrimaryTenantResolver),
            new PricingRuleResolver(context, TenantTestDoubles.PrimaryTenantResolver),
            TenantTestDoubles.PrimaryTenantResolver);
    }

    private static async Task<(Guid CustomerId, Guid ProductId, Guid CashRegisterId)> SeedPlatformCashSaleAsync(
        AppDbContext context,
        decimal unitPrice)
    {
        TenantTestDoubles.EnsurePlatformTenant(context);
        var categoryId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var cashRegisterId = Guid.NewGuid();

        context.Categories.Add(new Category
        {
            TenantId = SystemTenantIds.Platform,
            Id = categoryId,
            Name = "Speisen",
            VatRate = 10m
        });
        context.Products.Add(new Product
        {
            Id = productId,
            TenantId = SystemTenantIds.Platform,
            Name = "Item",
            Price = unitPrice,
            CategoryId = categoryId,
            Category = "Speisen",
            StockQuantity = 100,
            MinStockLevel = 0,
            Unit = "Stk",
            TaxType = 2,
            TaxRate = TaxTypes.GetTaxRate(2),
            Barcode = $"t-{productId:N}",
            IsFiscalCompliant = true,
            IsTaxable = true,
            RksvProductType = RksvProductTypes.Standard,
            IsActive = true
        });
        context.Customers.Add(new Customer { Id = customerId, Name = "Test", Email = "t@t.com", Phone = "1", IsActive = true });
        context.CashRegisters.Add(NewRegister(cashRegisterId, SystemTenantIds.Platform, "KASSE-01"));
        await context.SaveChangesAsync();
        return (customerId, productId, cashRegisterId);
    }

    private static ReplayOfflineTransactionsRequest BuildReplayRequest(Guid offlineId, Guid cashRegisterId)
    {
        var payload = JsonSerializer.SerializeToElement(new CreatePaymentRequest
        {
            CustomerId = Guid.NewGuid(),
            CashRegisterId = cashRegisterId,
            TableNumber = 1,
            TotalAmount = 1m,
            Payment = new PaymentMethodRequest { Method = "cash" },
            Items = [new PaymentItemRequest { ProductId = Guid.NewGuid(), Quantity = 1 }]
        });

        return new ReplayOfflineTransactionsRequest
        {
            Transactions =
            [
                new ReplayOfflineTransactionItem
                {
                    OfflineTransactionId = offlineId,
                    CreatedAtUtc = DateTime.UtcNow,
                    CashRegisterId = cashRegisterId,
                    Payload = payload
                }
            ]
        };
    }

    private static Mock<IAuditLogService> CreateAuditMock()
    {
        var auditMock = new Mock<IAuditLogService>();
        auditMock.Setup(x => x.LogPaymentOperationAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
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
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<double?>()))
            .ReturnsAsync(new AuditLog());
        auditMock.Setup(x => x.LogSystemOperationAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()))
            .ReturnsAsync(new AuditLog());
        return auditMock;
    }
}
