using KasseAPI_Final.HealthChecks;
using KasseAPI_Final.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class LicenseHealthCheckTests
{
    [Fact]
    public async Task CheckHealthAsync_Production_LockdownZeroGrace_Unhealthy()
    {
        var snapshot = new LicenseStatusResponse(false, false, true, 0, DateTime.UtcNow.AddDays(-61), "machine");
        var check = Create(Environments.Production, ScopeFor(snapshot));

        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal(
            "License is in Lockdown with zero grace period. Renew the license to restore service.",
            result.Description);
    }

    [Fact]
    public async Task CheckHealthAsync_Production_GraceWrite_Healthy()
    {
        var snapshot = new LicenseStatusResponse(false, false, true, 0, DateTime.UtcNow.AddDays(-1), "machine");
        var check = Create(Environments.Production, ScopeFor(snapshot));

        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_Production_Active_Healthy()
    {
        var snapshot = new LicenseStatusResponse(true, false, false, 10, DateTime.UtcNow.AddDays(10), "machine");
        var check = Create(Environments.Production, ScopeFor(snapshot));

        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_Development_Lockdown_Healthy()
    {
        var throwing = new Mock<IServiceScopeFactory>();
        throwing.Setup(factory => factory.CreateScope()).Throws(new InvalidOperationException("should not query"));
        var check = Create(Environments.Development, throwing.Object);

        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Contains("Development", result.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckHealthAsync_QueryThrows_Unhealthy()
    {
        var license = new Mock<ILicenseService>();
        license.Setup(service => service.GetDeploymentStatus()).Throws(new InvalidOperationException("db down"));
        var logger = new CapturingLogger();
        var check = Create(Environments.Production, ScopeFor(license.Object), logger);

        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("db down", result.Description);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Critical);
    }

    [Fact]
    public void CheckHealthAsync_UnknownStatus_Degraded()
    {
        // DeploymentLicenseValidator only returns defined statuses. The same switch CheckHealthAsync uses
        // treats an undefined value as Degraded.
        var result = LicenseHealthCheck.MapStatus((DeploymentLicenseStatus)999);

        Assert.Equal(HealthStatus.Degraded, result.Status);
    }

    private static LicenseHealthCheck Create(
        string environmentName,
        IServiceScopeFactory scopeFactory,
        ILogger<LicenseHealthCheck>? logger = null) =>
        new(scopeFactory, Env(environmentName), logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<LicenseHealthCheck>.Instance);

    private static IHostEnvironment Env(string name)
    {
        var env = new Mock<IHostEnvironment>();
        env.Setup(e => e.EnvironmentName).Returns(name);
        return env.Object;
    }

    private static IServiceScopeFactory ScopeFor(LicenseStatusResponse snapshot)
    {
        var license = new Mock<ILicenseService>();
        license.Setup(service => service.GetDeploymentStatus()).Returns(snapshot);
        return ScopeFor(license.Object);
    }

    private static IServiceScopeFactory ScopeFor(ILicenseService license)
    {
        var services = new ServiceCollection();
        services.AddSingleton(license);
        services.AddScoped<DeploymentLicenseValidator>();
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    private sealed class CapturingLogger : ILogger<LicenseHealthCheck>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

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
