using System.Reflection;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Activity;
using KasseAPI_Final.Services.Billing;
using KasseAPI_Final.Services.DataRights;
using KasseAPI_Final.Services.FinanzOnlineIntegration;
using KasseAPI_Final.Services.GracePeriods;
using KasseAPI_Final.Services.Hosted;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class RemainingHostedServiceTests
{
    [Fact]
    public async Task ExportEmailScheduler_RunsTickThenStopsOnCancel()
    {
        var delivery = new Mock<IExportEmailDeliveryService>();
        delivery.Setup(d => d.ProcessDueSchedulesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(2);
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => delivery.Object));

        var sut = new ExportEmailSchedulerHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ExportEmailSchedulerHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => delivery.Invocations.Count > 0);
        await sut.StopAsync(CancellationToken.None);

        delivery.Verify(d => d.ProcessDueSchedulesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task ExportEmailScheduler_TickFailure_DoesNotCrashHost()
    {
        var delivery = new Mock<IExportEmailDeliveryService>();
        delivery.Setup(d => d.ProcessDueSchedulesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("smtp down"));
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => delivery.Object));

        var sut = new ExportEmailSchedulerHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ExportEmailSchedulerHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => delivery.Invocations.Count > 0);
        await sut.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ElmahRetention_EnforcesMaxEntries_AndSkipsWhenDisabled()
    {
        var query = new Mock<IElmahErrorQueryService>();
        query.Setup(q => q.EnforceMaxEntriesAsync("Regkasse", 10, It.IsAny<CancellationToken>())).ReturnsAsync(3);
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => query.Object));

        var enabled = new ElmahRetentionHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ElmahOptions { MaxLogEntries = 10, RetentionCheckIntervalMinutes = 5 }),
            NullLogger<ElmahRetentionHostedService>.Instance);

        await enabled.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => query.Invocations.Count > 0);
        await enabled.StopAsync(CancellationToken.None);
        query.Verify(q => q.EnforceMaxEntriesAsync("Regkasse", 10, It.IsAny<CancellationToken>()), Times.AtLeastOnce);

        query.Invocations.Clear();
        var disabled = new ElmahRetentionHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ElmahOptions { MaxLogEntries = 0, RetentionCheckIntervalMinutes = 5 }),
            NullLogger<ElmahRetentionHostedService>.Instance);
        await disabled.StartAsync(CancellationToken.None);
        await Task.Delay(80);
        await disabled.StopAsync(CancellationToken.None);
        query.Verify(q => q.EnforceMaxEntriesAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ElmahRetention_SweepFailure_IsSwallowed()
    {
        var query = new Mock<IElmahErrorQueryService>();
        query.Setup(q => q.EnforceMaxEntriesAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("db down"));
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => query.Object));

        var sut = new ElmahRetentionHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ElmahOptions { MaxLogEntries = 5, RetentionCheckIntervalMinutes = 5 }),
            NullLogger<ElmahRetentionHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => query.Invocations.Count > 0);
        await sut.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task TemporaryPermissionExpiry_NotifiesSoonAndInvalidatesExpiredSessions()
    {
        var dbName = "PermExp_" + Guid.NewGuid().ToString("N");
        var tenantId = Guid.NewGuid();
        var soonId = Guid.NewGuid();
        var expiredId = Guid.NewGuid();
        var activity = new Mock<IActivityEventPublisher>();
        activity.Setup(a => a.TryPublishAsync(
                It.IsAny<Guid>(), It.IsAny<ActivityEventType>(), It.IsAny<object?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var sessions = new Mock<IUserSessionInvalidation>();
        sessions.Setup(s => s.InvalidateSessionsForUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var services = new ServiceCollection();
        services.AddSingleton<ICurrentTenantAccessor>(TenantTestDoubles.TenantAccessorReturning(null));
        services.AddDbContext<AppDbContext>(o => o
            .UseInMemoryDatabase(dbName)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        services.AddSingleton(activity.Object);
        services.AddSingleton(sessions.Object);
        await using var provider = services.BuildServiceProvider();

        await using (var db = provider.GetRequiredService<AppDbContext>())
        {
            db.UserPermissionOverrides.AddRange(
                new UserPermissionOverride
                {
                    Id = soonId,
                    UserId = "user-soon",
                    TenantId = tenantId,
                    Permission = "report.view",
                    IsGranted = true,
                    ExpiresAt = DateTime.UtcNow.AddHours(2),
                },
                new UserPermissionOverride
                {
                    Id = expiredId,
                    UserId = "user-expired",
                    TenantId = tenantId,
                    Permission = "report.export",
                    IsGranted = true,
                    ExpiresAt = DateTime.UtcNow.AddMinutes(-5),
                });
            await db.SaveChangesAsync();
        }

        var options = new Mock<IOptionsMonitor<TemporaryPermissionsOptions>>();
        options.SetupGet(o => o.CurrentValue).Returns(new TemporaryPermissionsOptions
        {
            PollIntervalMinutes = 1,
            ExpiringSoonHours = 48,
        });

        var sut = new TemporaryPermissionExpiryHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            options.Object,
            NullLogger<TemporaryPermissionExpiryHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => sessions.Invocations.Count > 0);
        await sut.StopAsync(CancellationToken.None);

        await using var verify = provider.GetRequiredService<AppDbContext>();
        // Use a fresh context because the hosted scope disposed its own.
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        await using var db2 = new AppDbContext(opts, TenantTestDoubles.TenantAccessorReturning(null));
        var soon = await db2.UserPermissionOverrides.SingleAsync(o => o.Id == soonId);
        var expired = await db2.UserPermissionOverrides.SingleAsync(o => o.Id == expiredId);
        Assert.NotNull(soon.ExpiringNotifiedAt);
        Assert.NotNull(expired.ExpiredProcessedAt);
        sessions.Verify(s => s.InvalidateSessionsForUserAsync("user-expired", It.IsAny<CancellationToken>()), Times.Once);
        activity.Verify(
            a => a.TryPublishAsync(
                tenantId,
                ActivityEventType.UserPermissionOverrideExpiringSoon,
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task FinanzOnlineOutboxMonitor_InvokesMonitorAndSurvivesFailure()
    {
        var monitor = new Mock<IFinanzOnlineOutboxFailureMonitor>();
        var calls = 0;
        monitor.Setup(m => m.CheckAndAlertAsync(It.IsAny<CancellationToken>()))
            .Returns<CancellationToken>(_ =>
            {
                calls++;
                if (calls == 1)
                    throw new InvalidOperationException("alert failed");
                return Task.FromResult(true);
            });
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => monitor.Object));

        var sut = new FinanzOnlineOutboxMonitorHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<FinanzOnlineOutboxMonitorHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => calls >= 1);
        await sut.StopAsync(CancellationToken.None);
        Assert.True(calls >= 1);
    }

    [Fact]
    public async Task GracePeriodExecutor_RunsDueActions_RetriesAfterFailure()
    {
        var grace = new Mock<IGracePeriodService>();
        var calls = 0;
        grace.Setup(g => g.ExecuteDueAsync(It.IsAny<CancellationToken>()))
            .Returns<CancellationToken>(_ =>
            {
                calls++;
                if (calls == 1)
                    throw new InvalidOperationException("transient");
                return Task.FromResult(1);
            });
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => grace.Object));

        var options = new Mock<IOptionsMonitor<GracePeriodsOptions>>();
        options.SetupGet(o => o.CurrentValue).Returns(new GracePeriodsOptions
        {
            Enabled = true,
            ExecutorPollSeconds = 10,
        });

        var sut = new GracePeriodExecutorHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            options.Object,
            NullLogger<GracePeriodExecutorHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => calls >= 2, TimeSpan.FromSeconds(20));
        await sut.StopAsync(CancellationToken.None);
        Assert.True(calls >= 2);
    }

    [Fact]
    public async Task GracePeriodExecutor_WhenDisabled_DoesNotExecute()
    {
        var grace = new Mock<IGracePeriodService>(MockBehavior.Strict);
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => grace.Object));
        var options = new Mock<IOptionsMonitor<GracePeriodsOptions>>();
        options.SetupGet(o => o.CurrentValue).Returns(new GracePeriodsOptions
        {
            Enabled = false,
            ExecutorPollSeconds = 10,
        });

        var sut = new GracePeriodExecutorHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            options.Object,
            NullLogger<GracePeriodExecutorHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await Task.Delay(80);
        await sut.StopAsync(CancellationToken.None);
        grace.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task BillingBackup_WhenDisabled_ReturnsImmediately()
    {
        await using var provider = BuildProvider(_ => { });
        var sut = new BillingBackupHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new BillingBackupConfig { Enabled = false }),
            NullLogger<BillingBackupHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await Task.Delay(50);
        await sut.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task DataRightsExportProcessor_CancelsDuringStartupDelay()
    {
        await using var provider = BuildProvider(_ => { });
        var sut = new DataRightsExportProcessorService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DataRightsExportProcessorService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task DownloadHistoryCleanup_InvokesRetentionWhenEnabled()
    {
        var history = new Mock<IDownloadHistoryService>();
        history.Setup(h => h.CleanupOlderThanAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(4);
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => history.Object));

        var sut = new DownloadHistoryCleanupHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new DownloadHistoryOptions { CleanupEnabled = true, RetentionDays = 14 }),
            NullLogger<DownloadHistoryCleanupHostedService>.Instance);

        var method = typeof(DownloadHistoryCleanupHostedService)
            .GetMethod("RunCleanupAsync", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        await (Task)method!.Invoke(sut, [CancellationToken.None])!;

        history.Verify(h => h.CleanupOlderThanAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DownloadHistoryCleanup_Disabled_IsNoOp()
    {
        var history = new Mock<IDownloadHistoryService>(MockBehavior.Strict);
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => history.Object));
        var sut = new DownloadHistoryCleanupHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new DownloadHistoryOptions { CleanupEnabled = false }),
            NullLogger<DownloadHistoryCleanupHostedService>.Instance);

        var method = typeof(DownloadHistoryCleanupHostedService)
            .GetMethod("RunCleanupAsync", BindingFlags.Instance | BindingFlags.NonPublic);
        await (Task)method!.Invoke(sut, [CancellationToken.None])!;
        history.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ShiftAutoClose_CancelsBeforeFirstInterval()
    {
        await using var provider = BuildProvider(_ => { });
        var sut = new ShiftAutoCloseHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ShiftAutoCloseOptions { Enabled = true, CheckIntervalMinutes = 5 }),
            NullLogger<ShiftAutoCloseHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);
    }

    private static ServiceProvider BuildProvider(Action<IServiceCollection> configure)
    {
        var services = new ServiceCollection();
        configure(services);
        return services.BuildServiceProvider();
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return;
            await Task.Delay(25);
        }

        throw new TimeoutException("Condition was not met in time.");
    }
}
