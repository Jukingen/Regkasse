using KasseAPI_Final.Data;
using KasseAPI_Final.Tse.Fiskaly;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace KasseAPI_Final.HealthChecks;

/// <summary>
/// Readiness gate for per-tenant Fiskaly SIGN AT credentials.
/// Production and Staging are Unhealthy when an active Austrian tenant has no active credential row.
/// The startup warning in <see cref="FiskalyTenantCredentialStartupCheck"/> stays a separate signal.
/// </summary>
public sealed class FiskalyTenantCredentialHealthCheck : IHealthCheck
{
    public const string Name = "fiskaly_tenant_credentials";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly ILogger<FiskalyTenantCredentialHealthCheck> _logger;

    public FiskalyTenantCredentialHealthCheck(
        IServiceScopeFactory scopeFactory,
        IHostEnvironment environment,
        IConfiguration configuration,
        ILogger<FiskalyTenantCredentialHealthCheck> logger)
    {
        _scopeFactory = scopeFactory;
        _environment = environment;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (!_configuration.GetValue("Fiskaly:Enabled", false))
            return HealthCheckResult.Healthy("Fiskaly disabled by configuration.");

        if (_environment.IsDevelopment())
            return HealthCheckResult.Healthy("Fiskaly credentials are not required in Development.");

        if (!_environment.IsProduction() && !_environment.IsStaging())
        {
            return HealthCheckResult.Degraded(
                "Unknown environment; Fiskaly credential coverage not checked.");
        }

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var coverage = await FiskalyTenantCredentialStartupCheck
                .EvaluateCoverageAsync(db, cancellationToken)
                .ConfigureAwait(false);

            if (coverage.MissingCount > 0)
            {
                return HealthCheckResult.Unhealthy(
                    $"Missing BYOK credentials for {coverage.MissingCount} tenant(s). " +
                    "Configure per-tenant Fiskaly SIGN AT credentials in the admin UI or via the credentials endpoint.");
            }

            return HealthCheckResult.Healthy(
                "All active Austrian tenants have active Fiskaly credentials.");
        }
        catch (Exception ex)
        {
            _logger.LogCritical(
                ex,
                "Fiskaly tenant credential coverage could not be evaluated. Readiness is Unhealthy.");
            return HealthCheckResult.Unhealthy(ex.Message, ex);
        }
    }
}
