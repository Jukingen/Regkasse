using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Constants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KasseAPI_Final.Tse.Fiskaly;

/// <summary>Result of comparing active Austrian tenants with their Fiskaly credential rows.</summary>
public sealed record FiskalyCredentialCoverage(
    int ActiveTenantCount,
    int MissingCount,
    IReadOnlyList<string> MissingTenantSlugs);

/// <summary>
/// One-time startup check (warning only, never fatal): outside Development the credential resolver returns
/// per-tenant credentials from <c>tenant_fiskaly_credentials</c> and never the host-level keys
/// (<see cref="FiskalyTenantCredentialResolver"/>), so an active tenant without an active credential row
/// cannot sign and fails closed at its first payment. This surfaces that at startup instead.
/// <para>
/// It does not throw: tenants legitimately add credentials after a deployment (FA Fiskaly settings), so a hard
/// failure would block fresh installs. It logs counts and tenant slugs only, never credential material.
/// </para>
/// </summary>
public sealed class FiskalyTenantCredentialStartupCheck : BackgroundService
{
    private const int MaxListedTenants = 10;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<FiskalyOptions> _options;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<FiskalyTenantCredentialStartupCheck> _logger;
    private readonly TimeSpan _startupDelay;

    public FiskalyTenantCredentialStartupCheck(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<FiskalyOptions> options,
        IHostEnvironment environment,
        ILogger<FiskalyTenantCredentialStartupCheck> logger)
        : this(scopeFactory, options, environment, logger, TimeSpan.FromSeconds(15))
    {
    }

    internal FiskalyTenantCredentialStartupCheck(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<FiskalyOptions> options,
        IHostEnvironment environment,
        ILogger<FiskalyTenantCredentialStartupCheck> logger,
        TimeSpan startupDelay)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _environment = environment;
        _logger = logger;
        _startupDelay = startupDelay;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Development resolves host keys instead of tenant rows; OpenAPI export has no database.
        if (_environment.IsDevelopment() || OpenApiExportMode.IsEnabled)
            return;

        if (!_options.CurrentValue.IsEffectivelyEnabled(null))
        {
            _logger.LogDebug("Fiskaly tenant credential startup check skipped (Fiskaly:Enabled=false).");
            return;
        }

        try
        {
            // Let migrations and the host finish starting before touching the database.
            if (_startupDelay > TimeSpan.Zero)
                await Task.Delay(_startupDelay, stoppingToken).ConfigureAwait(false);

            await RunOnceAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Application shutting down.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Fiskaly tenant credential startup check failed; credential coverage not evaluated.");
        }
    }

    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        // Singleton + EF: create a scope first, then the context from the factory.
        using var scope = _scopeFactory.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var coverage = await EvaluateCoverageAsync(db, cancellationToken).ConfigureAwait(false);

        if (coverage.MissingCount > 0)
        {
            _logger.LogWarning(
                "Fiskaly credential coverage: {Missing} of {Active} active Austrian tenant(s) have no active Fiskaly credentials " +
                "(tenant_fiskaly_credentials). Signing for these tenants fails closed in {Environment}. " +
                "Tenants (first {Max}): {Tenants}. Configure them in the Admin Fiskaly settings.",
                coverage.MissingCount,
                coverage.ActiveTenantCount,
                _environment.EnvironmentName,
                MaxListedTenants,
                string.Join(", ", coverage.MissingTenantSlugs));
        }
        else
        {
            _logger.LogInformation(
                "Fiskaly credential coverage: all {Active} active Austrian tenant(s) have active Fiskaly credentials.",
                coverage.ActiveTenantCount);
        }
    }

    /// <summary>
    /// Active, non-platform tenants whose company country is Austria (null / unknown counts as AT, like the rest of the
    /// country layer) and that have no <em>active</em> credential row.
    /// </summary>
    internal static async Task<FiskalyCredentialCoverage> EvaluateCoverageAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var tenants = await db.Tenants
            .AsNoTracking()
            .Where(t => t.Status == TenantStatuses.Active && t.Id != SystemTenantIds.Platform)
            .Select(t => new { t.Id, t.Slug })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Platform-level read across tenants at startup (no ambient tenant), so the tenant query filter is bypassed on purpose.
        var nonAustrian = (await db.CompanySettings
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(c => c.Country != null && c.Country.Trim() != string.Empty && c.Country.ToUpper() != "AT")
                .Select(c => c.TenantId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToHashSet();

        var withActiveCredentials = (await db.TenantFiskalyCredentials
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(c => c.IsActive)
                .Select(c => c.TenantId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToHashSet();

        var relevant = tenants.Where(t => !nonAustrian.Contains(t.Id)).ToList();
        var missing = relevant
            .Where(t => !withActiveCredentials.Contains(t.Id))
            .Select(t => t.Slug)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();

        return new FiskalyCredentialCoverage(
            relevant.Count,
            missing.Count,
            missing.Take(MaxListedTenants).ToList());
    }
}
