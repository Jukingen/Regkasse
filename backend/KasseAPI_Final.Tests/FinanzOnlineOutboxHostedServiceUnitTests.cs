using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.FinanzOnlineIntegration;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Outbox worker paths that do not need PostgreSQL <c>ExecuteUpdate</c> claim.
/// Claim/submit cycles stay in <see cref="FinanzOnlineOutboxWorkerIntegrationTests"/>.
/// </summary>
public sealed class FinanzOnlineOutboxHostedServiceUnitTests
{
    [Fact]
    public async Task ProcessOne_WhenNoPendingMessages_LeavesStoreEmpty()
    {
        await using var harness = Harness.Create();

        await harness.Worker.ProcessOneForIntegrationTestsAsync();

        Assert.Equal(0, await harness.Db.FinanzOnlineOutboxMessages.CountAsync());
        harness.Submission.Verify(
            s => s.SubmitAsync(It.IsAny<FinanzOnlineRegisterSubmissionRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ReconcileOne_WhenNoAwaitingProtocol_DoesNotQueryFinanzOnline()
    {
        await using var harness = Harness.Create();

        await harness.Worker.ReconcileOneForIntegrationTestsAsync();

        harness.Query.Verify(
            q => q.QueryStatusAsync(It.IsAny<FinanzOnlineTransmissionStatusQueryRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ReconcileOne_CompletedProtocol_MarksProtocolSuccess()
    {
        await using var harness = Harness.Create();
        var id = Guid.NewGuid();
        harness.Db.FinanzOnlineOutboxMessages.Add(Awaiting(id, "42"));
        await harness.Db.SaveChangesAsync();
        harness.Query
            .Setup(q => q.QueryStatusAsync(It.IsAny<FinanzOnlineTransmissionStatusQueryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinanzOnlineTransmissionStatusQueryResponse
            {
                Success = true,
                TransmissionId = "42",
                Status = "completed"
            });

        await harness.Worker.ReconcileOneForIntegrationTestsAsync();

        var after = await harness.Db.FinanzOnlineOutboxMessages.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(FinanzOnlineOutboxStatuses.ProtocolSuccess, after.Status);
        Assert.NotNull(after.ProcessedAt);
        Assert.Equal(1, after.AttemptCount);
    }

    [Fact]
    public async Task ReconcileOne_TransientQueryFailure_SchedulesRetry()
    {
        await using var harness = Harness.Create();
        var id = Guid.NewGuid();
        harness.Db.FinanzOnlineOutboxMessages.Add(Awaiting(id, "42"));
        await harness.Db.SaveChangesAsync();
        var before = DateTime.UtcNow;
        harness.Query
            .Setup(q => q.QueryStatusAsync(It.IsAny<FinanzOnlineTransmissionStatusQueryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinanzOnlineTransmissionStatusQueryResponse
            {
                Success = false,
                TransmissionId = "42",
                ErrorCode = "TRANSIENT_QUERY_FAILURE",
                ErrorMessage = "Transient transmission query failure."
            });

        await harness.Worker.ReconcileOneForIntegrationTestsAsync();

        var after = await harness.Db.FinanzOnlineOutboxMessages.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(FinanzOnlineOutboxStatuses.RetryableFailure, after.Status);
        Assert.Equal(FinanzOnlineFailureCategories.RetryableTransient, after.FailureCategory);
        Assert.True(after.NextAttemptAt >= before.AddMinutes(1));
        Assert.Null(after.ProcessedAt);
    }

    [Fact]
    public async Task ReconcileOne_SoapFault_RequiresManualReview()
    {
        await using var harness = Harness.Create();
        var id = Guid.NewGuid();
        harness.Db.FinanzOnlineOutboxMessages.Add(Awaiting(id, "42"));
        await harness.Db.SaveChangesAsync();
        harness.Query
            .Setup(q => q.QueryStatusAsync(It.IsAny<FinanzOnlineTransmissionStatusQueryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinanzOnlineTransmissionStatusQueryResponse
            {
                Success = false,
                TransmissionId = "42",
                ErrorCode = "SOAP_FAULT",
                ErrorMessage = "session expired"
            });

        await harness.Worker.ReconcileOneForIntegrationTestsAsync();

        var after = await harness.Db.FinanzOnlineOutboxMessages.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(FinanzOnlineOutboxStatuses.ManualReviewRequired, after.Status);
        Assert.Equal("SOAP_FAULT", after.LastErrorCode);
        Assert.NotNull(after.ProcessedAt);
    }

    [Fact]
    public async Task ReconcileOne_MalformedPayload_RequiresManualReviewWithoutQuery()
    {
        await using var harness = Harness.Create();
        var id = Guid.NewGuid();
        var row = Awaiting(id, "42");
        row.PayloadJson = "null";
        harness.Db.FinanzOnlineOutboxMessages.Add(row);
        await harness.Db.SaveChangesAsync();

        await harness.Worker.ReconcileOneForIntegrationTestsAsync();

        var after = await harness.Db.FinanzOnlineOutboxMessages.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(FinanzOnlineOutboxStatuses.ManualReviewRequired, after.Status);
        Assert.Equal("RECONCILE_PAYLOAD_MISSING", after.LastErrorCode);
        harness.Query.Verify(
            q => q.QueryStatusAsync(It.IsAny<FinanzOnlineTransmissionStatusQueryRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ReconcileOne_AwaitingProtocolStatus_KeepsPolling()
    {
        await using var harness = Harness.Create();
        var id = Guid.NewGuid();
        harness.Db.FinanzOnlineOutboxMessages.Add(Awaiting(id, "42"));
        await harness.Db.SaveChangesAsync();
        harness.Query
            .Setup(q => q.QueryStatusAsync(It.IsAny<FinanzOnlineTransmissionStatusQueryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinanzOnlineTransmissionStatusQueryResponse
            {
                Success = true,
                TransmissionId = "42",
                Status = "awaitingprotocol"
            });

        await harness.Worker.ReconcileOneForIntegrationTestsAsync();

        var after = await harness.Db.FinanzOnlineOutboxMessages.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(FinanzOnlineOutboxStatuses.AwaitingProtocol, after.Status);
        Assert.Equal(FinanzOnlineFailureCategories.AwaitingProtocol, after.FailureCategory);
        Assert.Null(after.ProcessedAt);
    }

    [Fact]
    public async Task ExecuteAsync_WhenDisabled_DoesNotClaimPendingMessage()
    {
        await using var harness = Harness.Create(enabled: false);
        var id = Guid.NewGuid();
        harness.Db.FinanzOnlineOutboxMessages.Add(Pending(id));
        await harness.Db.SaveChangesAsync();

        await harness.Worker.StartAsync(CancellationToken.None);
        await Task.Delay(150);
        await harness.Worker.StopAsync(CancellationToken.None);

        var after = await harness.Db.FinanzOnlineOutboxMessages.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(FinanzOnlineOutboxStatuses.Pending, after.Status);
        Assert.Equal(0, after.AttemptCount);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCycleThrows_KeepsRunningUntilCancelled()
    {
        var options = OptionsMonitor(new FinanzOnlineOutboxOptions
        {
            Enabled = true,
            PollInterval = TimeSpan.FromMilliseconds(40)
        });
        var provider = new Mock<IServiceProvider>();
        provider.Setup(p => p.GetService(typeof(IServiceScopeFactory)))
            .Throws(new InvalidOperationException("cycle boom"));
        var worker = new FinanzOnlineOutboxHostedService(
            provider.Object,
            options,
            NullLogger<FinanzOnlineOutboxHostedService>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(180);
        var stop = worker.StopAsync(CancellationToken.None);
        var finished = await Task.WhenAny(stop, Task.Delay(2000));

        Assert.Same(stop, finished);
        await stop;
    }

    [Fact]
    public async Task PublishPendingGaugeAsync_CountsOnlyPendingRows()
    {
        await using var harness = Harness.Create();
        harness.Db.FinanzOnlineOutboxMessages.Add(Pending(Guid.NewGuid()));
        harness.Db.FinanzOnlineOutboxMessages.Add(Awaiting(Guid.NewGuid(), "7"));
        await harness.Db.SaveChangesAsync();

        await FinanzOnlineOutboxHostedService.PublishPendingGaugeAsync(harness.Db, CancellationToken.None);

        Assert.Equal(1, await harness.Db.FinanzOnlineOutboxMessages.CountAsync(x => x.Status == FinanzOnlineOutboxStatuses.Pending));
    }

    private static FinanzOnlineOutboxMessage Pending(Guid id) => new()
    {
        Id = id,
        TenantId = "tenant-a",
        AggregateType = "Invoice",
        AggregateId = Guid.NewGuid(),
        MessageType = "InvoiceRegister",
        BusinessKey = "bk-" + id.ToString("N")[..8],
        IdempotencyKey = "idem-" + id.ToString("N"),
        PayloadJson = JsonSerializer.Serialize(Payload()),
        PayloadHash = new string('a', 64),
        Mode = "TEST",
        Status = FinanzOnlineOutboxStatuses.Pending,
        NextAttemptAt = DateTime.UtcNow.AddMinutes(-1),
        CorrelationId = "corr-1",
        CreatedAt = DateTime.UtcNow
    };

    private static FinanzOnlineOutboxMessage Awaiting(Guid id, string transmissionId)
    {
        var row = Pending(id);
        row.Status = FinanzOnlineOutboxStatuses.AwaitingProtocol;
        row.TransmissionId = transmissionId;
        row.NextAttemptAt = DateTime.UtcNow.AddMinutes(-1);
        return row;
    }

    private static FinanzOnlineOutboxPayload Payload() => new()
    {
        Mode = FinanzOnlineIntegrationMode.TEST,
        Scope = new FinanzOnlineScope { TenantId = "tenant-a", RegisterId = "REG-1" },
        Correlation = new FinanzOnlineCorrelationContext
        {
            CorrelationId = "corr-1",
            BusinessKey = "bk-1",
            PayloadHash = "hash"
        },
        SubmissionKind = FinanzOnlineSubmissionKind.Register,
        PayloadJson = "{}",
        RkdbTsErstellungIso = "2026-03-26T12:00:00.000Z",
        RkdbSatzNr = 1
    };

    private static IOptionsMonitor<FinanzOnlineOutboxOptions> OptionsMonitor(FinanzOnlineOutboxOptions value)
    {
        var mock = new Mock<IOptionsMonitor<FinanzOnlineOutboxOptions>>();
        mock.Setup(m => m.CurrentValue).Returns(value);
        return mock.Object;
    }

    private sealed class Harness : IAsyncDisposable
    {
        public required ServiceProvider Provider { get; init; }
        public required AppDbContext Db { get; init; }
        public required FinanzOnlineOutboxHostedService Worker { get; init; }
        public required Mock<IFinanzOnlineSubmissionService> Submission { get; init; }
        public required Mock<IFinanzOnlineTransmissionQueryClient> Query { get; init; }

        public static Harness Create(bool enabled = true)
        {
            var dbName = $"fon_outbox_{Guid.NewGuid():N}";
            var submission = new Mock<IFinanzOnlineSubmissionService>(MockBehavior.Strict);
            var query = new Mock<IFinanzOnlineTransmissionQueryClient>();
            var audit = new Mock<IAuditLogService>();
            audit.Setup(a => a.LogSystemOperationAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<AuditLogStatus>(),
                    It.IsAny<string>(),
                    It.IsAny<object>(),
                    It.IsAny<object>(),
                    It.IsAny<string>()))
                .ReturnsAsync(new AuditLog());

            var services = new ServiceCollection();
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName));
            services.AddScoped<AppDbContext>(_ =>
            {
                var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(dbName).Options;
                return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
            });
            services.AddScoped(_ => submission.Object);
            services.AddScoped(_ => query.Object);
            services.AddScoped(_ => audit.Object);
            services.AddScoped<RksvSpecialReceiptFinanzOnlineOutboxHandler>();
            services.AddSingleton<IRksvFinanzOnlineSubmissionClient>(Mock.Of<IRksvFinanzOnlineSubmissionClient>());
            services.AddSingleton<Microsoft.Extensions.Logging.ILogger<RksvSpecialReceiptFinanzOnlineOutboxHandler>>(
                NullLogger<RksvSpecialReceiptFinanzOnlineOutboxHandler>.Instance);

            var provider = services.BuildServiceProvider();
            var db = provider.GetRequiredService<AppDbContext>();
            var worker = new FinanzOnlineOutboxHostedService(
                provider,
                OptionsMonitor(new FinanzOnlineOutboxOptions
                {
                    Enabled = enabled,
                    PollInterval = TimeSpan.FromMilliseconds(40),
                    MaxAttempts = 5
                }),
                NullLogger<FinanzOnlineOutboxHostedService>.Instance);

            return new Harness
            {
                Provider = provider,
                Db = db,
                Worker = worker,
                Submission = submission,
                Query = query
            };
        }

        public async ValueTask DisposeAsync()
        {
            Worker.Dispose();
            await Provider.DisposeAsync();
        }
    }
}
