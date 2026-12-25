using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Countries;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Countries;
using KasseAPI_Final.Services.Countries.Strategies;
using KasseAPI_Final.Services.Offline;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class OfflineOrderSaveReplayTests
{
    private static readonly ICountryProfileRegistry Profiles = new CountryProfileRegistry();
    private static readonly Guid TenantId = SystemTenantIds.Platform;

    [Fact]
    public async Task Save_ValidCashRequest_CreatesPendingRowWithTenantAnd72HourExpiry()
    {
        var registerId = Guid.NewGuid();
        await using var db = CreateDb(TenantId);
        TenantTestDoubles.EnsurePlatformTenant(db);
        SeedRegister(db, TenantId, registerId, "KASSE-01");
        await db.SaveChangesAsync();

        var sut = CreateSut(db, Mock.Of<IPaymentService>(), Mock.Of<ISequenceReservationService>(), TenantId);
        var before = DateTime.UtcNow;

        var response = await sut.SaveOfflineOrderAsync(CashRequest(registerId));

        var after = DateTime.UtcNow;
        Assert.Equal(OfflineOrderStatuses.Pending, response.Status);
        Assert.StartsWith("OFFLINE-", response.OfflineOrderId, StringComparison.Ordinal);

        var row = Assert.Single(await db.OfflineOrders.ToListAsync());
        Assert.Equal(TenantId, row.TenantId);
        Assert.Equal(registerId, row.CashRegisterId);
        Assert.Equal(OfflineOrderStatuses.Pending, row.Status);
        Assert.Equal(0, row.SyncAttempts);
        Assert.Equal("cash", row.PaymentMethod);
        Assert.InRange(row.ExpiresAtUtc, before.AddHours(72), after.AddHours(72));
        Assert.Equal(72, (int)Math.Round((row.ExpiresAtUtc - row.CreatedAtUtc).TotalHours));
    }

    [Fact]
    public async Task Save_VoucherPayload_ThrowsAndCreatesNoRow()
    {
        var registerId = Guid.NewGuid();
        await using var db = CreateDb(TenantId);
        TenantTestDoubles.EnsurePlatformTenant(db);
        SeedRegister(db, TenantId, registerId, "KASSE-01");
        await db.SaveChangesAsync();

        var sut = CreateSut(db, Mock.Of<IPaymentService>(), Mock.Of<ISequenceReservationService>(), TenantId);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.SaveOfflineOrderAsync(new OfflineOrderRequest
            {
                CashRegisterId = registerId,
                OrderData = new { customerId = Guid.NewGuid() },
                OrderTotal = 10m,
                PaymentMethod = "voucher",
            }));

        Assert.Contains("Voucher", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await db.OfflineOrders.ToListAsync());
    }

    [Fact]
    public async Task Save_MissingTenant_ThrowsInvalidOperationException()
    {
        var registerId = Guid.NewGuid();
        await using var db = CreateDb(tenantId: null);
        TenantTestDoubles.EnsurePlatformTenant(db);
        SeedRegister(db, TenantId, registerId, "KASSE-01");
        await db.SaveChangesAsync();

        var sut = CreateSut(db, Mock.Of<IPaymentService>(), Mock.Of<ISequenceReservationService>(), tenantId: null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.SaveOfflineOrderAsync(CashRequest(registerId)));

        Assert.Contains("Tenant context is required", ex.Message, StringComparison.Ordinal);
        Assert.Empty(await db.OfflineOrders.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task Save_UnknownOrInactiveCashRegister_ThrowsKeyNotFoundException()
    {
        var inactiveRegisterId = Guid.NewGuid();
        await using var db = CreateDb(TenantId);
        TenantTestDoubles.EnsurePlatformTenant(db);
        SeedRegister(db, TenantId, inactiveRegisterId, "KASSE-OFF", isActive: false);
        await db.SaveChangesAsync();

        var sut = CreateSut(db, Mock.Of<IPaymentService>(), Mock.Of<ISequenceReservationService>(), TenantId);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            sut.SaveOfflineOrderAsync(CashRequest(Guid.NewGuid())));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            sut.SaveOfflineOrderAsync(CashRequest(inactiveRegisterId)));
        Assert.Empty(await db.OfflineOrders.ToListAsync());
    }

    [Fact]
    public async Task Replay_PendingOrder_SucceedsMarksSyncedAndCallsPaymentOnce()
    {
        var registerId = Guid.NewGuid();
        await using var db = CreateDb(TenantId);
        await SeedReplayFixtureAsync(db, registerId);
        var orderId = SeedPendingOrder(db, TenantId, registerId);
        await db.SaveChangesAsync();

        var paymentId = Guid.NewGuid();
        var payments = SuccessfulPaymentMock(paymentId, "R-0001");
        var sequences = SequenceMock(registerId, "R-0001");
        var sut = CreateSut(db, payments.Object, sequences.Object, TenantId);

        var result = await sut.ReplayPendingOrdersAsync(registerId);

        Assert.Equal(1, result.Total);
        Assert.Equal(1, result.Success);
        Assert.Equal(0, result.Failed);
        var detail = Assert.Single(result.Details);
        Assert.True(detail.Success, detail.ErrorMessage);
        Assert.Equal(paymentId.ToString(), detail.PaymentId);

        var row = await db.OfflineOrders.SingleAsync(o => o.Id == orderId);
        Assert.Equal(OfflineOrderStatuses.Synced, row.Status);
        Assert.Equal(paymentId, row.SyncedPaymentId);
        payments.Verify(
            p => p.CreatePaymentAsync(
                It.IsAny<CreatePaymentRequest>(),
                It.IsAny<string>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>()),
            Times.Once);
    }

    [Fact]
    public async Task Replay_AlreadySyncedRow_IsSkipped()
    {
        var registerId = Guid.NewGuid();
        await using var db = CreateDb(TenantId);
        await SeedReplayFixtureAsync(db, registerId);
        SeedOrder(db, TenantId, registerId, OfflineOrderStatuses.Synced, "OFFLINE-SYNCED");
        var pendingId = SeedPendingOrder(db, TenantId, registerId);
        await db.SaveChangesAsync();

        var payments = SuccessfulPaymentMock(Guid.NewGuid(), "R-0002");
        var sut = CreateSut(db, payments.Object, SequenceMock(registerId, "R-0002").Object, TenantId);

        var result = await sut.ReplayPendingOrdersAsync(registerId);

        Assert.Equal(1, result.Total);
        Assert.Equal(pendingId, Assert.Single(result.Details).OrderId);
        Assert.Equal(OfflineOrderStatuses.Synced, (await db.OfflineOrders.SingleAsync(o => o.OfflineOrderId == "OFFLINE-SYNCED")).Status);
        payments.Verify(
            p => p.CreatePaymentAsync(
                It.IsAny<CreatePaymentRequest>(),
                It.IsAny<string>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>()),
            Times.Once);
    }

    [Fact]
    public async Task Replay_OtherTenantPendingRow_IsNotVisibleOrReplayed()
    {
        var otherTenantId = Guid.NewGuid();
        var ownRegisterId = Guid.NewGuid();
        var otherRegisterId = Guid.NewGuid();
        await using var db = CreateDb(TenantId);
        await SeedReplayFixtureAsync(db, ownRegisterId);
        TenantTestDoubles.EnsureTenant(db, otherTenantId);
        SeedRegister(db, otherTenantId, otherRegisterId, "KASSE-OTHER");
        SeedPendingOrder(db, otherTenantId, otherRegisterId, "OFFLINE-OTHER");
        await db.SaveChangesAsync();

        var payments = new Mock<IPaymentService>(MockBehavior.Strict);
        var sut = CreateSut(db, payments.Object, Mock.Of<ISequenceReservationService>(), TenantId);

        var pending = await sut.GetPendingOrdersAsync(otherRegisterId);
        var replay = await sut.ReplayPendingOrdersAsync(otherRegisterId);

        Assert.Empty(pending);
        Assert.Equal(0, replay.Total);
        Assert.Empty(replay.Details);
        payments.Verify(
            p => p.CreatePaymentAsync(
                It.IsAny<CreatePaymentRequest>(),
                It.IsAny<string>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>()),
            Times.Never);

        var hidden = await db.OfflineOrders.IgnoreQueryFilters()
            .SingleAsync(o => o.OfflineOrderId == "OFFLINE-OTHER");
        Assert.Equal(OfflineOrderStatuses.Pending, hidden.Status);
        Assert.Equal(otherTenantId, hidden.TenantId);
    }

    [Fact]
    public async Task Replay_MissingIdempotencyKey_UsesOfflineOrderIdAndReusesItOnRetry()
    {
        var registerId = Guid.NewGuid();
        await using var db = CreateDb(TenantId);
        await SeedReplayFixtureAsync(db, registerId);
        var orderId = SeedPendingOrder(db, TenantId, registerId);
        await db.SaveChangesAsync();

        var capturedKeys = new List<string>();
        var payments = new Mock<IPaymentService>();
        payments
            .Setup(p => p.CreatePaymentAsync(
                It.IsAny<CreatePaymentRequest>(),
                It.IsAny<string>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>()))
            .ReturnsAsync((CreatePaymentRequest request, string _, Guid? _, Guid? _) =>
            {
                capturedKeys.Add(request.IdempotencyKey ?? string.Empty);
                return new PaymentResult
                {
                    Success = false,
                    Message = "TSE unavailable",
                    IsDeterministicFailure = false,
                };
            });

        var sut = CreateSut(db, payments.Object, SequenceMock(registerId, "R-0003").Object, TenantId);
        var expectedKey = $"offline-order:{orderId:N}";

        var first = await sut.ReplayPendingOrdersAsync(registerId);
        var second = await sut.ReplayPendingOrdersAsync(registerId);

        Assert.Equal(1, first.Failed);
        Assert.Equal(1, second.Failed);
        Assert.Equal(2, capturedKeys.Count);
        Assert.All(capturedKeys, key => Assert.Equal(expectedKey, key));

        var row = await db.OfflineOrders.SingleAsync(o => o.Id == orderId);
        Assert.Equal(OfflineOrderStatuses.Pending, row.Status);
        Assert.Equal(2, row.SyncAttempts);
    }

    [Fact]
    public async Task Replay_PaymentFailure_StaysPendingUntilThirdAttemptThenFailed()
    {
        var registerId = Guid.NewGuid();
        await using var db = CreateDb(TenantId);
        await SeedReplayFixtureAsync(db, registerId);
        var orderId = SeedPendingOrder(db, TenantId, registerId);
        await db.SaveChangesAsync();

        var payments = new Mock<IPaymentService>();
        payments
            .Setup(p => p.CreatePaymentAsync(
                It.IsAny<CreatePaymentRequest>(),
                It.IsAny<string>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>()))
            .ReturnsAsync(new PaymentResult
            {
                Success = false,
                Message = "temporary payment failure",
                IsDeterministicFailure = false,
            });

        var sut = CreateSut(db, payments.Object, SequenceMock(registerId, "R-0004").Object, TenantId);

        await sut.ReplayPendingOrdersAsync(registerId);
        var afterFirst = await db.OfflineOrders.SingleAsync(o => o.Id == orderId);
        Assert.Equal(OfflineOrderStatuses.Pending, afterFirst.Status);
        Assert.Equal(1, afterFirst.SyncAttempts);

        await sut.ReplayPendingOrdersAsync(registerId);
        var afterSecond = await db.OfflineOrders.SingleAsync(o => o.Id == orderId);
        Assert.Equal(OfflineOrderStatuses.Pending, afterSecond.Status);
        Assert.Equal(2, afterSecond.SyncAttempts);

        await sut.ReplayPendingOrdersAsync(registerId);
        var afterThird = await db.OfflineOrders.SingleAsync(o => o.Id == orderId);
        Assert.Equal(OfflineOrderStatuses.Failed, afterThird.Status);
        Assert.Equal(3, afterThird.SyncAttempts);
    }

    private static OfflineOrderRequest CashRequest(Guid registerId) =>
        new()
        {
            CashRegisterId = registerId,
            OrderData = new CreatePaymentRequest
            {
                CustomerId = Guid.NewGuid(),
                CashRegisterId = registerId,
                TableNumber = 1,
                TotalAmount = 10m,
                Payment = new PaymentMethodRequest { Method = "cash", TseRequired = true },
            },
            OrderTotal = 10m,
            PaymentMethod = "cash",
        };

    private static Mock<IPaymentService> SuccessfulPaymentMock(Guid paymentId, string receiptNumber)
    {
        var payments = new Mock<IPaymentService>();
        payments
            .Setup(p => p.CreatePaymentAsync(
                It.IsAny<CreatePaymentRequest>(),
                It.IsAny<string>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>()))
            .ReturnsAsync((CreatePaymentRequest request, string _, Guid? _, Guid? _) =>
                new PaymentResult
                {
                    Success = true,
                    PaymentId = paymentId,
                    Payment = new PaymentDetails
                    {
                        Id = paymentId,
                        ReceiptNumber = request.ReservedReceiptNumber ?? receiptNumber,
                    },
                });
        return payments;
    }

    private static Mock<ISequenceReservationService> SequenceMock(Guid registerId, string belegNr)
    {
        var sequences = new Mock<ISequenceReservationService>();
        sequences
            .Setup(s => s.ReserveNextReceiptNumberAsync(registerId, It.IsAny<CancellationToken>(), 3))
            .ReturnsAsync(belegNr);
        return sequences;
    }

    private static OfflineOrderService CreateSut(
        AppDbContext db,
        IPaymentService payments,
        ISequenceReservationService sequences,
        Guid? tenantId)
    {
        var countryContext = new CountryStrategyContext(db, Profiles, TenantTestDoubles.PrimaryTenantResolver);
        return new OfflineOrderService(
            db,
            payments,
            CreateAuditMock().Object,
            TenantTestDoubles.TenantAccessorReturning(tenantId),
            TenantTestDoubles.SuperAdminHttpAccessor("cashier-1"),
            NullLogger<OfflineOrderService>.Instance,
            countryStrategyContext: countryContext,
            invoiceStrategyResolver: CountryStrategyWiring.CreateInvoiceResolver(sequences: sequences));
    }

    private static Mock<IAuditLogService> CreateAuditMock()
    {
        var audit = new Mock<IAuditLogService>();
        audit.Setup(x => x.LogSystemOperationAsync(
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
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()))
            .ReturnsAsync(new AuditLog());
        return audit;
    }

    private static AppDbContext CreateDb(Guid? tenantId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"OfflineOrderSaveReplay_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(tenantId));
    }

    private static async Task SeedReplayFixtureAsync(AppDbContext db, Guid registerId)
    {
        TenantTestDoubles.EnsurePlatformTenant(db);
        SeedRegister(db, TenantId, registerId, "KASSE-01");
        SeedCountrySettings(db, CountryProfileCodes.Austria, VatRegime.AT_RKSV_STANDARD, "ATU12345678");
        await db.SaveChangesAsync();
    }

    private static void SeedRegister(
        AppDbContext db,
        Guid tenantId,
        Guid registerId,
        string registerNumber,
        bool isActive = true)
    {
        db.CashRegisters.Add(new CashRegister
        {
            Id = registerId,
            TenantId = tenantId,
            RegisterNumber = registerNumber,
            Location = "Front",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Open,
            IsActive = isActive,
            CreatedAt = DateTime.UtcNow,
        });
    }

    private static void SeedCountrySettings(
        AppDbContext db,
        string country,
        VatRegime vatRegime,
        string taxNumber)
    {
        db.CompanySettings.Add(new CompanySettings
        {
            TenantId = SystemTenantIds.Platform,
            CompanyName = "Test GmbH",
            CompanyAddress = "S, 1010 Wien",
            CompanyTaxNumber = taxNumber,
            Country = country,
            VatRegime = vatRegime,
            BusinessHours = new Dictionary<string, string>(),
            Currency = "EUR",
            Language = "de-DE",
            TimeZone = "Europe/Vienna",
            DateFormat = "dd.MM.yyyy",
            TimeFormat = "HH:mm:ss",
            TaxCalculationMethod = "Standard",
            InvoiceNumbering = "Sequential",
            ReceiptNumbering = "Sequential",
            DefaultPaymentMethod = "Cash",
        });
    }

    private static Guid SeedPendingOrder(
        AppDbContext db,
        Guid tenantId,
        Guid registerId,
        string? offlineOrderId = null) =>
        SeedOrder(db, tenantId, registerId, OfflineOrderStatuses.Pending, offlineOrderId);

    private static Guid SeedOrder(
        AppDbContext db,
        Guid tenantId,
        Guid registerId,
        string status,
        string? offlineOrderId = null)
    {
        var orderId = Guid.NewGuid();
        var payload = JsonSerializer.Serialize(new CreatePaymentRequest
        {
            CustomerId = Guid.NewGuid(),
            CashRegisterId = registerId,
            TableNumber = 1,
            TotalAmount = 10m,
            Payment = new PaymentMethodRequest { Method = "cash", TseRequired = true },
        });

        db.OfflineOrders.Add(new OfflineOrder
        {
            Id = orderId,
            TenantId = tenantId,
            CashRegisterId = registerId,
            OfflineOrderId = offlineOrderId ?? $"OFFLINE-{DateTime.UtcNow:yyyyMMddHHmmss}-0001",
            OrderData = payload,
            OrderTotal = 10m,
            PaymentMethod = "cash",
            Status = status,
            CreatedAtUtc = DateTime.UtcNow,
            ExpiresAtUtc = DateTime.UtcNow.AddHours(72),
        });
        return orderId;
    }
}
