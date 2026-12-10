using Sentry.AspNetCore;
using Sentry.Extensibility;

namespace KasseAPI_Final.Services.Monitoring;

/// <summary>
/// Wires Sentry on the web host. An empty <c>Sentry:Dsn</c> leaves the SDK disabled and does not throw.
/// </summary>
internal static class SentryHost
{
    internal static void UseRegkasseSentry(this WebApplicationBuilder builder, IDiagnosticLogger? diagnosticLogger = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var dsn = builder.Configuration["Sentry:Dsn"]?.Trim() ?? string.Empty;
        var tracesSampleRate = SentrySampling.Resolve(
            Environment.GetEnvironmentVariable(SentrySampling.TracesSampleRateVariable),
            builder.Configuration["Sentry:TracesSampleRate"],
            SentrySampling.DefaultTracesSampleRate);
        var errorSampleRate = SentrySampling.Resolve(
            Environment.GetEnvironmentVariable(SentrySampling.ErrorSampleRateVariable),
            builder.Configuration["Sentry:SampleRate"],
            SentrySampling.DefaultErrorSampleRate);

        var environment = builder.Environment.EnvironmentName;
        var release = typeof(SentryHost).Assembly.GetName().Version?.ToString() ?? "0.0.0";

        builder.WebHost.UseSentry(options =>
        {
            options.Dsn = dsn;
            options.Environment = environment;
            options.Release = release;
            options.TracesSampleRate = tracesSampleRate;
            options.SampleRate = (float)errorSampleRate;
            options.SendDefaultPii = false;
            options.AttachStacktrace = true;
            options.AdjustStandardEnvironmentNameCasing = false;
            options.Debug = false;
            options.TracesSampler = context =>
            {
                var path = context.TryGetHttpPath();
                return SentryPiiScrubber.IsIgnoredPath(path) ? 0 : null;
            };
            options.SetBeforeSend(SentryPiiScrubber.BeforeSend);
            options.AddEventProcessor(StartupConfigCriticalFingerprint.Instance);
            options.AddEventProcessor(LicenseFingerprintDegradedProcessor.Instance);
            options.SetBeforeSendTransaction(SentryPiiScrubber.BeforeSendTransaction);
            if (diagnosticLogger != null)
                options.DiagnosticLogger = diagnosticLogger;
        });
    }

    /// <summary>
    /// Fingerprints startup config Critical logs so repeats collapse in Sentry.
    /// Other events are returned unchanged. Does not drop events and does not set MinimumEventLevel.
    /// MEL maps <c>LogLevel.Critical</c> to <see cref="SentryLevel.Fatal"/>.
    /// <c>EventId.ToString()</c> is the event name when set, so the <c>eventId</c> tag is matched by name and by numeric id.
    /// </summary>
    private sealed class StartupConfigCriticalFingerprint : ISentryEventProcessor
    {
        internal static readonly StartupConfigCriticalFingerprint Instance = new();

        internal const string FingerprintValue = "startup-config-critical";

        public SentryEvent? Process(SentryEvent sentryEvent)
        {
            if (IsStartupConfigCritical(sentryEvent))
                sentryEvent.Fingerprint = [FingerprintValue];
            return sentryEvent;
        }

        private static bool IsStartupConfigCritical(SentryEvent sentryEvent)
        {
            if (sentryEvent.Tags.TryGetValue("eventId", out var eventId)
                && (IndicatesEvent(eventId, "71002", "TseUnsafeProductionModeEnabled")
                    || IndicatesEvent(eventId, "72001", "RksvFinanzOnlineFakeRejectedInProduction")))
            {
                return true;
            }

            if (sentryEvent.Level != SentryLevel.Fatal)
                return false;

            var logger = sentryEvent.Logger;
            return logger != null
                && (logger.Contains("TseProductionOptionsValidator", StringComparison.Ordinal)
                    || logger.Contains("RksvFinanzOnlineSubmissionOptionsValidator", StringComparison.Ordinal));
        }

        private static bool IndicatesEvent(string tagValue, string numericId, string eventName) =>
            tagValue.Contains(numericId, StringComparison.Ordinal)
            || tagValue.Contains(eventName, StringComparison.Ordinal);
    }

    /// <summary>
    /// Groups degraded license machine fingerprints. Other events are returned unchanged.
    /// Does not drop events and does not set MinimumEventLevel.
    /// </summary>
    private sealed class LicenseFingerprintDegradedProcessor : ISentryEventProcessor
    {
        internal static readonly LicenseFingerprintDegradedProcessor Instance = new();

        internal const string FingerprintValue = "license-fingerprint-degraded";

        public SentryEvent? Process(SentryEvent sentryEvent)
        {
            if (IsLicenseFingerprintDegraded(sentryEvent))
                sentryEvent.Fingerprint = [FingerprintValue];
            return sentryEvent;
        }

        private static bool IsLicenseFingerprintDegraded(SentryEvent sentryEvent)
        {
            if (sentryEvent.Tags.TryGetValue("eventId", out var eventId)
                && (eventId.Contains("71051", StringComparison.Ordinal)
                    || eventId.Contains("LicenseFingerprintDegraded", StringComparison.Ordinal)))
            {
                return true;
            }

            if (sentryEvent.Tags.TryGetValue("licenseFingerprintSentinels", out var tagged)
                && !string.IsNullOrWhiteSpace(tagged))
            {
                return true;
            }

            return sentryEvent.Extra.TryGetValue("licenseFingerprintSentinels", out var scoped)
                && scoped is string text
                && !string.IsNullOrWhiteSpace(text);
        }
    }
}
