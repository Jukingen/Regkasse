using KasseAPI_Final.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace KasseAPI_Final.Services.FinanzOnlineIntegration;

/// <summary>
/// Startup fail-closed validation for <c>FinanzOnline:RksvSubmission</c> outside Development
/// (Production, Staging and any other non-Development environment).
/// <para>
/// Outside Development the RKSV Startbeleg/Jahresbeleg submission client must be a complete, outbound-enabled
/// <see cref="RksvFinanzOnlineSubmissionClientKind.Real"/> configuration. Otherwise every submission would end as
/// a <c>PermanentFailure</c> in the FinanzOnline outbox and the legal Belegcheck window could be missed silently.
/// </para>
/// <para>
/// <c>ClientKind=Fake</c> and <c>NotImplemented</c> fail outside Development.
/// <c>AllowFakeClientInProduction</c> remains on the options object for existing configs and is ignored here.
/// </para>
/// Development is never validated here, so the default Fake client keeps working locally.
/// </summary>
public sealed class RksvFinanzOnlineSubmissionOptionsValidator : IValidateOptions<RksvFinanzOnlineSubmissionClientOptions>
{
    /// <summary>Fake client is forbidden / escape hatch used.</summary>
    public static readonly EventId RejectedEventId = new(72001, "RksvFinanzOnlineFakeRejectedInProduction");

    /// <summary>Non-Development configuration is not a complete Real client configuration.</summary>
    public static readonly EventId IncompleteConfigEventId = new(72002, "RksvFinanzOnlineSubmissionConfigIncomplete");

    private const string Section = RksvFinanzOnlineSubmissionClientOptions.SectionName;

    private readonly IHostEnvironment _environment;
    private readonly ILogger<RksvFinanzOnlineSubmissionOptionsValidator> _logger;

    public RksvFinanzOnlineSubmissionOptionsValidator(
        IHostEnvironment environment,
        ILogger<RksvFinanzOnlineSubmissionOptionsValidator> logger)
    {
        _environment = environment;
        _logger = logger;
    }

    public ValidateOptionsResult Validate(string? name, RksvFinanzOnlineSubmissionClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (_environment.IsDevelopment())
            return ValidateOptionsResult.Success;

        var failures = new List<string>();

        switch (options.ClientKind)
        {
            case RksvFinanzOnlineSubmissionClientKind.Real:
                break;
            case RksvFinanzOnlineSubmissionClientKind.Fake:
            case RksvFinanzOnlineSubmissionClientKind.NotImplemented:
                failures.Add(
                    $"{Section}:ClientKind is '{options.ClientKind}' but the host is not Development. " +
                    "A Fake FinanzOnline client is not allowed outside Development because submissions never reach BMF. " +
                    "Set ClientKind=Real and provide complete Real configuration, or run in Development.");
                break;
            default:
                failures.Add(
                    $"{Section}:ClientKind is '{options.ClientKind}' but the host is not Development. " +
                    "Set ClientKind=Real and provide complete Real configuration, or run in Development.");
                break;
        }

        if (!options.Enabled)
            failures.Add($"{Section}:Enabled must be true.");

        if (!options.AllowOutboundNetworkCalls)
            failures.Add($"{Section}:AllowOutboundNetworkCalls must be true.");

        if (string.IsNullOrWhiteSpace(options.EndpointUrl))
        {
            failures.Add($"{Section}:EndpointUrl is required.");
        }
        else if (!Uri.TryCreate(options.EndpointUrl.Trim(), UriKind.Absolute, out var endpoint)
                 || !string.Equals(endpoint.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            failures.Add($"{Section}:EndpointUrl must be an absolute HTTPS URI.");
        }

        if (string.IsNullOrWhiteSpace(options.ParticipantCredentialsConfigurationKey))
            failures.Add($"{Section}:ParticipantCredentialsConfigurationKey is required (reference name only, never a secret).");

        if (options.TimeoutSeconds < RksvFinanzOnlineSubmissionClientOptions.MinTimeoutSeconds
            || options.TimeoutSeconds > RksvFinanzOnlineSubmissionClientOptions.MaxTimeoutSeconds)
        {
            failures.Add(
                $"{Section}:TimeoutSeconds must be between {RksvFinanzOnlineSubmissionClientOptions.MinTimeoutSeconds} and {RksvFinanzOnlineSubmissionClientOptions.MaxTimeoutSeconds}.");
        }

        if (failures.Count == 0)
            return ValidateOptionsResult.Success;

        var message = string.Join(" ", failures);
        _logger.LogCritical(
            options.ClientKind == RksvFinanzOnlineSubmissionClientKind.Fake ? RejectedEventId : IncompleteConfigEventId,
            "RKSV FinanzOnline submission configuration rejected at startup ({Environment}): {Failures}",
            _environment.EnvironmentName,
            message);

        return ValidateOptionsResult.Fail(failures);
    }
}
