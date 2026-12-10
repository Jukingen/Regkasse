using KasseAPI_Final.Services;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace KasseAPI_Final.HealthChecks;

/// <summary>
/// Readiness gate for the deployment license. Lockdown and NoLicense remove the pod from the load balancer.
/// Grace and Development stay Healthy. The process keeps running; <see cref="Middleware.LicenseMiddleware"/> is unchanged.
/// </summary>
public sealed class LicenseHealthCheck : IHealthCheck
{
    public const string Name = "license_status";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<LicenseHealthCheck> _logger;

    public LicenseHealthCheck(
        IServiceScopeFactory scopeFactory,
        IHostEnvironment environment,
        ILogger<LicenseHealthCheck> logger)
    {
        _scopeFactory = scopeFactory;
        _environment = environment;
        _logger = logger;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (_environment.IsDevelopment())
            return Task.FromResult(HealthCheckResult.Healthy("License enforcement is disabled in Development."));

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var license = scope.ServiceProvider.GetRequiredService<ILicenseService>();
            var validator = scope.ServiceProvider.GetRequiredService<DeploymentLicenseValidator>();
            var status = validator.GetStatus(license.GetDeploymentStatus());
            return Task.FromResult(MapStatus(status));
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "License status could not be evaluated. Readiness is Unhealthy.");
            return Task.FromResult(HealthCheckResult.Unhealthy(ex.Message, ex));
        }
    }

    /// <summary>
    /// Maps the raw <see cref="DeploymentLicenseStatus"/> from <see cref="DeploymentLicenseValidator"/>.
    /// Non-expired trial is <see cref="DeploymentLicenseStatus.Active"/>. Undefined values are Degraded.
    /// </summary>
    internal static HealthCheckResult MapStatus(DeploymentLicenseStatus status) => status switch
    {
        DeploymentLicenseStatus.Active
            or DeploymentLicenseStatus.GraceWrite
            or DeploymentLicenseStatus.GraceReadOnly =>
            HealthCheckResult.Healthy($"License is in {status}."),
        DeploymentLicenseStatus.Lockdown
            or DeploymentLicenseStatus.NoLicense =>
            HealthCheckResult.Unhealthy(
                $"License is in {status} with zero grace period. Renew the license to restore service."),
        _ => HealthCheckResult.Degraded($"License status {status} is not recognized."),
    };
}
