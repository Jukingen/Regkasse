using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Constants;
using KasseAPI_Final.Tse.Fiskaly;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Startup check that warns (never throws) when active Austrian tenants have no active Fiskaly credentials.
/// Outside Development signing uses per-tenant rows only, so a missing row fails closed at the first payment.
/// </summary>
public sealed class FiskalyTenantCredentialStartupCheckTests
{
    private const string SecretMarker = "SUPER-SECRET-PROTECTED-VALUE";

    private static readonly Guid TenantWithCredentials = Guid.NewGuid();
    private static readonly Guid TenantNoRow = Guid.NewGuid();
    private static readonly Guid TenantInactiveRow = Guid.NewGuid();
    private static readonly Guid TenantGerman = Guid.NewGuid();
    private static readonly Guid TenantSuspended = Guid.NewGuid();
    private static readonly Guid TenantNoSettings = Guid.NewGuid();

    private static DbContextOptions<AppDbContext> NewOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"FiskalyCoverage_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static async Task SeedAsync(DbContextOptions<AppDbContext> options)
    {
        await using var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));

        void AddTenant(Guid id, string slug, string status = TenantStatuses.Active) =>
            db.Tenants.Add(new Tenant { Id = id, Name = slug, Slug = slug, Status = status });

        db.Tenants.Add(new Tenant
        {
            Id = SystemTenantIds.Platform,
            Name = "Platform",
            Slug = SystemTenantIds.PlatformSlug,
            Status = TenantStatuses.Active, // sentinel must still be excluded
        });
        AddTenant(TenantWithCredentials, "has-credentials");
        AddTenant(TenantNoRow, "no-row");
        AddTenant(TenantInactiveRow, "inactive-row");
        AddTenant(TenantGerman, "german-tenant");
        AddTenant(TenantSuspended, "suspended-tenant", TenantStatuses.Suspended);
        AddTenant(TenantNoSettings, "no-settings"); // no company_settings row: country defaults to AT

        db.CompanySettings.AddRange(
            new CompanySettings { TenantId = TenantWithCredentials, Country = "AT" },
            new CompanySettings { TenantId = TenantNoRow, Country = "AT" },
            new CompanySettings { TenantId = TenantInactiveRow, Country = "at" },
            new CompanySettings { TenantId = TenantGerman, Country = "DE" },
            new CompanySettings { TenantId = TenantSuspended, Country = "AT" });

        db.TenantFiskalyCredentials.AddRange(
            new TenantFiskalyCredential
            {
                TenantId = TenantWithCredentials,
                IsActive = true,
                ApiKeyProtected = SecretMarker,
                ApiSecretProtected = SecretMarker,
            },
            new TenantFiskalyCredential
            {
                TenantId = TenantInactiveRow,
                IsActive = false,
                ApiKeyProtected = SecretMarker,
                ApiSecretProtected = SecretMarker,
            });

        await db.SaveChangesAsync();
    }

    private static FiskalyTenantCredentialStartupCheck CreateSut(
        DbContextOptions<AppDbContext> options,
        string environmentName,
        out CapturingLogger logger,
        bool fiskalyEnabled = true,
        Mock<IServiceScopeFactory>? scopeFactoryOverride = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(TenantTestDoubles.DbContextFactoryForTests(options));
        var provider = services.BuildServiceProvider();

        var monitor = new Mock<IOptionsMonitor<FiskalyOptions>>();
        monitor.SetupGet(m => m.CurrentValue).Returns(new FiskalyOptions { Enabled = fiskalyEnabled });

        logger = new CapturingLogger();
        return new FiskalyTenantCredentialStartupCheck(
            scopeFactoryOverride?.Object ?? provider.GetRequiredService<IServiceScopeFactory>(),
            monitor.Object,
            TenantTestDoubles.HostEnvironmentReturning(environmentName),
            logger,
            TimeSpan.Zero);
    }

    [Fact]
    public async Task EvaluateCoverage_ReportsOnlyActiveAustrianTenantsWithoutAnActiveCredentialRow()
    {
        var options = NewOptions();
        await SeedAsync(options);
        await using var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));

        var coverage = await FiskalyTenantCredentialStartupCheck.EvaluateCoverageAsync(db, CancellationToken.None);

        // Relevant: has-credentials, no-row, inactive-row, no-settings (AT by default). Excluded: platform sentinel,
        // german-tenant (DE), suspended-tenant (not active).
        Assert.Equal(4, coverage.ActiveTenantCount);
        Assert.Equal(3, coverage.MissingCount);
        Assert.Equal(new[] { "inactive-row", "no-row", "no-settings" }, coverage.MissingTenantSlugs);
    }

    [Fact]
    public async Task EvaluateCoverage_CapsTheListedTenantsButKeepsTheFullCount()
    {
        var options = NewOptions();
        await using (var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform)))
        {
            for (var i = 0; i < 14; i++)
                db.Tenants.Add(new Tenant { Id = Guid.NewGuid(), Name = $"t{i}", Slug = $"tenant-{i:D2}", Status = TenantStatuses.Active });
            await db.SaveChangesAsync();
        }

        await using var read = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
        var coverage = await FiskalyTenantCredentialStartupCheck.EvaluateCoverageAsync(read, CancellationToken.None);

        Assert.Equal(14, coverage.MissingCount);
        Assert.Equal(10, coverage.MissingTenantSlugs.Count);
    }

    [Fact]
    public async Task RunOnce_LogsWarningWithCountAndSlugs_ButNeverCredentialMaterial()
    {
        var options = NewOptions();
        await SeedAsync(options);
        var sut = CreateSut(options, Environments.Production, out var logger);

        await sut.RunOnceAsync(CancellationToken.None);

        var warning = Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("3 of 4", warning.Message);
        Assert.Contains("no-row", warning.Message);
        Assert.Contains("inactive-row", warning.Message);
        Assert.DoesNotContain("has-credentials", warning.Message);
        Assert.DoesNotContain(SecretMarker, string.Join("\n", logger.Entries.Select(e => e.Message)));
    }

    [Fact]
    public async Task RunOnce_LogsInformationWhenEveryRelevantTenantHasCredentials()
    {
        var options = NewOptions();
        await using (var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform)))
        {
            db.Tenants.Add(new Tenant { Id = TenantWithCredentials, Name = "ok", Slug = "ok", Status = TenantStatuses.Active });
            db.TenantFiskalyCredentials.Add(new TenantFiskalyCredential { TenantId = TenantWithCredentials, IsActive = true });
            await db.SaveChangesAsync();
        }

        var sut = CreateSut(options, Environments.Production, out var logger);
        await sut.RunOnceAsync(CancellationToken.None);

        Assert.DoesNotContain(logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Information && e.Message.Contains("all 1"));
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task Execute_IsSkippedInDevelopmentAndWhenFiskalyIsDisabled(string environmentName, bool fiskalyEnabled)
    {
        var scopeFactory = new Mock<IServiceScopeFactory>(MockBehavior.Strict);
        var sut = CreateSut(NewOptions(), environmentName, out _, fiskalyEnabled, scopeFactory);

        await sut.StartAsync(CancellationToken.None);
        await sut.ExecuteTask!;
        await sut.StopAsync(CancellationToken.None);

        // Strict mock: any CreateScope() call would have thrown. The check must not touch the database.
        scopeFactory.Verify(f => f.CreateScope(), Times.Never);
    }

    [Fact]
    public async Task Execute_NeverThrows_WhenTheDatabaseIsUnavailable_AndLogsAWarning()
    {
        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope()).Throws(new InvalidOperationException("database down"));
        var sut = CreateSut(NewOptions(), Environments.Production, out var logger, scopeFactoryOverride: scopeFactory);

        await sut.StartAsync(CancellationToken.None);
        await sut.ExecuteTask!; // would fault the task (and the host) if the exception escaped
        await sut.StopAsync(CancellationToken.None);

        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("startup check failed"));
    }

    private sealed class CapturingLogger : ILogger<FiskalyTenantCredentialStartupCheck>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
