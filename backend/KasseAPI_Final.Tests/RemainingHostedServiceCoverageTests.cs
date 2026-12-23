using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Activity;
using KasseAPI_Final.Services.Hosted;
using KasseAPI_Final.Services.OperationalRuns;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class RemainingHostedServiceCoverageTests
{
    [Fact]
    public async Task ActivityEventCleanup_PurgesOnStart_AndSwallowsFailure()
    {
        var activity = new Mock<IActivityEventService>();
        activity.Setup(a => a.PurgeExpiredAsync(It.IsAny<CancellationToken>())).ReturnsAsync(3);
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => activity.Object));

        var options = new Mock<IOptionsMonitor<ActivityNotificationOptions>>();
        options.SetupGet(o => o.CurrentValue).Returns(new ActivityNotificationOptions { EventRetentionDays = 14 });

        var sut = new ActivityEventCleanupHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            options.Object,
            NullLogger<ActivityEventCleanupHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => activity.Invocations.Count > 0);
        await sut.StopAsync(CancellationToken.None);
        activity.Verify(a => a.PurgeExpiredAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);

        var failing = new Mock<IActivityEventService>();
        failing.Setup(a => a.PurgeExpiredAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("db down"));
        await using var failProvider = BuildProvider(services =>
            services.AddScoped(_ => failing.Object));
        var failSut = new ActivityEventCleanupHostedService(
            failProvider.GetRequiredService<IServiceScopeFactory>(),
            options.Object,
            NullLogger<ActivityEventCleanupHostedService>.Instance);

        await failSut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => failing.Invocations.Count > 0);
        await failSut.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task JahresbelegReminder_RunsTick_AndSwallowsFailure()
    {
        var reminder = new Mock<IJahresbelegReminderService>();
        var calls = 0;
        reminder.Setup(r => r.CheckAndNotifyAsync(It.IsAny<CancellationToken>()))
            .Returns<CancellationToken>(_ =>
            {
                calls++;
                if (calls == 1)
                    throw new InvalidOperationException("notify failed");
                return Task.FromResult(1);
            });
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => reminder.Object));

        var sut = new JahresbelegReminderHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<JahresbelegReminderHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => calls >= 1);
        await sut.StopAsync(CancellationToken.None);
        Assert.True(calls >= 1);
    }

    [Fact]
    public async Task PayloadHashRepair_RunsCycle_RetriesAfterFailure_AndSkipsWhenDisabled()
    {
        var maintenance = new Mock<IOfflinePayloadHashMaintenanceService>();
        var calls = 0;
        maintenance.Setup(m => m.RepairAsync(It.IsAny<int>(), false, null, It.IsAny<CancellationToken>()))
            .Returns<int, bool, Guid?, CancellationToken>((_, _, _, _) =>
            {
                calls++;
                if (calls == 1)
                    throw new InvalidOperationException("repair failed");
                return Task.FromResult(new OfflinePayloadHashRepairResult { Updated = 0, Scanned = 0 });
            });
        maintenance.Setup(m => m.AnalyzeAsync(It.IsAny<int>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OfflinePayloadHashAnalyzeResult { Scanned = 0, MismatchRatioPercent = 0 });

        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => maintenance.Object));
        var options = new Mock<IOptionsMonitor<PayloadHashRepairJobOptions>>();
        options.SetupGet(o => o.CurrentValue).Returns(new PayloadHashRepairJobOptions
        {
            Enabled = true,
            Interval = TimeSpan.FromMilliseconds(80),
            BatchSizePerCycle = 10,
            MaxBatchesPerCycle = 1,
            CompletionSampleSize = 10,
        });
        var metrics = new Mock<ICoreMetrics>();

        var sut = new PayloadHashRepairHostedService(
            provider,
            options.Object,
            NullLogger<PayloadHashRepairHostedService>.Instance,
            metrics.Object);

        await sut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => calls >= 2, TimeSpan.FromSeconds(8));
        await sut.StopAsync(CancellationToken.None);
        Assert.True(calls >= 2);
        metrics.Verify(m => m.SetPayloadHashCompletionPercent(It.IsAny<double>()), Times.AtLeastOnce);

        var disabledMaintenance = new Mock<IOfflinePayloadHashMaintenanceService>(MockBehavior.Strict);
        await using var disabledProvider = BuildProvider(services =>
            services.AddScoped(_ => disabledMaintenance.Object));
        var disabledOptions = new Mock<IOptionsMonitor<PayloadHashRepairJobOptions>>();
        disabledOptions.SetupGet(o => o.CurrentValue).Returns(new PayloadHashRepairJobOptions { Enabled = false });
        var disabled = new PayloadHashRepairHostedService(
            disabledProvider,
            disabledOptions.Object,
            NullLogger<PayloadHashRepairHostedService>.Instance);

        await disabled.StartAsync(CancellationToken.None);
        await Task.Delay(80);
        await disabled.StopAsync(CancellationToken.None);
        disabledMaintenance.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task StaleRunReaper_ScansEmptyDatabase_AndSurvivesMissingContext()
    {
        var dbName = "Reaper_" + Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentTenantAccessor>(TenantTestDoubles.TenantAccessorReturning(null));
        services.AddDbContext<AppDbContext>(o => o
            .UseInMemoryDatabase(dbName)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        await using var provider = services.BuildServiceProvider();

        var backup = new Mock<IOptionsMonitor<BackupOptions>>();
        backup.SetupGet(o => o.CurrentValue).Returns(new BackupOptions
        {
            StaleRecoveryScanInterval = TimeSpan.FromSeconds(5),
            AutomaticRetryMaxAttempts = 0,
        });
        var restore = new Mock<IOptionsMonitor<RestoreVerificationOptions>>();
        restore.SetupGet(o => o.CurrentValue).Returns(new RestoreVerificationOptions
        {
            StaleRecoveryScanInterval = TimeSpan.FromSeconds(5),
        });
        var observer = new Mock<IDrStaleRunRecoveryObserver>();

        var sut = new StaleRunReaperHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            backup.Object,
            restore.Object,
            observer.Object,
            NullLogger<StaleRunReaperHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await Task.Delay(150);
        await sut.StopAsync(CancellationToken.None);

        await using var empty = BuildProvider(_ => { });
        var failSut = new StaleRunReaperHostedService(
            empty.GetRequiredService<IServiceScopeFactory>(),
            backup.Object,
            restore.Object,
            observer.Object,
            NullLogger<StaleRunReaperHostedService>.Instance);
        await failSut.StartAsync(CancellationToken.None);
        await Task.Delay(150);
        await failSut.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task LicenseCompliance_WaitsForStartup_ThenEvaluates_AndSwallowsFailure()
    {
        var license = new Mock<ILicenseService>();
        var status = new LicenseStatusResponse(true, false, false, 40, DateTime.UtcNow.AddDays(40), "hash");
        license.Setup(l => l.GetCurrentStatusAsync(It.IsAny<CancellationToken>())).ReturnsAsync(status);
        license.Setup(l => l.GetStatus()).Returns(status);
        await using var provider = BuildProvider(services =>
            services.AddScoped(_ => license.Object));

        var lifetime = new FakeHostApplicationLifetime();
        var sut = new LicenseComplianceHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            lifetime,
            NullLogger<LicenseComplianceHostedService>.Instance);

        await sut.StartAsync(CancellationToken.None);
        await Task.Delay(80);
        license.Verify(l => l.EvaluateOnStartup(), Times.Never);
        lifetime.SignalStarted();
        await WaitUntilAsync(() => license.Invocations.Any(i => i.Method.Name == nameof(ILicenseService.EvaluateOnStartup)));
        await sut.StopAsync(CancellationToken.None);

        var failing = new Mock<ILicenseService>();
        failing.Setup(l => l.EvaluateOnStartup()).Throws(new InvalidOperationException("license store down"));
        await using var failProvider = BuildProvider(services =>
            services.AddScoped(_ => failing.Object));
        var started = new FakeHostApplicationLifetime(started: true);
        var failSut = new LicenseComplianceHostedService(
            failProvider.GetRequiredService<IServiceScopeFactory>(),
            started,
            NullLogger<LicenseComplianceHostedService>.Instance);
        await failSut.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => failing.Invocations.Count > 0);
        await failSut.StopAsync(CancellationToken.None);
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

    private sealed class FakeHostApplicationLifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource _started = new();
        private readonly CancellationTokenSource _stopping = new();
        private readonly CancellationTokenSource _stopped = new();

        public FakeHostApplicationLifetime(bool started = false)
        {
            if (started)
                _started.Cancel();
        }

        public CancellationToken ApplicationStarted => _started.Token;
        public CancellationToken ApplicationStopping => _stopping.Token;
        public CancellationToken ApplicationStopped => _stopped.Token;
        public void StopApplication() => _stopping.Cancel();
        public void SignalStarted() => _started.Cancel();
    }
}
