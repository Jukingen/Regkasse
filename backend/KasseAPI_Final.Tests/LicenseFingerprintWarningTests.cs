using KasseAPI_Final.Services;
using Microsoft.Extensions.Logging;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Sentinel segments are the same strings <c>ComputeMachineIdentity</c> writes.
/// NIC and <c>/etc/machine-id</c> are host state, so these tests call
/// <see cref="LicenseStorageService.WarnIfLicenseFingerprintDegraded"/> with those segments.
/// </summary>
public sealed class LicenseFingerprintWarningTests
{
    [Fact]
    public void ComputeMachineIdentity_NoMacEmitsWarning()
    {
        var logger = new CapturingLogger();

        LicenseStorageService.WarnIfLicenseFingerprintDegraded(
            logger,
            "cash-1|NO_MAC|WIN|stable-machine-id");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(LicenseStorageService.LicenseFingerprintDegradedEventId, entry.EventId);
        Assert.Contains("NO_MAC", entry.Message, StringComparison.Ordinal);
        Assert.Equal("NO_MAC", logger.Scopes.Single());
    }

    [Fact]
    public void ComputeMachineIdentity_HealthyFingerprintDoesNotWarn()
    {
        var logger = new CapturingLogger();

        LicenseStorageService.WarnIfLicenseFingerprintDegraded(
            logger,
            "cash-1|00:11:22:33:44:55|LINUX|0123456789abcdef");

        Assert.Empty(logger.Entries);
        Assert.Empty(logger.Scopes);
    }

    [Fact]
    public void ComputeMachineIdentity_MultipleSentinelsListsAll()
    {
        var logger = new CapturingLogger();

        LicenseStorageService.WarnIfLicenseFingerprintDegraded(
            logger,
            "cash-1|NO_MAC|LINUX|NO_MACHINE_ID");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LicenseStorageService.LicenseFingerprintDegradedEventId, entry.EventId);
        Assert.Contains("NO_MAC,NO_MACHINE_ID", entry.Message, StringComparison.Ordinal);
        Assert.Equal("NO_MAC,NO_MACHINE_ID", logger.Scopes.Single());
    }

    private sealed class CapturingLogger : ILogger
    {
        public List<(LogLevel Level, EventId EventId, string Message)> Entries { get; } = [];

        public List<string> Scopes { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            if (state is IEnumerable<KeyValuePair<string, object>> pairs
                && pairs.FirstOrDefault(pair => pair.Key == "licenseFingerprintSentinels").Value is string sentinels)
            {
                Scopes.Add(sentinels);
            }

            return Empty.Instance;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, eventId, formatter(state, exception)));

        private sealed class Empty : IDisposable
        {
            public static readonly Empty Instance = new();
            public void Dispose()
            {
            }
        }
    }
}
