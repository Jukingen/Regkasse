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
/// Claim/submit retry uses <c>ExecuteUpdate</c>, which InMemory cannot run.
/// </summary>
[Collection("PostgreSqlReplay")]
[Trait("Category", "PostgreSql")]
public sealed class FinanzOnlineOutboxHostedServiceRetryTests
{
    private readonly PostgreSqlReplayFixture _fixture;

    public FinanzOnlineOutboxHostedServiceRetryTests(PostgreSqlReplayFixture fixture) => _fixture = fixture;

    [SkippableFact]
    public async Task ProcessOne_NoPendingMessages_DoesNotSubmit()
    {
        Skip.IfNot(_fixture.HasDatabase, _fixture.SkipReason);
        var submission = new Mock<IFinanzOnlineSubmissionService>(MockBehavior.Strict);
        await using var harness = await Harness.CreateAsync(_fixture.ConnectionString, submission);

        await harness.Worker.ProcessOneForIntegrationTestsAsync();

        submission.Verify(
            s => s.SubmitAsync(It.IsAny<FinanzOnlineRegisterSubmissionRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [SkippableFact]
    public async Task ProcessOne_PendingMessage_SubmitsAndAwaitsProtocol()
    {
        Skip.IfNot(_fixture.HasDatabase, _fixture.SkipReason);
        var submission = new Mock<IFinanzOnlineSubmissionService>();
        submission
            .Setup(s => s.SubmitAsync(It.IsAny<FinanzOnlineRegisterSubmissionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinanzOnlineRegisterSubmissionResponse
            {
                Success = true,
                TransmissionId = "99",
                ReferenceId = "REF-99",
                Status = "Submitted"
            });
        await using var harness = await Harness.CreateAsync(_fixture.ConnectionString, submission);
        var id = Guid.NewGuid();
        await harness.SeedPendingAsync(id);

        await harness.Worker.ProcessOneForIntegrationTestsAsync();

        await using var scope = harness.Provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var after = await db.FinanzOnlineOutboxMessages.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(FinanzOnlineOutboxStatuses.AwaitingProtocol, after.Status);
        Assert.Equal("99", after.TransmissionId);
        Assert.Equal(1, after.AttemptCount);
        submission.Verify(
            s => s.SubmitAsync(It.IsAny<FinanzOnlineRegisterSubmissionRequest>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [SkippableFact]
    public async Task ProcessOne_TransientFailure_SetsRetryableFailureAndBackoff()
    {
        Skip.IfNot(_fixture.HasDatabase, _fixture.SkipReason);
        var submission = new Mock<IFinanzOnlineSubmissionService>();
        submission
            .Setup(s => s.SubmitAsync(It.IsAny<FinanzOnlineRegisterSubmissionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FinanzOnlineRegisterSubmissionResponse
            {
                Success = false,
                ErrorCode = "HTTP_503",
                ErrorMessage = "unavailable"
            });
        await using var harness = await Harness.CreateAsync(_fixture.ConnectionString, submission, maxAttempts: 5);
        var id = Guid.NewGuid();
        await harness.SeedPendingAsync(id);
        var before = DateTime.UtcNow;

        await harness.Worker.ProcessOneForIntegrationTestsAsync();

        await using var scope = harness.Provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var after = await db.FinanzOnlineOutboxMessages.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(FinanzOnlineOutboxStatuses.RetryableFailure, after.Status);
        Assert.Equal(FinanzOnlineFailureCategories.RetryableTransient, after.FailureCategory);
        Assert.Equal("HTTP_503", after.LastErrorCode);
        Assert.True(after.NextAttemptAt > before);
        Assert.Null(after.ProcessedAt);
    }

    [SkippableFact]
    public async Task ProcessOne_MalformedPayload_MarksPermanentFailure()
    {
        Skip.IfNot(_fixture.HasDatabase, _fixture.SkipReason);
        var submission = new Mock<IFinanzOnlineSubmissionService>(MockBehavior.Strict);
        await using var harness = await Harness.CreateAsync(_fixture.ConnectionString, submission);
        var id = Guid.NewGuid();
        await harness.SeedPendingAsync(id, payloadJson: "null");

        await harness.Worker.ProcessOneForIntegrationTestsAsync();

        await using var scope = harness.Provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var after = await db.FinanzOnlineOutboxMessages.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(FinanzOnlineOutboxStatuses.PermanentFailure, after.Status);
        Assert.Equal("MALFORMED_PAYLOAD", after.LastErrorCode);
    }

    private sealed class Harness : IAsyncDisposable
    {
        public required ServiceProvider Provider { get; init; }
        public required FinanzOnlineOutboxHostedService Worker { get; init; }

        public static Task<Harness> CreateAsync(
            string connectionString,
            Mock<IFinanzOnlineSubmissionService> submission,
            int maxAttempts = 5)
        {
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
            services.AddScoped(_ => new AppDbContext(
                new DbContextOptionsBuilder<AppDbContext>().UseAppNpgsql(connectionString).Options,
                TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform)));
            services.AddScoped(_ => submission.Object);
            services.AddScoped(_ => Mock.Of<IFinanzOnlineTransmissionQueryClient>());
            services.AddScoped(_ => audit.Object);
            services.AddSingleton<IRksvFinanzOnlineSubmissionClient>(Mock.Of<IRksvFinanzOnlineSubmissionClient>());
            services.AddSingleton<Microsoft.Extensions.Logging.ILogger<RksvSpecialReceiptFinanzOnlineOutboxHandler>>(
                NullLogger<RksvSpecialReceiptFinanzOnlineOutboxHandler>.Instance);
            services.AddScoped<RksvSpecialReceiptFinanzOnlineOutboxHandler>();
            var provider = services.BuildServiceProvider();
            var options = new Mock<IOptionsMonitor<FinanzOnlineOutboxOptions>>();
            options.Setup(o => o.CurrentValue).Returns(new FinanzOnlineOutboxOptions
            {
                Enabled = true,
                MaxAttempts = maxAttempts,
                BaseDelaySeconds = 2,
                BackoffCapSeconds = 60,
                JitterMaxSeconds = 0,
                ProcessingTimeoutSeconds = 30
            });
            var worker = new FinanzOnlineOutboxHostedService(
                provider,
                options.Object,
                NullLogger<FinanzOnlineOutboxHostedService>.Instance);
            return Task.FromResult(new Harness { Provider = provider, Worker = worker });
        }

        public async Task SeedPendingAsync(Guid id, string? payloadJson = null)
        {
            await using var scope = Provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.FinanzOnlineOutboxMessages.Add(new FinanzOnlineOutboxMessage
            {
                Id = id,
                TenantId = "tenant-a",
                AggregateType = "Invoice",
                AggregateId = Guid.NewGuid(),
                MessageType = "InvoiceRegister",
                BusinessKey = "bk-" + id.ToString("N")[..8],
                IdempotencyKey = "idem-" + id.ToString("N"),
                PayloadJson = payloadJson ?? JsonSerializer.Serialize(new FinanzOnlineOutboxPayload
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
                    PayloadJson = "{}"
                }),
                PayloadHash = new string('b', 64),
                Mode = "TEST",
                Status = FinanzOnlineOutboxStatuses.Pending,
                NextAttemptAt = DateTime.UtcNow.AddMinutes(-5),
                CorrelationId = "corr-1",
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        public async ValueTask DisposeAsync()
        {
            Worker.Dispose();
            await Provider.DisposeAsync();
        }
    }
}
