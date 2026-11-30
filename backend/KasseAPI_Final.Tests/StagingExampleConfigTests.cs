using KasseAPI_Final.Configuration;
using KasseAPI_Final.Services.FinanzOnlineIntegration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Guards backend/appsettings.Staging.example.json, the template copied onto a Staging host. The example is
/// layered over the base example exactly as the host layers appsettings.json and appsettings.Staging.json.
/// </summary>
public sealed class StagingExampleConfigTests
{
    private static string BackendDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "backend", "appsettings.Staging.example.json")))
            dir = dir.Parent;

        Assert.True(dir is not null, "backend/appsettings.Staging.example.json not found above the test output folder.");
        return Path.Combine(dir!.FullName, "backend");
    }

    private static IConfigurationRoot StagingOverBase(params KeyValuePair<string, string?>[] overrides)
    {
        var backend = BackendDirectory();
        return new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(backend, "appsettings.example.json"), optional: false)
            .AddJsonFile(Path.Combine(backend, "appsettings.Staging.example.json"), optional: false)
            .AddInMemoryCollection(overrides)
            .Build();
    }

    [Fact]
    public void BackupRetention_AsWritten_PassesTheOptionsValidator()
    {
        var options = StagingOverBase().GetSection("Backup").Get<BackupOptions>()!;

        Assert.Equal(BackupRetentionPolicyMode.ReportOnly, options.RetentionPolicyMode);
        Assert.Equal(14, options.ArtifactRetentionDays);
        Assert.Null(BackupRetentionOptionsValidation.Validate(options));
    }

    [Fact]
    public void BackupRetention_WithoutAMode_IsRejected_ProvingTheTestWouldHaveCaughtTheOriginalBug()
    {
        // The example used to set ArtifactRetentionDays and leave the mode at the base default (Disabled).
        var options = StagingOverBase(new KeyValuePair<string, string?>("Backup:RetentionPolicyMode", "Disabled"))
            .GetSection("Backup").Get<BackupOptions>()!;

        var error = BackupRetentionOptionsValidation.Validate(options);

        Assert.NotNull(error);
        Assert.Contains("ArtifactRetentionDays must not be set", error);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public List<(string Category, LogLevel Level, string Message)> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Entries);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(string category, List<(string, LogLevel, string)> sink) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                sink.Add((category, logLevel, formatter(state, exception)));
        }
    }

    /// <summary>Runs the real startup diagnostic with options bound from the example and its Logging section.</summary>
    private static List<(string Category, LogLevel Level, string Message)> RunStartupDiagnostic(IConfiguration configuration)
    {
        var capture = new CapturingLoggerProvider();
        var host = new Mock<IHostEnvironment>();
        host.Setup(e => e.EnvironmentName).Returns(Environments.Staging);

        var services = new ServiceCollection();
        services.AddSingleton(host.Object);
        services.AddLogging(b => b.AddConfiguration(configuration.GetSection("Logging")).AddProvider(capture));
        services.Configure<FinanzOnlineSessionOptions>(configuration.GetSection(FinanzOnlineSessionOptions.SectionName));
        services.Configure<FinanzOnlineRegistrierkassenOptions>(configuration.GetSection(FinanzOnlineRegistrierkassenOptions.SectionName));
        services.Configure<FinanzOnlineTransmissionQueryOptions>(configuration.GetSection(FinanzOnlineTransmissionQueryOptions.SectionName));
        services.Configure<FinanzOnlineOutboxOptions>(configuration.GetSection(FinanzOnlineOutboxOptions.SectionName));
        services.Configure<FinanzOnlineCutoverGuardOptions>(configuration.GetSection(FinanzOnlineCutoverGuardOptions.SectionName));
        services.Configure<FinanzOnlineModeOptions>(configuration.GetSection(FinanzOnlineModeOptions.SectionName));
        services.Configure<FinanzOnlineConnectivityOptions>(configuration.GetSection(FinanzOnlineConnectivityOptions.SectionName));
        services.Configure<FinanzOnlineDevTestOptions>(configuration.GetSection(FinanzOnlineDevTestOptions.SectionName));
        services.Configure<FinanzOnlineSimulationDeveloperOptions>(configuration.GetSection(FinanzOnlineSimulationDeveloperOptions.SectionName));
        services.Configure<FinanzOnlineSimulationOptions>(configuration.GetSection(FinanzOnlineSimulationOptions.SectionName));

        using var provider = services.BuildServiceProvider();
        FinanzOnlineTransportStartupDiagnostics.LogTransportModesAtStartup(provider);
        return capture.Entries;
    }

    [Fact]
    public void StartupSnapshotLine_IsLogged_WithTheStagingExampleLoggingConfig()
    {
        var entries = RunStartupDiagnostic(StagingOverBase());

        var snapshot = Assert.Single(entries, e => e.Message.StartsWith("FinanzOnline startup snapshot:", StringComparison.Ordinal));
        Assert.Equal("FinanzOnline.TransportStartup", snapshot.Category);
        Assert.Equal(LogLevel.Information, snapshot.Level);
        // The values the BMF TEST checklist (P5) tells Ops to read.
        Assert.Contains("Mode=Test", snapshot.Message);
        Assert.Contains("RegistrierkassenEnableRealTestSubmission=True", snapshot.Message);
        Assert.Contains("TransmissionQueryEnableRealTestQuery=True", snapshot.Message);
    }

    [Fact]
    public void StartupSnapshotLine_IsHidden_WhenTheCategoryFallsBackToTheWarningDefault()
    {
        // Control: this is what the example did before the category was listed. Default is Warning.
        var entries = RunStartupDiagnostic(StagingOverBase(
            new KeyValuePair<string, string?>("Logging:LogLevel:FinanzOnline.TransportStartup", "Warning")));

        Assert.DoesNotContain(entries, e => e.Message.StartsWith("FinanzOnline startup snapshot:", StringComparison.Ordinal));
    }
}
