using KasseAPI_Final.Data;
using KasseAPI_Final.HealthChecks;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Constants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class FiskalyTenantCredentialHealthCheckTests
{
    private static DbContextOptions<AppDbContext> NewOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"FiskalyReady_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static IConfiguration Config(bool fiskalyEnabled) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fiskaly:Enabled"] = fiskalyEnabled ? "true" : "false",
            })
            .Build();

    private static IHostEnvironment Env(string name) =>
        TenantTestDoubles.HostEnvironmentReturning(name);

    private static IServiceScopeFactory ScopeFactory(DbContextOptions<AppDbContext> options)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDbContextFactory<AppDbContext>>(
            TenantTestDoubles.DbContextFactoryForTests(options));
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    private static FiskalyTenantCredentialHealthCheck Create(
        string environmentName,
        bool fiskalyEnabled,
        IServiceScopeFactory scopeFactory) =>
        new(
            scopeFactory,
            Env(environmentName),
            Config(fiskalyEnabled),
            NullLogger<FiskalyTenantCredentialHealthCheck>.Instance);

    [Fact]
    public async Task CheckHealthAsync_Production_MissingCredentials_Unhealthy()
    {
        var options = NewOptions();
        await using (var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform)))
        {
            db.Tenants.Add(new Tenant
            {
                Id = Guid.NewGuid(),
                Name = "missing",
                Slug = "missing",
                Status = TenantStatuses.Active,
            });
            await db.SaveChangesAsync();
        }

        var check = Create(Environments.Production, fiskalyEnabled: true, ScopeFactory(options));
        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("Missing BYOK credentials for 1 tenant", result.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckHealthAsync_Production_AllCredentialsPresent_Healthy()
    {
        var options = NewOptions();
        var tenantId = Guid.NewGuid();
        await using (var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform)))
        {
            db.Tenants.Add(new Tenant
            {
                Id = tenantId,
                Name = "ready",
                Slug = "ready",
                Status = TenantStatuses.Active,
            });
            db.TenantFiskalyCredentials.Add(new TenantFiskalyCredential
            {
                TenantId = tenantId,
                IsActive = true,
            });
            await db.SaveChangesAsync();
        }

        var check = Create(Environments.Production, fiskalyEnabled: true, ScopeFactory(options));
        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_Development_MissingCredentials_Healthy()
    {
        var throwing = new Mock<IServiceScopeFactory>();
        throwing.Setup(s => s.CreateScope()).Throws(new InvalidOperationException("should not query"));

        var check = Create(Environments.Development, fiskalyEnabled: true, throwing.Object);
        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Contains("Development", result.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckHealthAsync_FiskalyDisabled_Healthy()
    {
        var throwing = new Mock<IServiceScopeFactory>();
        throwing.Setup(s => s.CreateScope()).Throws(new InvalidOperationException("should not query"));

        var check = Create(Environments.Production, fiskalyEnabled: false, throwing.Object);
        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Contains("disabled", result.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CheckHealthAsync_QueryThrows_Unhealthy()
    {
        var throwing = new Mock<IServiceScopeFactory>();
        throwing.Setup(s => s.CreateScope()).Throws(new InvalidOperationException("database down"));

        var check = Create(Environments.Production, fiskalyEnabled: true, throwing.Object);
        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("database down", result.Description, StringComparison.Ordinal);
    }
}
