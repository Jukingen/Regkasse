using System.Globalization;
using System.Reflection;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ElmahCore.Mvc;
using ElmahCore.Postgresql;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Repositories;
using KasseAPI_Final.HealthChecks;
using KasseAPI_Final.Hubs;
using KasseAPI_Final.Logging;
using KasseAPI_Final.Middleware;
using KasseAPI_Final.ModelBinding;
using KasseAPI_Final.Models;
using KasseAPI_Final.Security;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Activity;
using KasseAPI_Final.Services.AdminCashRegisters;
using KasseAPI_Final.Services.AdminProducts;
using KasseAPI_Final.Services.AdminTenants;
using KasseAPI_Final.Services.App;
using KasseAPI_Final.Services.Auth;
using KasseAPI_Final.Services.Backup;
using KasseAPI_Final.Services.Backup.PgDump;
using KasseAPI_Final.Services.Billing;
using KasseAPI_Final.Services.Caching;
using KasseAPI_Final.Services.Countries;
using KasseAPI_Final.Services.Countries.Strategies;
using KasseAPI_Final.Services.Limits;
using KasseAPI_Final.Services.CriticalActions;
using KasseAPI_Final.Services.Operations;
using KasseAPI_Final.Services.GracePeriods;
using KasseAPI_Final.Services.DataDeletion;
using KasseAPI_Final.Services.DataExport;
using KasseAPI_Final.Services.DataRetention;
using KasseAPI_Final.Services.DemoRequests;
using KasseAPI_Final.Services.DigitalServices;
using KasseAPI_Final.Services.Email;
using KasseAPI_Final.Services.FinanzOnlineIntegration;
using KasseAPI_Final.Services.Hosted;
using KasseAPI_Final.Services.LegalExportCompleteness;
using KasseAPI_Final.Services.License;
using KasseAPI_Final.Services.LicenseTest;
using KasseAPI_Final.Services.Loyalty;
using KasseAPI_Final.Services.Metrics;
using KasseAPI_Final.Services.Monitoring;
using KasseAPI_Final.Services.OperationalRuns;
using KasseAPI_Final.Services.Order;
using KasseAPI_Final.Services.Preorder;
using KasseAPI_Final.Services.OnlinePayments;
using KasseAPI_Final.Services.PaymentGateway;
using KasseAPI_Final.Services.Pricing;
using KasseAPI_Final.Services.Reports;
using KasseAPI_Final.Services.RestoreVerification;
using KasseAPI_Final.Services.Rksv;
using KasseAPI_Final.Services.Security;
using KasseAPI_Final.Services.Tenancy;
using KasseAPI_Final.Services.Tse;
using KasseAPI_Final.Services.PosTables;
using KasseAPI_Final.Services.VerticalProfiles;
using KasseAPI_Final.Services.Vouchers;
using KasseAPI_Final.Services.Website;
using KasseAPI_Final.Sites;
using KasseAPI_Final.Swagger;
using KasseAPI_Final.Tenancy;
using KasseAPI_Final.Tse;
using KasseAPI_Final.Tse.Fiskaly;
using KasseAPI_Final.Tse.Providers; // FiskalyOptionsFromTseProvidersPostConfigure, UnsupportedVendorTseProvider
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.EventLog;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Npgsql;
using Prometheus;
using QuestPDF.Infrastructure;
using AdminTenantLicenseKeyService = KasseAPI_Final.Services.AdminTenants.TenantLicenseService;
using BillingTenantLicenseService = KasseAPI_Final.Services.Billing.TenantLicenseService;
using IAdminTenantLicenseKeyService = KasseAPI_Final.Services.AdminTenants.ITenantLicenseService;
using IBillingTenantLicenseService = KasseAPI_Final.Services.Billing.ITenantLicenseService;

namespace KasseAPI_Final;

internal static class ApplicationHost
{
    /// <summary>
    /// Named CORS policy for browser clients (POS / FA / Sites). Not an allow-all policy â€”
    /// Development trusts local/LAN hosts; Production trusts <c>Cors:AllowedOrigins</c> plus <c>*.regkasse.at</c>.
    /// </summary>
    internal const string CorsPolicyName = "RegkasseClients";

    /// <summary>
    /// Development-only CORS origin check: loopback (any port) and RFC1918 IPv4 (Expo on LAN).
    /// Avoids brittle hard-coded LAN IPs and IPv6 (::1) mismatches vs localhost.
    /// </summary>
    private static bool IsTrustedDevelopmentCorsOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin))
            return false;
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
            return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return false;
        if (TenantHostNames.IsTrustedLocalDevCorsHost(uri.Host))
            return true;
        if (!IPAddress.TryParse(uri.Host, out var ip))
            return false;
        if (IPAddress.IsLoopback(ip))
            return true;
        if (ip.AddressFamily != AddressFamily.InterNetwork)
            return false;
        var b = ip.GetAddressBytes();
        if (b.Length != 4)
            return false;
        if (b[0] == 10)
            return true;
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            return true;
        return b[0] == 192 && b[1] == 168;
    }

    /// <summary>
    /// Production CORS: exact <c>Cors:AllowedOrigins</c> entries, or HTTPS origins on <c>*.regkasse.at</c>
    /// (POS / FA / shared Sites / tenant slug hosts). Custom domains must be listed explicitly.
    /// </summary>
    private static bool IsTrustedProductionCorsOrigin(string? origin, IReadOnlySet<string> configuredOrigins)
    {
        if (string.IsNullOrWhiteSpace(origin))
            return false;
        if (configuredOrigins.Contains(origin))
            return true;
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
            return false;
        if (uri.Scheme != Uri.UriSchemeHttps)
            return false;
        return TenantHostNames.IsRegkassePlatformWebOriginHost(uri.Host);
    }

    /// <summary>
    /// Development HTTP listen port: first non-default port from semicolon-separated configuration <c>Urls</c>, else 5184.
    /// </summary>
    private static int GetDevelopmentHttpListenPort(IConfiguration configuration)
    {
        const int defaultPort = 5184;
        var raw = configuration["Urls"];
        if (string.IsNullOrWhiteSpace(raw))
            return defaultPort;

        foreach (var segment in raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Uri.TryCreate(segment, UriKind.Absolute, out var uri))
                continue;
            if (uri.Port <= 0)
                continue;
            var isDefaultWellKnown =
                (uri.Scheme == Uri.UriSchemeHttp && uri.Port == 80)
                || (uri.Scheme == Uri.UriSchemeHttps && uri.Port == 443);
            if (!isDefaultWellKnown)
                return uri.Port;
        }

        return defaultPort;
    }

    /// <summary>
    /// Open HTTP connections Kestrel will hold. The framework default is unlimited.
    /// 1000 leaves room for the 500-cashier stress burst. It does not enlarge the TCP accept queue.
    /// </summary>
    internal const int KestrelMaxConcurrentConnections = 1000;

    /// <summary>
    /// Pending connection queue length. Kestrel's default is 512.
    /// A full queue is reset with <c>WSAECONNREFUSED</c>, which clients report as connection refused.
    /// </summary>
    internal const int KestrelListenBacklog = 2048;

    /// <summary>
    /// Value passed to <c>listen</c>. On Windows a positive backlog is silently capped at 200
    /// (<c>SOMAXCONN</c>). <c>SOMAXCONN_HINT(n)</c> is <c>-n</c> and is honored in the range 200–65535.
    /// Linux uses the positive value, then caps it with <c>net.core.somaxconn</c>.
    /// </summary>
    internal static int EffectiveListenBacklog =>
        OperatingSystem.IsWindows() ? -KestrelListenBacklog : KestrelListenBacklog;

    /// <summary>
    /// Connection ceilings. These do not enlarge the TCP accept queue; see <see cref="ConfigureListenBacklog"/>.
    /// </summary>
    internal static void ConfigureKestrelLimits(Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions options)
    {
        options.Limits.MaxConcurrentConnections = KestrelMaxConcurrentConnections;
        options.Limits.MaxConcurrentUpgradedConnections = KestrelMaxConcurrentConnections;
    }

    /// <summary>
    /// Raises the socket accept queue. On .NET 10 the backlog lives on <c>SocketTransportOptions</c>, not <c>ListenOptions</c>.
    /// </summary>
    internal static void ConfigureListenBacklog(IWebHostBuilder webHost)
    {
        webHost.UseSockets(socket =>
        {
            socket.Backlog = EffectiveListenBacklog;
        });
    }

    /// <summary>
    /// Npgsql pool defaults when the connection string omits them. Explicit keywords win.
    /// Sized for concurrent POS checkouts. Keep <paramref name="maxPoolSize"/> below PostgreSQL max_connections.
    /// Override with Database:MaxPoolSize, Database:MinPoolSize, and Database:ConnectionIdleLifetime.
    /// </summary>
    internal static string ApplyProductionNpgsqlPooling(
        string connectionString,
        int maxPoolSize = 200,
        int minPoolSize = 5,
        int connectionIdleLifetimeSeconds = 300)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Pooling = true
        };

        // Apply only when the operator did not set the key (keyword absent from the raw string).
        if (!ContainsConnectionKeyword(connectionString, "Minimum Pool Size")
            && !ContainsConnectionKeyword(connectionString, "MinPoolSize"))
            builder.MinPoolSize = minPoolSize;

        if (!ContainsConnectionKeyword(connectionString, "Maximum Pool Size")
            && !ContainsConnectionKeyword(connectionString, "MaxPoolSize"))
            builder.MaxPoolSize = maxPoolSize;

        if (!ContainsConnectionKeyword(connectionString, "Connection Lifetime")
            && !ContainsConnectionKeyword(connectionString, "ConnectionLifetime"))
            builder.ConnectionLifetime = 300;

        if (!ContainsConnectionKeyword(connectionString, "Connection Idle Lifetime")
            && !ContainsConnectionKeyword(connectionString, "ConnectionIdleLifetime"))
            builder.ConnectionIdleLifetime = connectionIdleLifetimeSeconds;

        return builder.ConnectionString;
    }

    private static bool ContainsConnectionKeyword(string connectionString, string keyword) =>
        connectionString.Contains(keyword + "=", StringComparison.OrdinalIgnoreCase)
        || connectionString.Contains(keyword + " =", StringComparison.OrdinalIgnoreCase);

    private static void ConfigureAppDbContextOptions(
        DbContextOptionsBuilder options,
        string connectionString,
        bool isDevelopment,
        DbQueryDurationInterceptor? dbQueryDurationInterceptor = null,
        DbConnectionMetricsInterceptor? dbConnectionMetricsInterceptor = null)
    {
        void AddDbMetricsInterceptors()
        {
            if (dbQueryDurationInterceptor is not null)
                options.AddInterceptors(dbQueryDurationInterceptor);
            if (dbConnectionMetricsInterceptor is not null)
                options.AddInterceptors(dbConnectionMetricsInterceptor);
        }

        var inMemoryDatabaseName = Environment.GetEnvironmentVariable(OpenApiExportMode.IntegrationTestInMemoryDatabaseEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(inMemoryDatabaseName))
        {
            options.UseInMemoryDatabase(inMemoryDatabaseName);
            options.ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));
            AddDbMetricsInterceptors();
            if (isDevelopment)
            {
                options.EnableSensitiveDataLogging();
                options.EnableDetailedErrors();
            }

            return;
        }

        options.UseNpgsql(connectionString);
        options.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
        options.AddInterceptors(NpgsqlTimestamptzUtcParameterInterceptor.Instance);
        AddDbMetricsInterceptors();
        if (isDevelopment)
        {
            options.EnableSensitiveDataLogging();
            options.EnableDetailedErrors();
        }
    }

    /// <summary>
    /// <see cref="WebApplication.CreateBuilder(string[])"/> already adds user secrets in Development, before
    /// environment variables and command-line arguments (so those win there). Staging local runs must opt in;
    /// Production must not.
    /// <para>
    /// Precedence caveat: in Staging the secrets are added AFTER <c>CreateBuilder</c> (see
    /// <see cref="CreateWebApplication"/>), so they become the last configuration source and override appsettings,
    /// environment variables and command-line arguments. That is the opposite of Development.
    /// </para>
    /// </summary>
    internal static bool ShouldAddUserSecretsAfterDefaultHostConfig(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return environment.IsStaging();
    }

    /// <summary>
    /// Production always uses <c>FiskalyTseKeyProvider</c>. Development always uses <c>SoftwareTseKeyProvider</c>,
    /// even when <c>Tse:UseFiskalyKeyProviderInStaging</c> is true. Staging uses software unless that flag is true.
    /// The flag is read once at startup, not per request.
    /// </summary>
    internal static bool ShouldUseFiskalyKeyProvider(IHostEnvironment env, IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(config);
        return env.IsProduction()
            || (env.IsStaging() && config.GetValue<bool>("Tse:UseFiskalyKeyProviderInStaging"));
    }

    public static WebApplication CreateWebApplication(string[] args)
    {
        WebApplicationBuilder builder;
        if (OpenApiExportMode.IsEnabled)
        {
            // Swashbuckle CLI runs as "dotnet exec" with the tool as entry assembly; MVC must use the API assembly for controller discovery.
            builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                Args = args,
                ApplicationName = typeof(SwaggerHostFactory).Assembly.GetName().Name,
            });
            builder.Configuration.AddInMemoryCollection(OpenApiExportConfiguration.BuildInMemoryDefaults());
        }
        else
        {
            builder = WebApplication.CreateBuilder(args);
            // CreateBuilder loads user secrets only when Environment is Development, and there they come BEFORE
            // environment variables and command-line arguments.
            // Local Staging (launchSettings) still needs ConnectionStrings / JWT from the same store.
            // AddUserSecrets appends a new source at the END of the configuration, so in Staging a user secret
            // overrides appsettings, environment variables AND command-line arguments (the opposite of
            // Development). On a machine that has a secrets file, an environment variable therefore cannot
            // redirect a Staging run, for example to another database.
            // Production keeps env-vars / vault; the secrets file is optional and absent on servers.
            if (ShouldAddUserSecretsAfterDefaultHostConfig(builder.Environment))
                builder.Configuration.AddUserSecrets(typeof(ApplicationHost).Assembly, optional: true);
        }

        var isDevelopment = builder.Environment.IsDevelopment();
        builder.UseRegkasseSentry();

        // Invariant number parsing so Range("0.01") and decimal binders work on de-AT hosts.
        // Do not set DefaultThreadCurrentUICulture — LanguageMiddleware still localizes messages (de/en/tr).
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

        // On Windows, EventLog provider can throw ObjectDisposedException during shutdown races
        // when background services still emit logs. Keep other providers active and mute EventLog.
        if (OperatingSystem.IsWindows())
        {
            builder.Logging.AddFilter<EventLogLoggerProvider>(null, LogLevel.None);
        }

        // Development-friendly single-line console; Production keeps FormatterName=json (Promtail/Loki).
        builder.Logging.AddConsoleFormatter<ReadableConsoleFormatter, ReadableConsoleFormatterOptions>();

        // Configuration Binding
        builder.Services.AddScoped<ICompanyProfileProvider, CompanyProfileProvider>();
        builder.Services.Configure<ProductMediaOptions>(builder.Configuration.GetSection(ProductMediaOptions.SectionName));
        builder.Services.Configure<WebsiteGeneratorOptions>(builder.Configuration.GetSection(WebsiteGeneratorOptions.SectionName));
        builder.Services.Configure<RateLimitingOptions>(builder.Configuration.GetSection(RateLimitingOptions.SectionName));
        builder.Services.AddApiRateLimiting();
        builder.Services.Configure<MonitoringOptions>(builder.Configuration.GetSection(MonitoringOptions.SectionName));
        builder.Services.Configure<CsrfOptions>(builder.Configuration.GetSection(CsrfOptions.SectionName));
        builder.Services.AddSingleton<IPostConfigureOptions<CsrfOptions>, ProductionCsrfPostConfigure>();
        HostEnvironmentNameGuard.ThrowIfUnknown(builder.Environment, OpenApiExportMode.IsEnabled);
        if (!OpenApiExportMode.IsEnabled
            && (builder.Environment.IsProduction() || builder.Environment.IsStaging()))
            ProductionRuntimeConfigurationGuard.ThrowIfUnsafe(builder.Environment, builder.Configuration);
        // CSRF double-submit tokens (cache-backed; IMemoryCache is singleton — Scoped service is fine).
        builder.Services.AddScoped<ICsrfTokenService, CsrfTokenService>();
        builder.Services.AddScoped<WebsiteGeneratorService>();
        builder.Services.AddScoped<IWebsiteGeneratorService>(sp => sp.GetRequiredService<WebsiteGeneratorService>());
        builder.Services.AddScoped<ITenantWebsiteGenerator, TenantWebsiteGenerator>();
        builder.Services.AddHttpClient(nameof(TenantWebsiteGenerator));
        builder.Services.AddScoped<ITenantCustomizationService, TenantCustomizationService>();
        builder.Services.AddScoped<AppGeneratorService>();
        builder.Services.AddScoped<IAppGeneratorService>(sp => sp.GetRequiredService<AppGeneratorService>());
        builder.Services.AddScoped<ITenantAppGenerator, TenantAppGenerator>();
        builder.Services.AddScoped<IPublicTenantCatalogService, PublicTenantCatalogService>();
        builder.Services.AddSingleton<DemoRequestRateLimiter>();
        builder.Services.AddScoped<IDemoRequestService, DemoRequestService>();
        builder.Services.AddScoped<ITenantWebsiteService, TenantWebsiteService>();
        builder.Services.AddScoped<ITenantDomainService, TenantDomainService>();
        builder.Services.AddSingleton<IDigitalServicePricingService, DigitalServicePricingService>();
        builder.Services.AddScoped<ITenantServiceStatusService, TenantServiceStatusService>();
        builder.Services.AddScoped<IDigitalServiceRequestService, DigitalServiceRequestService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Feedback.IAdminFeedbackService, KasseAPI_Final.Services.Feedback.AdminFeedbackService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Support.ISupportTicketNotificationService, KasseAPI_Final.Services.Support.SupportTicketNotificationService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Support.ISupportTicketService, KasseAPI_Final.Services.Support.SupportTicketService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.TenantSettings.ITenantSettingsService, KasseAPI_Final.Services.TenantSettings.TenantSettingsService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.TenantSettings.ITenantSettingsNotificationService, KasseAPI_Final.Services.TenantSettings.TenantSettingsNotificationService>();
        builder.Services.AddScoped<IVerticalProfileRegistry, VerticalProfileRegistry>();
        builder.Services.AddScoped<IVerticalProfileService, VerticalProfileService>();
        builder.Services.AddScoped<IEffectiveTableLayoutService, EffectiveTableLayoutService>();
        builder.Services.AddScoped<IVerticalProfileGuard, VerticalProfileGuard>();
        builder.Services.AddScoped<IVerticalProfileCatalogService, VerticalProfileCatalogService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Appointments.IAppointmentService, KasseAPI_Final.Services.Appointments.AppointmentService>();
        builder.Services.Configure<KasseAPI_Final.Services.Kitchen.KitchenListOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Services.Kitchen.KitchenListOptions.SectionName));
        builder.Services.AddScoped<KasseAPI_Final.Services.Kitchen.IKitchenOrderService, KasseAPI_Final.Services.Kitchen.KitchenOrderService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Kitchen.IKitchenOrderBroadcaster, KasseAPI_Final.Services.Kitchen.KitchenOrderBroadcaster>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Kitchen.IAdminKitchenService, KasseAPI_Final.Services.Kitchen.AdminKitchenService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Imei.IProductImeiService, KasseAPI_Final.Services.Imei.ProductImeiService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Products.IProductVariantService, KasseAPI_Final.Services.Products.ProductVariantService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Tickets.ITicketRedemptionService, KasseAPI_Final.Services.Tickets.TicketRedemptionService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Tickets.ITicketEventService, KasseAPI_Final.Services.Tickets.TicketEventService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Lodging.ILodgingService, KasseAPI_Final.Services.Lodging.LodgingService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Extensions.ITenantFeatureExtension, KasseAPI_Final.Services.Extensions.HairSalonCampaignExtension>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Extensions.ITenantFeatureExtension, KasseAPI_Final.Services.Extensions.PrescriptionRequiredExtension>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Extensions.ITenantFeatureExtension, KasseAPI_Final.Services.Extensions.VetPrescriptionExtension>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Extensions.ITenantFeatureExtension, KasseAPI_Final.Services.Extensions.MinibarAutoChargeExtension>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Extensions.ITenantFeatureExtension, KasseAPI_Final.Services.Extensions.BreakfastIncludedExtension>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Extensions.ITenantFeatureExtension, KasseAPI_Final.Services.Extensions.LateCheckoutFeeExtension>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Extensions.TenantExtensionRegistry>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Extensions.ITenantExtensionRegistry>(
            sp => sp.GetRequiredService<KasseAPI_Final.Services.Extensions.TenantExtensionRegistry>());
        builder.Services.AddScoped<KasseAPI_Final.Services.Extensions.ITenantExtensionAdminService>(
            sp => sp.GetRequiredService<KasseAPI_Final.Services.Extensions.TenantExtensionRegistry>());
        builder.Services.AddScoped<KasseAPI_Final.Services.RiskScoring.IRiskScoringService, KasseAPI_Final.Services.RiskScoring.RiskScoringService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.ActivityReports.IActivityAnomalyService, KasseAPI_Final.Services.ActivityReports.ActivityAnomalyService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.ActivityReports.IActivityReportService, KasseAPI_Final.Services.ActivityReports.ActivityReportService>();
        builder.Services.AddScoped<IImpactSimulationService, ImpactSimulationService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Maintenance.IMaintenanceNotificationService, KasseAPI_Final.Services.Maintenance.MaintenanceNotificationService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Maintenance.IMaintenanceModeService, KasseAPI_Final.Services.Maintenance.MaintenanceModeService>();
        builder.Services.AddSingleton<KasseAPI_Final.Services.Maintenance.MaintenanceOperationFilter>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Maintenance.MaintenanceNotificationScheduler>();

        builder.Services.AddScoped<ProductImageThumbnailService>();
        builder.Services.AddScoped<ICashRegisterSettingsService, CashRegisterSettingsService>();
        builder.Services.Configure<CashRegisterComplianceOptions>(
            builder.Configuration.GetSection(CashRegisterComplianceOptions.SectionName));
        builder.Services.Configure<TenantDeletionOptions>(
            builder.Configuration.GetSection(TenantDeletionOptions.SectionName));
        builder.Services.Configure<InventoryOptions>(builder.Configuration.GetSection(InventoryOptions.SectionName));
        builder.Services.Configure<TseOptions>(builder.Configuration.GetSection(TseOptions.SectionName));
        if (!OpenApiExportMode.IsEnabled)
        {
            builder.Services.AddSingleton<IValidateOptions<TseOptions>, TseProductionOptionsValidator>();
            builder.Services.AddOptions<TseOptions>().ValidateOnStart();

            builder.Services.Configure<KassenSicherheitOptions>(
                builder.Configuration.GetSection(KassenSicherheitOptions.SectionName));
            builder.Services.AddSingleton<IValidateOptions<KassenSicherheitOptions>, KassenSicherheitHostOptionsValidator>();
            builder.Services.AddOptions<KassenSicherheitOptions>().ValidateOnStart();
            builder.Services.Configure<MwstOptions>(
                builder.Configuration.GetSection(MwstOptions.SectionName));
            builder.Services.Configure<QrRechnungOptions>(
                builder.Configuration.GetSection(QrRechnungOptions.SectionName));
            builder.Services.Configure<PeppolOptions>(
                builder.Configuration.GetSection(PeppolOptions.SectionName));
            builder.Services.AddSingleton<IValidateOptions<PeppolOptions>, PeppolStorecoveOptionsValidator>();
            builder.Services.AddOptions<PeppolOptions>().ValidateOnStart();
            builder.Services.AddOptions<CountryFiscalLockOptions>()
                .Configure<IConfiguration>((opts, cfg) =>
                {
                    cfg.GetSection(KassenSicherheitOptions.SectionName).Bind(opts.KassenSicherheit);
                    cfg.GetSection(MwstOptions.SectionName).Bind(opts.Mwst);
                    cfg.GetSection(QrRechnungOptions.SectionName).Bind(opts.QrRechnung);
                });
            builder.Services.AddSingleton<IValidateOptions<CountryFiscalLockOptions>, CountryFiscalLockOptionsValidator>();
            builder.Services.AddOptions<CountryFiscalLockOptions>().ValidateOnStart();
        }

        builder.Services.Configure<RksvOptions>(builder.Configuration.GetSection(RksvOptions.SectionName));
        builder.Services.AddSingleton<IRksvRuntimeConfigService, RksvRuntimeConfigService>();
        builder.Services.AddScoped<IRksvEnvironmentService, RksvEnvironmentService>();
        builder.Services.Configure<FiskalyOptions>(builder.Configuration.GetSection(FiskalyOptions.SectionName));
        builder.Services.AddSingleton<IPostConfigureOptions<FiskalyOptions>, FiskalyOptionsFromTseProvidersPostConfigure>();
        if (!OpenApiExportMode.IsEnabled)
        {
            builder.Services.AddSingleton<IValidateOptions<FiskalyOptions>, FiskalyHostOptionsValidator>();
            builder.Services.AddOptions<FiskalyOptions>().ValidateOnStart();
        }
        builder.Services.AddScoped<FiskalyEnabledOverrideCache>();
        builder.Services.AddSingleton<FiskalyCredentialProtector>();
        builder.Services.AddScoped<IFiskalyTenantCredentialResolver, FiskalyTenantCredentialResolver>();
        builder.Services.AddScoped<IFiskalyCredentialAdminService, FiskalyCredentialAdminService>();
        builder.Services.AddScoped<IFiskalySettingsService, FiskalySettingsService>();
        builder.Services.AddScoped<IFiskalySetupService, FiskalySetupService>();
        builder.Services.AddScoped<IFiskalySignTestService, FiskalySignTestService>();
        builder.Services.AddScoped<IFiskalyReceiptService, FiskalyReceiptService>();
        builder.Services.AddScoped<FiskalyOperationHistoryWriteScope>();
        builder.Services.AddSingleton<IFiskalyOperationStatusBroadcaster, FiskalyOperationStatusBroadcaster>();
        builder.Services.AddScoped<IFiskalyOperationHistoryRecorder, FiskalyOperationHistoryRecorder>();
        builder.Services.AddScoped<IFiskalyOperationHistoryService, FiskalyOperationHistoryService>();
        builder.Services.AddScoped<IFiskalyStatisticsService, FiskalyStatisticsService>();
        builder.Services.AddScoped<IFiskalyErrorService, FiskalyErrorService>();
        builder.Services.AddScoped<IFiskalyBatchService, FiskalyBatchService>();
        builder.Services.AddOptions<AuthOptions>()
            .Bind(builder.Configuration.GetSection(AuthOptions.SectionName))
            .Validate<IHostEnvironment>(
                (opts, env) => env.IsDevelopment() || opts.RequireTenantMembershipForLogin,
                "Auth:RequireTenantMembershipForLogin must be true when ASPNETCORE_ENVIRONMENT is not Development.")
            .Validate<IHostEnvironment, IConfiguration>(
                (opts, env, config) =>
                    !env.IsProduction()
                    || opts.RequireTenantHostMatch
                    || config.GetValue<bool?>("Auth:AllowDisabledTenantHostMatch") == true,
                "Auth:RequireTenantHostMatch=false is not allowed in Production without an explicit override. Set Auth:AllowDisabledTenantHostMatch=true to acknowledge the loss of the 403 TENANT_HOST_MISMATCH guard. This disables host↔JWT tenant verification and enables tenant spoofing via forged JWTs.")
            .ValidateOnStart();
        builder.Services.Configure<AuthCookieOptions>(builder.Configuration.GetSection(AuthCookieOptions.SectionName));
        builder.Services.AddSingleton<IAuthCookieService, AuthCookieService>();
        builder.Services.Configure<SessionPolicyOptions>(builder.Configuration.GetSection(SessionPolicyOptions.SectionName));
        builder.Services.Configure<TemporaryPermissionsOptions>(
            builder.Configuration.GetSection(TemporaryPermissionsOptions.SectionName));
        builder.Services.Configure<TwoFactorAuthOptions>(builder.Configuration.GetSection(TwoFactorAuthOptions.SectionName));
        builder.Services.Configure<AccountLockoutOptions>(builder.Configuration.GetSection(AccountLockoutOptions.SectionName));
        builder.Services.AddSingleton<IAccountLockoutService, AccountLockoutService>();
        builder.Services.AddSingleton<KasseAPI_Final.Services.Token.ITokenBlacklistService, KasseAPI_Final.Services.Token.TokenBlacklistService>();
        builder.Services.AddSingleton<ITwoFactorChallengeService, TwoFactorChallengeService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.TwoFactor.ITwoFactorService, KasseAPI_Final.Services.TwoFactor.TwoFactorService>();
        builder.Services.Configure<AuditRetentionOptions>(builder.Configuration.GetSection(AuditRetentionOptions.SectionName));
        builder.Services.Configure<FinanzOnlineConnectivityOptions>(builder.Configuration.GetSection(FinanzOnlineConnectivityOptions.SectionName));
        builder.Services.Configure<FinanzOnlineSessionOptions>(builder.Configuration.GetSection(FinanzOnlineSessionOptions.SectionName));
        builder.Services.Configure<FinanzOnlineRegistrierkassenOptions>(builder.Configuration.GetSection(FinanzOnlineRegistrierkassenOptions.SectionName));
        builder.Services.Configure<FinanzOnlineTransmissionQueryOptions>(builder.Configuration.GetSection(FinanzOnlineTransmissionQueryOptions.SectionName));
        builder.Services.Configure<FinanzOnlineOutboxOptions>(builder.Configuration.GetSection(FinanzOnlineOutboxOptions.SectionName));
        // Singleton: process-wide overlay + hosted-service consumers. Both caches open an
        // IServiceScopeFactory scope before resolving the scoped IDbContextFactory.
        builder.Services.AddSingleton<FinanzOnlineOutboxEnabledOverrideCache>();
        builder.Services.AddScoped<IFinanzOnlineOutboxSettingsService, FinanzOnlineOutboxSettingsService>();
        builder.Services.AddSingleton<FinanzOnlineRuntimeOverrideCache>();
        builder.Services.AddSingleton<FinanzOnlineRuntimeOptionsAccessor>();
        builder.Services.AddScoped<IFinanzOnlineRuntimeSettingsService, FinanzOnlineRuntimeSettingsService>();
        builder.Services.Configure<FinanzOnlineCutoverGuardOptions>(builder.Configuration.GetSection(FinanzOnlineCutoverGuardOptions.SectionName));
        builder.Services.Configure<FinanzOnlineModeOptions>(builder.Configuration.GetSection(FinanzOnlineModeOptions.SectionName));
        builder.Services.Configure<FinanzOnlineDevTestOptions>(builder.Configuration.GetSection(FinanzOnlineDevTestOptions.SectionName));
        builder.Services.Configure<FinanzOnlineSimulationDeveloperOptions>(
            builder.Configuration.GetSection(FinanzOnlineSimulationDeveloperOptions.SectionName));
        builder.Services.Configure<FinanzOnlineSimulationOptions>(
            builder.Configuration.GetSection(FinanzOnlineSimulationOptions.SectionName));
        builder.Services.Configure<RksvFinanzOnlineSubmissionClientOptions>(
            builder.Configuration.GetSection(RksvFinanzOnlineSubmissionClientOptions.SectionName));
        if (!OpenApiExportMode.IsEnabled)
        {
            builder.Services.AddSingleton<IValidateOptions<RksvFinanzOnlineSubmissionClientOptions>, RksvFinanzOnlineSubmissionOptionsValidator>();
            builder.Services.AddOptions<RksvFinanzOnlineSubmissionClientOptions>().ValidateOnStart();
        }
        builder.Services.Configure<ElmahOptions>(builder.Configuration.GetSection(ElmahOptions.SectionName));
        builder.Services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>(
                DatabaseHealthCheck.Name,
                tags: new[] { DatabaseHealthCheck.ReadyTag, DatabaseHealthCheck.DepsTag })
            .AddCheck<TseCachedHealthCheck>(
                TseCachedHealthCheck.Name,
                tags: new[] { TseCachedHealthCheck.DepsTag })
            .AddCheck<FiskalyTseHealthCheck>(FiskalyTseHealthCheck.Name)
            .AddCheck<TseFiscalConfigHealthCheck>(
                TseFiscalConfigHealthCheck.Name,
                tags: new[] { DatabaseHealthCheck.ReadyTag })
            .AddCheck<NtpCachedHealthCheck>(
                NtpCachedHealthCheck.Name,
                tags: new[] { NtpCachedHealthCheck.DepsTag })
            .AddCheck<FinanzOnlineHealthCheck>(
                FinanzOnlineHealthCheck.Name,
                tags: new[] { DatabaseHealthCheck.ReadyTag })
            .AddCheck<RedisCacheHealthCheck>(
                RedisCacheHealthCheck.Name,
                failureStatus: HealthStatus.Degraded,
                tags: new[] { DatabaseHealthCheck.ReadyTag, DatabaseHealthCheck.DepsTag })
            .AddCheck<BackupHealthCheck>("backup")
            .AddCheck<ElmahHealthCheck>("elmah")
            .AddCheck<EfMigrationsHealthCheck>(
                EfMigrationsHealthCheck.Name,
                tags: new[] { EfMigrationsHealthCheck.MigrationsTag })
            .AddCheck<FiskalyTenantCredentialHealthCheck>(
                FiskalyTenantCredentialHealthCheck.Name,
                tags: new[] { DatabaseHealthCheck.ReadyTag });
        builder.Services.AddHealthChecks()
            .AddCheck<LicenseHealthCheck>(
                LicenseHealthCheck.Name,
                tags: new[] { DatabaseHealthCheck.ReadyTag });
        builder.Services.AddScoped<IElmahErrorQueryService, ElmahErrorQueryService>();
        builder.Services.AddScoped<ILogExportService, LogExportService>();

        builder.Services.Configure<NtpSettings>(builder.Configuration.GetSection(NtpSettings.SectionName));
        builder.Services.Configure<DeploymentOptions>(builder.Configuration.GetSection(DeploymentOptions.SectionName));
        builder.Services.PostConfigure<DeploymentOptions>(opts =>
        {
            // Prefer top-level RELEASE_STAGE when Deployment:ReleaseStage is empty.
            if (!string.IsNullOrWhiteSpace(opts.ReleaseStage))
                return;
            var fromEnv = Environment.GetEnvironmentVariable("RELEASE_STAGE");
            if (!string.IsNullOrWhiteSpace(fromEnv))
                opts.ReleaseStage = fromEnv.Trim();
        });
        builder.Services.Configure<FeatureFlagsOptions>(builder.Configuration.GetSection(FeatureFlagsOptions.SectionName));
        builder.Services.AddScoped<KasseAPI_Final.Services.FeatureFlags.IFeatureFlagService, KasseAPI_Final.Services.FeatureFlags.FeatureFlagService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.PosPin.IPosPinService, KasseAPI_Final.Services.PosPin.PosPinService>();
        // Country profiles / tax-type rates are immutable in-code seeds (no DB, no configuration) — safe as a singleton.
        builder.Services.AddSingleton<KasseAPI_Final.Services.Countries.ICountryProfileRegistry, KasseAPI_Final.Services.Countries.CountryProfileRegistry>();
        builder.Services.AddSingleton<KasseAPI_Final.Services.Countries.ICountryTaxTypeRegistry, KasseAPI_Final.Services.Countries.CountryTaxTypeRegistry>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.IChMwstEffectiveRates, KasseAPI_Final.Services.Countries.ChMwstEffectiveRates>();
        builder.Services.AddSingleton<KasseAPI_Final.Services.Countries.IOssVatRateRegistry, KasseAPI_Final.Services.Countries.OssVatRateRegistry>();
        builder.Services.AddSingleton<KasseAPI_Final.Services.Countries.Vat.IViesClient, KasseAPI_Final.Services.Countries.Vat.DisabledViesClient>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Vat.IVatIdValidator, KasseAPI_Final.Services.Countries.Vat.VatIdValidator>();
        // Country strategies (docs/COUNTRIES.md §3). Call sites resolve through ICountryStrategyContext.
        // Austria tax is a stateless adapter → singleton (parameterless ctor; do not inject scoped
        // IVatIdValidator into the singleton). DE/CH/EU tax read feature flags → scoped.
        // TaxStrategyResolver is scoped so it can consume scoped DE/CH/EU strategies. CountryStrategyContext
        // is already scoped (AppDbContext) — no captive-dependency clash.
        builder.Services.AddSingleton<KasseAPI_Final.Services.Countries.Strategies.ITaxStrategy>(
            _ => new KasseAPI_Final.Services.Countries.Strategies.Austria.AustriaTaxStrategy());
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.ITaxStrategy, KasseAPI_Final.Services.Countries.Strategies.Germany.GermanyTaxStrategy>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.ITaxStrategy, KasseAPI_Final.Services.Countries.Strategies.Switzerland.SwitzerlandTaxStrategy>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.ITaxStrategy, KasseAPI_Final.Services.Countries.Strategies.EuDefault.EuDefaultTaxStrategy>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.ITaxStrategyResolver, KasseAPI_Final.Services.Countries.Strategies.TaxStrategyResolver>();
        builder.Services.AddHttpClient<KasseAPI_Final.Services.Countries.KassenSicherheit.IKassenSicherheitHttpClient, KasseAPI_Final.Services.Countries.KassenSicherheit.FiskalyDeKassenSicherheitHttpClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(5);
        });
        if (builder.Environment.IsDevelopment())
        {
            builder.Services.AddScoped<KasseAPI_Final.Services.Countries.KassenSicherheit.IKassenSicherheitService, KasseAPI_Final.Services.Countries.KassenSicherheit.SoftKassenSicherheitService>();
        }
        else
        {
            builder.Services.AddScoped<KasseAPI_Final.Services.Countries.KassenSicherheit.IKassenSicherheitService, KasseAPI_Final.Services.Countries.KassenSicherheit.FiskalyDeKassenSicherheitService>();
        }
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.EInvoicing.IZugferdXmlBuilder, KasseAPI_Final.Services.Countries.EInvoicing.NotImplementedZugferdXmlBuilder>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.EInvoicing.IEn16931XmlBuilder, KasseAPI_Final.Services.Countries.EInvoicing.En16931UblXmlBuilder>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.EInvoicing.IEn16931InvoiceValidationService, KasseAPI_Final.Services.Countries.EInvoicing.En16931InvoiceValidationService>();
        builder.Services.AddSingleton<KasseAPI_Final.Services.Countries.EInvoicing.IPeppolSubmissionStore, KasseAPI_Final.Services.Countries.EInvoicing.InMemoryPeppolSubmissionStore>();
        builder.Services.AddSingleton<KasseAPI_Final.Services.Countries.EInvoicing.MockPeppolAccessPointClient>();
        builder.Services.AddHttpClient<KasseAPI_Final.Services.Countries.EInvoicing.HostedPeppolAccessPointClient>();
        builder.Services.AddHttpClient<KasseAPI_Final.Services.Countries.EInvoicing.StorecovePeppolAccessPointClient>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.EInvoicing.IPeppolAccessPointClient>(sp =>
            KasseAPI_Final.Services.Countries.EInvoicing.PeppolAccessPointClientFactory.Select(
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<KasseAPI_Final.Configuration.PeppolOptions>>().Value.Provider,
                sp.GetRequiredService<KasseAPI_Final.Services.Countries.EInvoicing.HostedPeppolAccessPointClient>(),
                sp.GetRequiredService<KasseAPI_Final.Services.Countries.EInvoicing.StorecovePeppolAccessPointClient>()));
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.EInvoicing.IPeppolSubmissionService, KasseAPI_Final.Services.Countries.EInvoicing.PeppolSubmissionService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.EInvoicing.IXrechnungXmlBuilder, KasseAPI_Final.Services.Countries.EInvoicing.NotImplementedXrechnungXmlBuilder>();
        builder.Services.AddSingleton<KasseAPI_Final.Services.Countries.QrRechnung.ChQrKnownGapCatalog>();
        builder.Services.AddSingleton<IBackupKnownGapsCatalog, BackupKnownGapsCatalog>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.QrRechnung.IChQrGapAcceptanceService, KasseAPI_Final.Services.Countries.QrRechnung.ChQrGapAcceptanceService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.QrRechnung.IQrRechnungBuilder, KasseAPI_Final.Services.Countries.QrRechnung.QrRechnungBuilder>();
        builder.Services.AddScoped<KasseAPI_Final.Fiscal.IFiscalSignatureRouter, KasseAPI_Final.Fiscal.FiscalSignatureRouter>();
        // Invoice strategies depend on scoped services (sequence reservation, receipts) → scoped.
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.IInvoiceStrategy, KasseAPI_Final.Services.Countries.Strategies.Austria.AustriaInvoiceStrategy>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.Germany.IDeReceiptSequenceService, KasseAPI_Final.Services.Countries.Strategies.Germany.DeReceiptSequenceService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.Switzerland.IChReceiptSequenceService, KasseAPI_Final.Services.Countries.Strategies.Switzerland.ChReceiptSequenceService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.EuDefault.IEuReceiptSequenceService, KasseAPI_Final.Services.Countries.Strategies.EuDefault.EuReceiptSequenceService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.IInvoiceStrategy, KasseAPI_Final.Services.Countries.Strategies.Germany.GermanyInvoiceStrategy>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.IInvoiceStrategy, KasseAPI_Final.Services.Countries.Strategies.Switzerland.SwitzerlandInvoiceStrategy>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.IInvoiceStrategy, KasseAPI_Final.Services.Countries.Strategies.EuDefault.EuDefaultInvoiceStrategy>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.Strategies.IInvoiceStrategyResolver, KasseAPI_Final.Services.Countries.Strategies.InvoiceStrategyResolver>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Countries.ICountryStrategyContext, KasseAPI_Final.Services.Countries.CountryStrategyContext>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Deployment.IDeploymentStatusService, KasseAPI_Final.Services.Deployment.DeploymentStatusService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Deployment.IDeploymentRollbackService, KasseAPI_Final.Services.Deployment.DeploymentRollbackService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Deployment.ITenantDeploymentService, KasseAPI_Final.Services.Deployment.TenantDeploymentService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Deployment.IDeploymentAuditService, KasseAPI_Final.Services.Deployment.DeploymentAuditService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Deployment.IDeploymentComplianceService, KasseAPI_Final.Services.Deployment.DeploymentComplianceService>();
        builder.Services.Configure<GoLiveOptions>(builder.Configuration.GetSection(GoLiveOptions.SectionName));
        builder.Services.AddSingleton<KasseAPI_Final.Services.Deployment.IGoLiveStatusStore, KasseAPI_Final.Services.Deployment.GoLiveStatusStore>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Deployment.IGoLiveCheckService, KasseAPI_Final.Services.Deployment.GoLiveCheckService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Deployment.CanaryTenantMonitorHostedService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Countries.EInvoicing.PeppolAckPollingService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Database.IMigrationStatusService, KasseAPI_Final.Services.Database.MigrationStatusService>();
        builder.Services.AddHttpClient("deployment-rollback");
        builder.Services.Configure<DevelopmentOptions>(builder.Configuration.GetSection(DevelopmentOptions.SectionName));
        builder.Services.Configure<OfflineVoucherEncryptionOptions>(
            builder.Configuration.GetSection(OfflineVoucherEncryptionOptions.SectionName));
        builder.Services.Configure<LicenseOptions>(builder.Configuration.GetSection(LicenseOptions.SectionName));
        builder.Services.Configure<TrialOptions>(builder.Configuration.GetSection(TrialOptions.SectionName));
        builder.Services.Configure<BillingOptions>(builder.Configuration.GetSection(BillingOptions.SectionName));
        builder.Services.Configure<LicenseSettingsOptions>(builder.Configuration.GetSection(LicenseSettingsOptions.SectionName));
        builder.Services.AddSingleton<IPostConfigureOptions<LicenseOptions>, LicenseOptionsFromFilesPostConfigure>();

        if (isDevelopment)
        {
            builder.Services.Configure<LicenseOptions>(options => options.Enabled = false);
            builder.Services.Configure<TseOptions>(options =>
            {
                options.OfflineModeEnabled = true;
#pragma warning disable CS0618
                options.MaxOfflineTransactionsPerCashRegister = LicenseEnforcementPolicy.MaxOfflineTransactionsUnlimited;
#pragma warning restore CS0618
            });
        }
        builder.Services.Configure<AppUpdateOptions>(builder.Configuration.GetSection(AppUpdateOptions.SectionName));
        builder.Services.Configure<EmailSmtpOptions>(builder.Configuration.GetSection(EmailSmtpOptions.SectionName));
        builder.Services.Configure<EmailDevCaptureOptions>(builder.Configuration.GetSection(EmailDevCaptureOptions.SectionName));
        builder.Services.AddSingleton<DevEmailOutboxWriter>();
        builder.Services.AddActivityServices(builder.Configuration);
        builder.Services.AddHttpClient("LicenseRemote", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        builder.Services.AddSingleton<ILicenseStorageService, LicenseStorageService>();
        builder.Services.AddLicenseServices(builder.Environment);
        builder.Services.AddScoped<DeploymentLicenseValidator>();
        // Scoped: holds AppDbContext per request for the issuance audit row.
        builder.Services.AddScoped<ILicenseSyncService, LicenseSyncService>();
        builder.Services.AddScoped<ILicenseIssuanceService, LicenseIssuanceService>();
        builder.Services.AddHostedService<LicenseComplianceHostedService>();
        builder.Services.AddSingleton<ILicenseReminderNotificationStore, LicenseReminderNotificationStore>();
        builder.Services.AddSingleton<ILicenseReminderEmailSender, LicenseReminderEmailSender>();
        builder.Services.AddScoped<ILicenseReminderService, LicenseReminderService>();
        builder.Services.AddScoped<ILicenseAuditQueryService, LicenseAuditQueryService>();
        builder.Services.AddScoped<ILicenseRenewalFunnelService, LicenseRenewalFunnelService>();
        builder.Services.AddHostedService<LicenseReminderHostedService>();
        builder.Services.Configure<LicenseReportEmailOptions>(builder.Configuration.GetSection(LicenseReportEmailOptions.SectionName));
        builder.Services.Configure<BackupDrillReportOptions>(builder.Configuration.GetSection(BackupDrillReportOptions.SectionName));
        builder.Services.AddScoped<ILicenseExportReportService, LicenseExportReportService>();
        builder.Services.AddScoped<ILicenseExportService, LicenseExportService>();
        builder.Services.AddHostedService<LicenseScheduledReportsHostedService>();
        builder.Services.AddSingleton<INtpTimeSyncStatus, NtpTimeSyncStatus>();
        // Singleton + IDisposable: 30s timer refresh + immediate refresh on update (see DevelopmentModeService.CacheTtl).
        builder.Services.AddSingleton<IDevelopmentModeService, DevelopmentModeService>();
        // INtpEffectiveSettingsProvider: PaymentService fiscal NTP guard, SystemController, NtpTimeSyncService (when hosted).
        builder.Services.AddScoped<INtpEffectiveSettingsProvider, NtpEffectiveSettingsProvider>();
        builder.Services.AddScoped<NtpSynchronizationCoordinator>();
        builder.Services.AddScoped<INtpSynchronizationCoordinator>(sp => sp.GetRequiredService<NtpSynchronizationCoordinator>());
        builder.Services.AddSingleton<FinanzOnlineDeveloperSimulationEngine>();
        if (!OpenApiExportMode.IsEnabled)
        {
            builder.Services.AddSingleton<IValidateOptions<BackupOptions>, BackupOptionsValidator>();
            builder.Services.AddOptions<BackupOptions>()
                .Bind(builder.Configuration.GetSection(BackupOptions.SectionName))
                .ValidateOnStart();

            builder.Services.AddSingleton<IValidateOptions<RestoreVerificationOptions>, RestoreVerificationOptionsValidator>();
            builder.Services.AddOptions<RestoreVerificationOptions>()
                .Bind(builder.Configuration.GetSection(RestoreVerificationOptions.SectionName))
                .ValidateOnStart();

            builder.Services.AddOptions<BackupReVerificationOptions>()
                .Bind(builder.Configuration.GetSection(BackupReVerificationOptions.SectionName));
            builder.Services.AddOptions<BackupKnownGapsAcceptanceOptions>()
                .Bind(builder.Configuration.GetSection(BackupKnownGapsAcceptanceOptions.SectionName));
        }
        else
        {
            builder.Services.AddOptions<BackupOptions>()
                .Bind(builder.Configuration.GetSection(BackupOptions.SectionName));
            builder.Services.AddOptions<RestoreVerificationOptions>()
                .Bind(builder.Configuration.GetSection(RestoreVerificationOptions.SectionName));
            builder.Services.AddOptions<BackupReVerificationOptions>()
                .Bind(builder.Configuration.GetSection(BackupReVerificationOptions.SectionName));
            builder.Services.AddOptions<BackupKnownGapsAcceptanceOptions>()
                .Bind(builder.Configuration.GetSection(BackupKnownGapsAcceptanceOptions.SectionName));
        }

        // Limits apply in every environment. Development also pins one listen address.
        // Local lab has no nginx or IIS in front of this process (launch profile "Project" is Kestrel).
        ConfigureListenBacklog(builder.WebHost);
        builder.WebHost.ConfigureKestrel(serverOptions =>
        {
            ConfigureKestrelLimits(serverOptions);
            if (isDevelopment && !OpenApiExportMode.IsEnabled)
            {
                var devListenPort = GetDevelopmentHttpListenPort(builder.Configuration);
                // Single listen: LAN and loopback share one port (from Urls / default 5184).
                serverOptions.ListenAnyIP(devListenPort);
                Console.WriteLine($"Development host binding: 0.0.0.0:{devListenPort} (includes localhost and LAN; set Urls in appsettings.Development.json to change)");
            }
        });

        // Entity Framework ve PostgreSQL baÄŸlantÄ±sÄ±
        var defaultConnection = builder.Configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(defaultConnection))
        {
            if (!OpenApiExportMode.IsEnabled)
            {
                throw new InvalidOperationException(
                    $"ConnectionStrings:DefaultConnection is not configured (environment: {builder.Environment.EnvironmentName}). " +
                    "Set ConnectionStrings__DefaultConnection, appsettings.{Environment}.json, or user secrets " +
                    "(loaded in Development by default and in Staging by ApplicationHost). See backend/CONFIGURATION.md.");
            }

            throw new InvalidOperationException(
                "OpenAPI export: DefaultConnection missing â€” OpenApiExportConfiguration should supply in-memory defaults.");
        }

        // Explicit connection-string keywords win. Missing keys use Database:* (default max 200).
        var maxPoolSize = builder.Configuration.GetValue("Database:MaxPoolSize", 200);
        var minPoolSize = builder.Configuration.GetValue("Database:MinPoolSize", 5);
        var connectionIdleLifetime = builder.Configuration.GetValue("Database:ConnectionIdleLifetime", 300);
        defaultConnection = ApplyProductionNpgsqlPooling(
            defaultConnection,
            maxPoolSize,
            minPoolSize,
            connectionIdleLifetime);

        // AppDbContext depends on scoped ICurrentTenantAccessor. Keep context + options + factory
        // all Scoped so bootstrap (CreateScope) and request paths can resolve them; a Singleton
        // factory cannot resolve ICurrentTenantAccessor from the root provider (HTTP 500).
        builder.Services.AddDbContext<AppDbContext>((sp, options) =>
            ConfigureAppDbContextOptions(
                options,
                defaultConnection,
                isDevelopment,
                sp.GetRequiredService<DbQueryDurationInterceptor>(),
                sp.GetRequiredService<DbConnectionMetricsInterceptor>()),
            ServiceLifetime.Scoped,
            ServiceLifetime.Scoped);

        builder.Services.AddDbContextFactory<AppDbContext>((sp, options) =>
            ConfigureAppDbContextOptions(
                options,
                defaultConnection,
                isDevelopment,
                sp.GetRequiredService<DbQueryDurationInterceptor>(),
                sp.GetRequiredService<DbConnectionMetricsInterceptor>()),
            ServiceLifetime.Scoped);

        if (!isDevelopment && !OpenApiExportMode.IsEnabled)
        {
            var elmahOptions = builder.Configuration.GetSection(ElmahOptions.SectionName).Get<ElmahOptions>() ?? new ElmahOptions();
            var elmahApplicationName = string.IsNullOrWhiteSpace(elmahOptions.ApplicationName)
                ? "Regkasse"
                : elmahOptions.ApplicationName.Trim();

            builder.Services.AddElmah<PgsqlErrorLog>(options =>
            {
                options.ConnectionString = defaultConnection;
                options.ApplicationName = elmahApplicationName;
                options.OnPermissionCheck = context =>
                    context.User.Identity?.IsAuthenticated == true
                    && context.User.HasPermissionClaim(AppPermissions.SystemCritical);
            });
            builder.Services.AddHostedService<ElmahRetentionHostedService>();
        }

        builder.Services.AddDataProtection();

        // Identity servisleri
        builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
        {
            // Åžifre gereksinimleri (enforced by RegkassePasswordValidator; options remain the source of truth)
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = true;
            options.Password.RequiredLength = 8;

            // KullanÄ±cÄ± gereksinimleri
            options.User.RequireUniqueEmail = true;
            options.SignIn.RequireConfirmedEmail = false;
        })
        .AddEntityFrameworkStores<AppDbContext>()
        .AddDefaultTokenProviders()
        .AddPasswordValidator<KasseAPI_Final.Validators.RegkassePasswordValidator<ApplicationUser>>();

        // Replace default Identity PasswordValidator so rules are not evaluated twice.
        ReplaceDefaultPasswordValidator(builder.Services);

        // JWT Authentication
        var secretKey = RequireMandatoryNonEmpty(builder.Configuration, "JwtSettings:SecretKey", minLength: 32);
        var jwtIssuer = RequireMandatoryNonEmpty(builder.Configuration, "JwtSettings:Issuer");
        var jwtAudience = RequireMandatoryNonEmpty(builder.Configuration, "JwtSettings:Audience");
        var key = Encoding.UTF8.GetBytes(secretKey);

        builder.Services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            // Keep JWT short claim names (e.g. "role") on the principal; must match TokenClaimsService + RoleClaimType below.
            options.MapInboundClaims = false;
            options.RequireHttpsMetadata = !isDevelopment;
            options.SaveToken = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(key),
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,
                ValidateAudience = true,
                ValidAudience = jwtAudience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ValidateTokenReplay = false,
                // JWT payload uses short claim name "role"; [Authorize(Roles="...")] / User.IsInRole() require this mapping
                RoleClaimType = "role"
            };

            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    // Query-string JWTs are rejected (access_token leaks via logs, Referer, and proxies).
                    // Prefer Authorization: Bearer when present (POS / explicit header).
                    // Browser FA sends HttpOnly rk_admin_access_token via withCredentials.
                    // POS web may send rk_pos_access_token; X-App-Context / Origin picks the right cookie.
                    if (string.IsNullOrEmpty(context.Token))
                    {
                        var authorization = context.Request.Headers.Authorization.ToString();
                        if (string.IsNullOrEmpty(authorization)
                            || !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                        {
                            var cookieAuth = context.HttpContext.RequestServices
                                .GetService<IAuthCookieService>();
                            var cookieToken = cookieAuth?.ReadAccessToken(context.HttpContext.Request);
                            if (!string.IsNullOrEmpty(cookieToken))
                                context.Token = cookieToken;
                        }
                    }

                    return Task.CompletedTask;
                },
                OnTokenValidated = async context =>
                {
                    var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
                    var correlationId = context.HttpContext.Items[CorrelationIdMiddleware.CorrelationIdItemKey] as string;
                    var userId = context.Principal?.GetActorUserId();

                    if (!string.IsNullOrWhiteSpace(userId))
                    {
                        var sidRaw = context.Principal?.FindFirst("sid")?.Value;
                        Guid? sessionId = Guid.TryParse(sidRaw, out var parsedSid) ? parsedSid : null;
                        var stamp = context.Principal?.FindFirst(TokenClaimsService.SecurityStampClaimType)?.Value;
                        var sessionManagement = context.HttpContext.RequestServices
                            .GetRequiredService<ISessionManagementService>();
                        var isValid = await sessionManagement
                            .IsSessionValidAsync(userId, sessionId, stamp, context.HttpContext.RequestAborted)
                            .ConfigureAwait(false);
                        if (!isValid)
                        {
                            context.Fail("Session invalidated");
                            return;
                        }
                    }
                    var email = context.Principal?.GetActorEmail() ?? "-";
                    var tenantClaim = context.Principal?.FindFirst(ScopeCheckService.TenantIdClaim)?.Value;
                    var tenantShort = string.IsNullOrWhiteSpace(tenantClaim)
                        ? "-"
                        : LogIdFormatting.ShortId(tenantClaim);
                    // Success path is Debug — every authenticated request hit this; failures stay Warning.
                    logger.LogDebug(
                        "[Auth] JWT validated - User: {User}, TenantId: {TenantId}, UserId: {UserId}, Correlation: {CorrelationId}",
                        email,
                        tenantShort,
                        string.IsNullOrWhiteSpace(userId) ? "-" : LogIdFormatting.ShortId(userId),
                        string.IsNullOrWhiteSpace(correlationId) ? "-" : LogIdFormatting.ShortId(correlationId));
                },
                OnAuthenticationFailed = context =>
                {
                    var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
                    logger.LogWarning(
                        "JWT authentication failed: {ExceptionType}, message={Message}",
                        context.Exception.GetType().Name,
                        context.Exception.Message);
                    return Task.CompletedTask;
                },
                OnChallenge = context =>
                {
                    if (context.Response.HasStarted)
                        return Task.CompletedTask;
                    context.HandleResponse();
                    context.Response.StatusCode = 401;
                    context.Response.ContentType = "application/json";
                    var message = context.AuthenticateFailure?.Message ?? "Token missing or invalid. Please sign in again.";
                    var body = System.Text.Json.JsonSerializer.Serialize(new { message, code = "UNAUTHORIZED" });
                    return context.Response.WriteAsync(body);
                },
                OnForbidden = context =>
                {
                    var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
                    var correlationId = context.HttpContext.Items[CorrelationIdMiddleware.CorrelationIdItemKey] as string;
                    var userId = context.HttpContext.User.GetActorUserId() ?? "unknown";
                    logger.LogWarning(
                        "403 Forbidden (auth handler): correlationId={CorrelationId}, userId={UserId}, path={Path}",
                        correlationId, userId, context.HttpContext.Request.Path);
                    return Task.CompletedTask;
                }
            };
        });

        // Authorization: role-based policies (e.g. PosSales) and permission-based policies. Use AddAppAuthorization() (AuthorizationExtensions).
        // New endpoints prefer [HasPermission(AppPermissions.X)].
        // Admin/SuperAdmin permission set in RolePermissionMatrix.
        builder.Services.AddAppAuthorization();

        builder.Services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        builder.Services.AddScoped<IUserSessionInvalidation>(sp => (RefreshTokenService)sp.GetRequiredService<IRefreshTokenService>());
        builder.Services.AddScoped<IRolePermissionResolver, RolePermissionResolver>();
        builder.Services.AddScoped<IEffectivePermissionResolver, EffectivePermissionResolver>();
        builder.Services.AddScoped<IUserPermissionOverrideService, UserPermissionOverrideService>();
        builder.Services.AddScoped<IPermissionRequestService, PermissionRequestService>();
        builder.Services.AddScoped<IPermissionPackageService, PermissionPackageService>();
        builder.Services.AddScoped<IRolePermissionSimulateService, RolePermissionSimulateService>();
        builder.Services.AddScoped<IPermissionConfigBackupService, PermissionConfigBackupService>();
        builder.Services.AddScoped<IPermissionAnalyticsService, PermissionAnalyticsService>();
        builder.Services.AddScoped<IUserRoleChangeService, UserRoleChangeService>();
        builder.Services.AddScoped<IPermissionService, PermissionService>();
        builder.Services.AddScoped<IRoleManagementService, RoleManagementService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Hosted.TemporaryPermissionExpiryHostedService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Hosted.PermissionAnalyticsSnapshotHostedService>();
        // Warning-only startup check: active AT tenants without Fiskaly credentials (never fatal; skipped in Development).
        builder.Services.AddHostedService<KasseAPI_Final.Tse.Fiskaly.FiskalyTenantCredentialStartupCheck>();
        builder.Services.AddScoped<ITokenClaimsService, TokenClaimsService>();
        builder.Services.AddScoped<IJwtAccessTokenIssuer, JwtAccessTokenIssuer>();
        builder.Services.AddScoped<ITenantHardDeletePolicy, TenantHardDeletePolicy>();
        builder.Services.AddScoped<ITenantDeletionService, TenantDeletionService>();
        builder.Services.AddScoped<ILicenseLifecycleResolver, LicenseLifecycleResolver>();
        builder.Services.Configure<KasseAPI_Final.Configuration.DataExportOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.DataExportOptions.SectionName));
        builder.Services.AddScoped<IDataExportService, DataExportService>();
        builder.Services.AddScoped<ITenantDataDeletionRequestService, TenantDataDeletionRequestService>();
        builder.Services.AddScoped<IDataDeletionNotificationSender, DataDeletionNotificationSender>();
        builder.Services.AddScoped<IDataDeletionService, DataDeletionService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.AccountClosure.IAccountClosureService, KasseAPI_Final.Services.AccountClosure.AccountClosureService>();
        builder.Services.AddSingleton<KasseAPI_Final.Services.DataRights.IDataRightsArtifactStore, KasseAPI_Final.Services.DataRights.DataRightsArtifactStore>();
        builder.Services.AddScoped<KasseAPI_Final.Services.DataRights.ICustomerDataRightsService, KasseAPI_Final.Services.DataRights.CustomerDataRightsService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.DataAccess.IDataAccessNotificationService, KasseAPI_Final.Services.DataAccess.DataAccessNotificationService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.DataAccess.IDataAccessService, KasseAPI_Final.Services.DataAccess.DataAccessService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.DataRights.DataRightsExportProcessorService>();
        builder.Services.AddScoped<IRksvDataRetentionService, RksvDataRetentionService>();
        builder.Services.AddScoped<ITenantDataManagementOverviewService, TenantDataManagementOverviewService>();
        builder.Services.Configure<KasseAPI_Final.Configuration.RksvDataCleanupOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.RksvDataCleanupOptions.SectionName));
        builder.Services.AddScoped<IRksvDataCleanupService, RksvDataCleanupService>();
        builder.Services.AddHostedService<RksvDataCleanupHostedService>();
        builder.Services.AddScoped<ITenantService, TenantService>();
        builder.Services.AddScoped<IAdminTenantService, AdminTenantService>();
        builder.Services.AddScoped<ITenantOnboardingSetupService, TenantOnboardingSetupService>();
        builder.Services.AddScoped<KasseAPI_Final.Data.Seed.ITenantDemoSeeder, KasseAPI_Final.Data.Seed.TenantDemoSeeder>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Limits.ITenantLimitCacheService, KasseAPI_Final.Services.Limits.TenantLimitCacheService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Limits.ITenantLimitService, KasseAPI_Final.Services.Limits.TenantLimitService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Limits.ITenantLimitGuard, KasseAPI_Final.Services.Limits.TenantLimitGuard>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Limits.ITenantLimitDashboardService, KasseAPI_Final.Services.Limits.TenantLimitDashboardService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Limits.ITenantLimitAlertService, KasseAPI_Final.Services.Limits.TenantLimitAlertService>();
        builder.Services.AddScoped<IAdminTenantCsvExportService, AdminTenantCsvExportService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Analytics.ICustomerAnalyticsService, KasseAPI_Final.Services.Analytics.CustomerAnalyticsService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Analytics.ITseUsageAnalyticsService, KasseAPI_Final.Services.Analytics.TseUsageAnalyticsService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Analytics.IPaymentVolumeAnalyticsService, KasseAPI_Final.Services.Analytics.PaymentVolumeAnalyticsService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Email.IEmailService, KasseAPI_Final.Services.Email.EmailService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Communication.IBulkEmailService, KasseAPI_Final.Services.Communication.BulkEmailService>();
        builder.Services.AddSingleton<KasseAPI_Final.Services.Communication.IBulkEmailRateLimiter, KasseAPI_Final.Services.Communication.BulkEmailRateLimiter>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Email.ISubscriptionInvoiceEmailService, KasseAPI_Final.Services.Email.SubscriptionInvoiceEmailService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Billing.ISubscriptionInvoiceService, KasseAPI_Final.Services.Billing.SubscriptionInvoiceService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Onboarding.ITenantOnboardingChecklistService, KasseAPI_Final.Services.Onboarding.TenantOnboardingChecklistService>();
        builder.Services.AddHostedService<SubscriptionInvoiceHostedService>();
        builder.Services.AddHostedService<TenantLifecycleArchiveHostedService>();
        builder.Services.AddScoped<IAuthService, AuthService>();
        builder.Services.AddScoped<IAdminTenantLicenseKeyService, AdminTenantLicenseKeyService>();
        builder.Services.AddScoped<IAdminTenantLicenseService, AdminTenantLicenseService>();
        builder.Services.AddSingleton<ITenantLicenseExtensionRateLimiter, TenantLicenseExtensionRateLimiter>();

        // Billing services (scoped — injected AppDbContext is request-scoped; do not use Singleton)
        builder.Services.AddScoped<ILicenseStatusCache, LicenseStatusCache>();
        builder.Services.AddScoped<ILicenseCacheService, LicenseCacheService>();
        builder.Services.AddScoped<IBillingService, BillingService>();
        builder.Services.AddScoped<ITenantInvoiceService, TenantInvoiceService>();
        builder.Services.AddScoped<ISubscriptionService, SubscriptionService>();
        builder.Services.AddScoped<IBillingTenantLicenseService, BillingTenantLicenseService>();
        builder.Services.AddScoped<IBillingAuditService, BillingAuditService>();
        builder.Services.AddScoped<IReminderService, ReminderService>();
        builder.Services.AddScoped<IBillingBackupService, BillingBackupService>();
        // License invoice PDF (QuestPDF â€” no Chrome/Chromium dependency)
        builder.Services.AddScoped<IInvoicePdfGenerator, InvoicePdfGenerator>();
        // No additional registration needed for QuestPDF
        builder.Services.AddScoped<ILicenseKeyGenerator, LicenseKeyGenerator>();
        builder.Services.AddScoped<IInvoiceNumberGenerator, InvoiceNumberGenerator>();
        builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
        builder.Services.AddScoped<IBillingReminderService>(sp => (IBillingReminderService)sp.GetRequiredService<IReminderService>());
        builder.Services.Configure<BillingBackupConfig>(builder.Configuration.GetSection("BillingBackup"));
        builder.Services.AddHostedService<BillingReminderHostedService>();
        builder.Services.AddHostedService<BillingBackupHostedService>();
        builder.Services.AddScoped<ILicenseRenewalService, LicenseRenewalService>();
        builder.Services.AddScoped<ILicenseTestService, LicenseTestService>();
        builder.Services.AddScoped<IQuickUserGeneratorService, QuickUserGeneratorService>();
        builder.Services.AddScoped<ITenantUserService, TenantUserService>();
        builder.Services.AddSingleton<IBulkUserImportResultStore, BulkUserImportResultStore>();
        builder.Services.AddSingleton<IBulkUserImportJobManager, BulkUserImportJobManager>();
        builder.Services.AddSingleton<IDemoProductImportJobManager, DemoProductImportJobManager>();
        builder.Services.AddSignalR();
        builder.Services.AddScoped<IBulkUserImportService, BulkUserImportService>();
        builder.Services.AddScoped<IDemoProductImportImageService, DemoProductImportImageService>();
        builder.Services.AddScoped<IDemoProductImportService, DemoProductImportService>();
        builder.Services.AddScoped<ICategoryDemoResetService, CategoryDemoResetService>();
        builder.Services.AddScoped<ITenantProvisioningService, TenantProvisioningService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Trial.ITrialConversionService, KasseAPI_Final.Services.Trial.TrialConversionService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Trial.ITrialLimitGuard, KasseAPI_Final.Services.Trial.TrialLimitGuard>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Trial.ITrialService, KasseAPI_Final.Services.Trial.TrialService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Trial.TrialReminderHostedService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Trial.TrialCleanupHostedService>();
        builder.Services.AddScoped<ITseProvisioningService, TseProvisioningService>();
        builder.Services.AddScoped<TseBackupService>();
        builder.Services.AddScoped<ITseBackupService>(sp => sp.GetRequiredService<TseBackupService>());
        builder.Services.AddScoped<ITseFullBackupService>(sp => sp.GetRequiredService<TseBackupService>());
        builder.Services.AddScoped<ITseDeviceHealthCheckService, TseDeviceHealthCheckService>();
        builder.Services.AddSingleton<ITseSimulatorStateStore, TseSimulatorStateStore>();
        builder.Services.AddScoped<ITseSimulatorService, TseSimulatorService>();
        builder.Services.AddScoped<ITseDeveloperToolsService, TseDeveloperToolsService>();
        builder.Services.AddScoped<ITseHealthTrendService, TseHealthTrendService>();
        builder.Services.AddScoped<ITsePerformanceService, TsePerformanceService>();
        builder.Services.AddScoped<ITseCostOptimizationService, TseCostOptimizationService>();
        builder.Services.AddScoped<ITsePredictiveAnalyticsService, TsePredictiveAnalyticsService>();
        builder.Services.AddScoped<ITseResourcePoolService, TseResourcePoolService>();
        builder.Services.AddScoped<ITseIncidentService, TseIncidentService>();
        builder.Services.AddScoped<ITseSlaMonitorService, TseSlaMonitorService>();
        builder.Services.AddScoped<ITseCapacityPlanningService, TseCapacityPlanningService>();
        builder.Services.AddScoped<ITseAutoScalingService, TseAutoScalingService>();
        builder.Services.AddScoped<ITseAutoHealingService, TseAutoHealingService>();
        builder.Services.AddScoped<ITseKnowledgeBaseService, TseKnowledgeBaseService>();
        builder.Services.AddSingleton<ITseGatewayMetricsStore, TseGatewayMetricsStore>();
        builder.Services.AddScoped<ITseApiGatewayService, TseApiGatewayService>();
        builder.Services.AddScoped<ITseAnomalyDetectionService, TseAnomalyDetectionService>();
        builder.Services.AddScoped<ITseReportingService, TseReportingService>();
        builder.Services.AddScoped<ITseUserAnalyticsService, TseUserAnalyticsService>();
        builder.Services.AddScoped<ITseRecommendationService, TseRecommendationService>();
        builder.Services.AddScoped<ITseUpdateService, TseUpdateService>();
        builder.Services.AddScoped<ITseSustainabilityService, TseSustainabilityService>();
        builder.Services.AddScoped<ITseWebhookService, TseWebhookService>();
        builder.Services.AddScoped<ITseBlockchainService, TseBlockchainService>();
        builder.Services.AddSingleton<ITseTrainingConsoleStore, TseTrainingConsoleStore>();
        builder.Services.AddScoped<ITseTrainingService, TseTrainingService>();
        builder.Services.AddHttpClient(TseWebhookService.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        builder.Services.AddScoped<ITenantTsePortalService, TenantTsePortalService>();
        builder.Services.AddScoped<ITseDisasterRecoveryService, TseDisasterRecoveryService>();
        builder.Services.AddScoped<ITseLogAggregationService, TseLogAggregationService>();
        builder.Services.AddScoped<ITseMetricsService, TseMetricsService>();
        builder.Services.AddScoped<ITseHealthCheckService, TseFleetHealthCheckService>();
        builder.Services.AddScoped<ITseComplianceReportService, TseComplianceReportService>();
        builder.Services.AddScoped<ITseCertificateService, TseCertificateService>();
        builder.Services.AddScoped<ITseFailoverNotificationService, TseFailoverNotificationService>();
        builder.Services.AddScoped<ITseFailoverService, TseFailoverService>();
        builder.Services.AddScoped<IIndustryTemplateStarterSeeder, IndustryTemplateStarterSeeder>();
        builder.Services.AddScoped<ITenantOnboardingService, TenantOnboardingService>();
        builder.Services.AddScoped<IWelcomeEmailService, WelcomeEmailService>();
        builder.Services.AddScoped<IOnlineOrderCustomerEmailService, OnlineOrderCustomerEmailService>();
        builder.Services.AddScoped<IUsernameChangeEmailService, UsernameChangeEmailService>();
        builder.Services.AddScoped<ForgotUsernameEmailService>();
        builder.Services.AddScoped<ForgotPasswordEmailService>();
        if (builder.Environment.IsDevelopment())
        {
            builder.Services.AddScoped<IForgotUsernameEmailService, DevCapturingForgotUsernameEmailService>();
            builder.Services.AddScoped<IForgotPasswordEmailService, DevCapturingForgotPasswordEmailService>();
        }
        else
        {
            builder.Services.AddScoped<IForgotUsernameEmailService, ForgotUsernameEmailService>();
            builder.Services.AddScoped<IForgotPasswordEmailService, ForgotPasswordEmailService>();
        }
        builder.Services.AddScoped<IUserUsernameHistoryService, UserUsernameHistoryService>();
        // ScopeCheckService claim constants are used statically; instance methods unused â€” no DI registration.
        // Wave 0–1 follow-through: JWT + /me tenant snapshot (claim when valid, else platform sentinel).
        builder.Services.AddScoped<IAuthTenantSnapshotProvider, AuthTenantSnapshotProvider>();
        builder.Services.AddScoped<ILoginTenantResolver, LoginTenantResolver>();
        builder.Services.AddScoped<IUserTenantMembershipProvisioner, UserTenantMembershipProvisioner>();
        builder.Services.AddScoped<ISettingsTenantResolver, SettingsTenantResolver>();
        builder.Services.AddScoped<ICurrentTenantAccessor, CurrentTenantAccessor>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Tenancy.ITenantIsolation404Probe, KasseAPI_Final.Services.Tenancy.TenantIsolation404Probe>();
        builder.Services.AddScoped<FileNamingService>();
        builder.Services.AddScoped<IFileNamingService>(sp => sp.GetRequiredService<FileNamingService>());
        builder.Services.AddScoped<ITenantProvider, SubdomainTenantProvider>();
        // Request tenant resolution: JWT â†’ dev header/query â†’ host slug â†’ admin fallback.
        builder.Services.AddScoped<ITenantContextService, TenantContextService>();
        builder.Services.AddScoped<TenantLicenseValidator>();
        builder.Services.AddScoped<CurrentTenantService>();

        // CORS: browser clients only (POS Expo web / FA Next / Sites). Policy name is historical-safe for logs.
        builder.Services.AddCors(options =>
        {
            options.AddPolicy(CorsPolicyName, policy =>
            {
                var configuredOrigins = builder.Configuration
                    .GetSection("Cors:AllowedOrigins")
                    .Get<string[]>()?
                    .Where(origin => !string.IsNullOrWhiteSpace(origin))
                    .Select(origin => origin.Trim())
                    .Distinct(StringComparer.Ordinal)
                    .ToArray() ?? Array.Empty<string>();

                if (isDevelopment)
                {
                    // Local FA (admin.regkasse.local:3000), Expo (localhost/LAN), Sites localhost â€” see TenantHostNames.
                    policy.SetIsOriginAllowed(IsTrustedDevelopmentCorsOrigin)
                          .AllowAnyMethod()
                          .AllowAnyHeader()
                          .AllowCredentials()
                          .WithExposedHeaders(
                              "Content-Disposition",
                              "X-Regkasse-Batch-Success",
                              "X-Regkasse-Batch-Failed",
                              "X-Regkasse-Batch-Id");
                    return;
                }

                if (configuredOrigins.Length == 0)
                {
                    throw new InvalidOperationException(
                        "Cors:AllowedOrigins must be configured in non-development environments (POS/FA/Sites). See backend/CONFIGURATION.md.");
                }

                var allowed = new HashSet<string>(configuredOrigins, StringComparer.Ordinal);
                policy.SetIsOriginAllowed(origin => IsTrustedProductionCorsOrigin(origin, allowed))
                      .AllowAnyMethod()
                      .AllowAnyHeader()
                      .AllowCredentials()
                      .WithExposedHeaders(
                          "Content-Disposition",
                          "X-Regkasse-Batch-Success",
                          "X-Regkasse-Batch-Failed",
                          "X-Regkasse-Batch-Id");
            });
        });

        // Memory cache for QR image, lockout, rate limits (process-local; not ICacheService)
        builder.Services.AddMemoryCache();

        // Domain ICacheService: Memory in Development (default); Redis when Redis:Enabled=true
        builder.Services.Configure<RedisOptions>(builder.Configuration.GetSection(RedisOptions.SectionName));
        builder.Services.Configure<CacheSettings>(builder.Configuration.GetSection(CacheSettings.SectionName));
        var redisOptions = builder.Configuration.GetSection(RedisOptions.SectionName).Get<RedisOptions>()
            ?? new RedisOptions();
        var redisEnabledExplicit = builder.Configuration.GetValue<bool?>("Redis:Enabled");
        var useRedisCache = redisEnabledExplicit ?? !isDevelopment;

        if (useRedisCache)
        {
            var redisConnection = string.IsNullOrWhiteSpace(redisOptions.ConnectionString)
                ? "localhost:6379"
                : redisOptions.ConnectionString;
            builder.Services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnection;
                options.InstanceName = string.IsNullOrWhiteSpace(redisOptions.InstanceName)
                    ? "Regkasse:"
                    : redisOptions.InstanceName.TrimEnd(':') + ":";
            });
            builder.Services.AddSingleton<ICacheService, RedisCacheService>();
        }
        else
        {
            builder.Services.AddDistributedMemoryCache();
            builder.Services.AddSingleton<ICacheService, MemoryCacheService>();
        }

        builder.Services.AddScoped<ICacheManagementService, CacheManagementService>();

        // API servisleri
        builder.Services.AddControllers(options =>
        {
            options.ModelBinderProviders.Insert(0, new DecimalModelBinderProvider());
        })
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase; // GET /api/UserManagement/{id} etc. return camelCase for frontend
            options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
            // Pretty-print only in Development â€” smaller payloads in Production/Staging.
            options.JsonSerializerOptions.WriteIndented = isDevelopment;
        });

        // Response compression (non-breaking): Gzip + Brotli for JSON/API payloads over HTTPS.
        builder.Services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.Providers.Add<GzipCompressionProvider>();
            options.Providers.Add<BrotliCompressionProvider>();
            options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
            [
                "application/json",
        "text/json",
        "application/problem+json"
            ]);
        });

        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(c =>
        {
            // Single document "v1": all discovered controllers are included unless excluded below
            // (legacy aliases via DocInclusionPredicate, or [ApiExplorerSettings(IgnoreApi = true)]).
            c.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Kasse API",
                Version = "v1",
                Description = "Registrierkasse API â€” RKSV-compliant POS / Admin / shared Auth surfaces"
            });

            // Nested DTOs and open generics (PagedResult<T>) need unique schemaIds.
            c.CustomSchemaIds(OpenApiSchemaIdSelector.Select);

            c.SchemaFilter<KasseAPI_Final.Swagger.TaxTypeSchemaFilter>();
            c.SchemaFilter<KasseAPI_Final.Swagger.TagesabschlussSchemaRequiredFilter>();
            c.SchemaFilter<KasseAPI_Final.Swagger.EnumVarnamesSchemaFilter>();
            c.OperationFilter<SignatureDebugSwaggerExamples>();
            c.OperationFilter<KasseAPI_Final.Swagger.PosAdminTagsAndDeprecationFilter>();
            c.OperationFilter<KasseAPI_Final.Swagger.SingleJsonContentTypeOperationFilter>();

            c.DocInclusionPredicate((_, api) => !KasseAPI_Final.Swagger.LegacySwaggerPathExclusions.ShouldExclude(api.RelativePath));

            var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
            var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
            if (File.Exists(xmlPath))
                c.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);

            c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\"",
                Name = "Authorization",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.Http,
                Scheme = "Bearer",
                BearerFormat = "JWT"
            });

            c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            });
        });

        // RKSV SignaturePipeline (Checklist 1-5)
        // Production: Fiskaly keys. Staging: software unless Tse:UseFiskalyKeyProviderInStaging. Development: software.
        builder.Services.AddHttpClient<IFiskalyConnectionProbe, FiskalyConnectionProbe>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<FiskalyOptions>>().Value;
            if (!string.IsNullOrWhiteSpace(options.BaseUrl))
                client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        builder.Services.AddSingleton<FiskalyAccessTokenCache>();
        builder.Services.AddHttpClient<IFiskalyClient, FiskalyHttpClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<FiskalyOptions>>().Value;
            if (!string.IsNullOrWhiteSpace(options.BaseUrl))
                client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        builder.Services.AddScoped<IFiskalyTseService, FiskalyTseService>();
        if (ShouldUseFiskalyKeyProvider(builder.Environment, builder.Configuration))
        {
            builder.Services.AddSingleton<ITseKeyProvider, FiskalyTseKeyProvider>();
        }
        else
        {
            builder.Services.AddSingleton<ITseKeyProvider, SoftwareTseKeyProvider>();
        }
        builder.Services.AddScoped<IBelegdatenPayloadBuilder, ReceiptBelegdatenPayloadBuilder>();
        builder.Services.AddScoped<SignaturePipeline>();

        // Closing-flow signing: Fake (dev) vs Real (SignaturePipeline). Multi-vendor via ITseProviderFactory.
        builder.Services.AddScoped<FakeTseProvider>();
        builder.Services.AddScoped<ISoftTseService, SoftTseService>();
        builder.Services.AddScoped<RealTseProvider>();
        builder.Services.AddScoped<ITseProviderFactory, TseProviderFactory>();
        var tseOpts = builder.Configuration.GetSection(TseOptions.SectionName).Get<TseOptions>() ?? new TseOptions();
        if (tseOpts.IsFakeSigningMode)
        {
            builder.Services.AddScoped<ITseProvider>(sp => sp.GetRequiredService<FakeTseProvider>());
        }
        else
        {
            builder.Services.AddScoped<ITseProvider>(sp =>
                sp.GetRequiredService<ITseProviderFactory>().GetConfiguredProvider());
        }

        // Register services
        builder.Services.AddScoped<ITseService, TseService>();
        builder.Services.AddScoped<ITseVerificationService, TseVerificationService>();
        builder.Services.AddHttpClient<IFinanzOnlineSessionTransport, SoapFinanzOnlineSessionTransport>((sp, client) =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<FinanzOnlineSessionOptions>>().CurrentValue;
            client.Timeout = TimeSpan.FromSeconds(Math.Max(5, options.RequestTimeoutSeconds));
        });
        builder.Services.AddScoped<IFinanzOnlineConnectivitySource, DbFinanzOnlineConnectivitySource>();
        builder.Services.AddScoped<IFinanzOnlineCredentialProvider, OptionsFinanzOnlineCredentialProvider>();
        builder.Services.AddScoped<CachedFinanzOnlineSessionClient>();
        builder.Services.AddScoped<SimulatedFinanzOnlineSessionClient>();
        builder.Services.AddScoped<IFinanzOnlineSessionClient>(sp =>
        {
            var options = sp.GetRequiredService<FinanzOnlineRuntimeOptionsAccessor>().Session;
            return options.UseSimulation
                ? sp.GetRequiredService<SimulatedFinanzOnlineSessionClient>()
                : sp.GetRequiredService<CachedFinanzOnlineSessionClient>();
        });
        builder.Services.AddHttpClient<IFinanzOnlineRegistrierkassenTransport, SoapFinanzOnlineRegistrierkassenTransport>((sp, client) =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<FinanzOnlineRegistrierkassenOptions>>().CurrentValue;
            client.Timeout = TimeSpan.FromSeconds(Math.Max(5, options.RequestTimeoutSeconds));
        });
        builder.Services.AddScoped<SimulatedFinanzOnlineRegistrierkassenClient>();
        builder.Services.AddScoped<TestModeFinanzOnlineRegistrierkassenClient>();
        builder.Services.AddScoped<IFinanzOnlineRegistrierkassenClient>(sp =>
        {
            var options = sp.GetRequiredService<FinanzOnlineRuntimeOptionsAccessor>().Registrierkassen;
            return options.UseSimulation
                ? sp.GetRequiredService<SimulatedFinanzOnlineRegistrierkassenClient>()
                : sp.GetRequiredService<TestModeFinanzOnlineRegistrierkassenClient>();
        });
        builder.Services.AddHttpClient<IFinanzOnlineTransmissionQueryTransport, SoapFinanzOnlineTransmissionQueryTransport>((sp, client) =>
        {
            var q = sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<FinanzOnlineTransmissionQueryOptions>>().CurrentValue;
            var rk = sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<FinanzOnlineRegistrierkassenOptions>>().CurrentValue;
            var seconds = Math.Max(5, Math.Max(q.RequestTimeoutSeconds, rk.RequestTimeoutSeconds));
            client.Timeout = TimeSpan.FromSeconds(seconds);
        });
        builder.Services.AddScoped<SimulatedFinanzOnlineTransmissionQueryClient>();
        builder.Services.AddScoped<TestModeFinanzOnlineTransmissionQueryClient>();
        builder.Services.AddScoped<IFinanzOnlineTransmissionQueryClient>(sp =>
        {
            var options = sp.GetRequiredService<FinanzOnlineRuntimeOptionsAccessor>().TransmissionQuery;
            return options.UseSimulation
                ? sp.GetRequiredService<SimulatedFinanzOnlineTransmissionQueryClient>()
                : sp.GetRequiredService<TestModeFinanzOnlineTransmissionQueryClient>();
        });
        builder.Services.AddScoped<IFinanzOnlineCommandMapper, DefaultFinanzOnlineCommandMapper>();
        builder.Services.AddScoped<IFinanzOnlineSubmissionService, FinanzOnlineSubmissionService>();
        builder.Services.AddScoped<IFinanzOnlineOutboxService, FinanzOnlineOutboxService>();
        builder.Services.AddScoped<IFinanzOnlineOutboxActionService, FinanzOnlineOutboxActionService>();
        builder.Services.AddScoped<IFinanzOnlineOutboxMonitoringService, FinanzOnlineOutboxMonitoringService>();
        builder.Services.AddScoped<IFinanzOnlineOutboxOpsAlert, FinanzOnlineOutboxOpsAlert>();
        builder.Services.AddScoped<IFinanzOnlineOutboxFailureMonitor, FinanzOnlineOutboxFailureMonitor>();
        builder.Services.AddScoped<RksvSpecialReceiptFinanzOnlineOutboxHandler>();
        builder.Services.AddScoped<RksvAusfallFinanzOnlineOutboxHandler>();
        builder.Services.AddScoped<IRksvAusfallEpisodeService, RksvAusfallEpisodeService>();
        builder.Services.AddScoped<ICashRegisterOutageService, CashRegisterOutageService>();
        builder.Services.AddScoped<FakeRksvFinanzOnlineSubmissionClient>();
        builder.Services.AddScoped<NotImplementedRksvFinanzOnlineSubmissionClient>();
        builder.Services.AddScoped<RksvFinanzOnlineSubmissionClient>();
        builder.Services.AddScoped<IRksvFinanzOnlineSubmissionClient>(sp =>
        {
            var opts = sp.GetRequiredService<IOptionsMonitor<RksvFinanzOnlineSubmissionClientOptions>>().CurrentValue;
            return opts.ClientKind switch
            {
                RksvFinanzOnlineSubmissionClientKind.NotImplemented => sp.GetRequiredService<NotImplementedRksvFinanzOnlineSubmissionClient>(),
                RksvFinanzOnlineSubmissionClientKind.Real => sp.GetRequiredService<RksvFinanzOnlineSubmissionClient>(),
                _ => sp.GetRequiredService<FakeRksvFinanzOnlineSubmissionClient>(),
            };
        });
        builder.Services.AddScoped<IFinanzOnlineService, FinanzOnlineService>();
        builder.Services.AddScoped<IFinanzOnlineAdminConnectivityService, FinanzOnlineAdminConnectivityService>();
        builder.Services.AddScoped<ITagesabschlussService, TagesabschlussService>();
        builder.Services.AddScoped<IDailyClosingService, DailyClosingService>();
        builder.Services.AddScoped<IMonatsbelegClosingService, MonatsbelegClosingService>();
        builder.Services.AddScoped<IJahresbelegClosingService, JahresbelegClosingService>();
        builder.Services.AddScoped<IMonatsbelegService, MonatsbelegService>();
        builder.Services.AddScoped<IJahresbelegService, JahresbelegService>();
        builder.Services.AddScoped<IOperationalReportingService, OperationalReportingService>();
        builder.Services.AddScoped<IComplianceOperationalReportingService, ComplianceOperationalReportingService>();
        builder.Services.AddScoped<IPeakHoursAnalysisService, PeakHoursAnalysisService>();
        builder.Services.AddScoped<IProductMovementAnalysisService, ProductMovementAnalysisService>();
        builder.Services.AddScoped<IAdminOperationalReportExportService, AdminOperationalReportExportService>();
        builder.Services.AddScoped<IOperationalReportScheduler, OperationalReportScheduler>();
        builder.Services.AddHostedService<OperationalReportSchedulerHostedService>();
        builder.Services.AddScoped<ITagesberichtService, TagesberichtService>();
        builder.Services.AddScoped<IMonatsberichtService, MonatsberichtService>();
        builder.Services.AddScoped<IJahresberichtService, JahresberichtService>();
        builder.Services.AddScoped<IReportSubmissionCompatibilityService, ReportSubmissionCompatibilityService>();
        builder.Services.AddScoped<IReportHistoryService, ReportHistoryService>();
        builder.Services.AddScoped<IUserService, UserService>(); // KullanÄ±cÄ± servisi eklendi
        builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");
        builder.Services.AddScoped<II18nErrorService, I18nErrorService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Localization.IApiMessageLocalizer, KasseAPI_Final.Services.Localization.ApiMessageLocalizer>();
        builder.Services.AddScoped<KasseAPI_Final.Services.PasswordErrorTranslator>();
        builder.Services.AddScoped<IReceiptService, ReceiptService>();
        // Watermarked receipt reprint PDF (no new TSE signing); routes: GET api/admin/payments/{id}/reprint-pdf and .../reprint.
        builder.Services.AddScoped<IReceiptPdfService, ReceiptPdfService>();
        builder.Services.AddScoped<IInvoiceService, InvoiceService>();
        builder.Services.AddScoped<IInvoicePdfService, InvoicePdfService>();
        builder.Services.AddScoped<IInvoiceEmailService, InvoiceEmailService>();
        builder.Services.AddScoped<IProductModifierValidationService, NoOpProductModifierValidationService>();
        builder.Services.AddScoped<IReceiptSequenceService, ReceiptSequenceService>();
        builder.Services.AddScoped<ICashRegisterResolutionService, CashRegisterResolutionService>();
        builder.Services.AddScoped<ICashRegisterShiftService, CashRegisterShiftService>();
        builder.Services.AddScoped<ICashRegisterOpenRequestService, CashRegisterOpenRequestService>();
        builder.Services.AddScoped<ICashRegisterDecommissionService, CashRegisterDecommissionService>();
        builder.Services.AddScoped<ICashRegisterManagementService, CashRegisterManagementService>();
        builder.Services.AddScoped<ICashRegisterPermissionService, CashRegisterPermissionService>();
        builder.Services.AddScoped<ICashRegisterHealthService, CashRegisterHealthService>();
        builder.Services.AddScoped<ICashRegisterListEnrichmentService, CashRegisterListEnrichmentService>();
        builder.Services.AddScoped<IPosCashRegisterReadinessService, PosCashRegisterReadinessService>();
        builder.Services.AddScoped<IPosStatusService, PosStatusService>();
        builder.Services.AddScoped<IPosTseStatusService, PosTseStatusService>();
        builder.Services.AddScoped<IPosShiftService, PosShiftService>();
        builder.Services.AddScoped<IPosDailyClosingService, PosDailyClosingService>();
        builder.Services.AddScoped<IPosCartTableOpsService, PosCartTableOpsService>();
        builder.Services.AddScoped<IPosSplitSessionService, PosSplitSessionService>();
        builder.Services.AddScoped<IPosCustomerQrLookupService, PosCustomerQrLookupService>();
        builder.Services.AddScoped<IPaymentHistoryService, PaymentHistoryService>();
        builder.Services.AddScoped<IDailyClosingReportService, DailyClosingReportService>();
        builder.Services.AddScoped<IReportPdfStorageService, ReportPdfStorageService>();
        builder.Services.AddScoped<IReportPdfService, ReportPdfService>();
        builder.Services.AddScoped<IReportPdfCaptureService, ReportPdfCaptureService>();
        builder.Services.AddScoped<ITagesabschlussReportEnricher, TagesabschlussReportEnricher>();
        builder.Services.AddScoped<IRksvReportTextService, RksvReportTextService>();
        builder.Services.AddScoped<IMonatsbelegReportService, MonatsbelegReportService>();
        builder.Services.AddScoped<IJahresbelegReportService, JahresbelegReportService>();
        // Null/Start/Schluss/Tagesabschluss *ReportService* types remain for composers/tests; text path is IRksvReportTextService.
        builder.Services.AddScoped<IAdminShiftOverviewService, AdminShiftOverviewService>();
        builder.Services.AddScoped<IAdminShiftManagementService, AdminShiftManagementService>();
        builder.Services.AddScoped<IShiftAutoCloseService, ShiftAutoCloseService>();
        builder.Services.AddScoped<IAutoTagesabschlussService, AutoTagesabschlussService>();
        builder.Services.Configure<ShiftAutoCloseOptions>(
            builder.Configuration.GetSection(ShiftAutoCloseOptions.SectionName));
        builder.Services.Configure<TagesabschlussReminderOptions>(
            builder.Configuration.GetSection(TagesabschlussReminderOptions.SectionName));
        builder.Services.Configure<AutoTagesabschlussOptions>(
            builder.Configuration.GetSection(AutoTagesabschlussOptions.SectionName));
        builder.Services.AddScoped<IPaymentMethodCatalogService, PaymentMethodCatalogService>();
        builder.Services.AddScoped<IPaymentMethodDefinitionBootstrapService, PaymentMethodDefinitionBootstrapService>();
        builder.Services.AddScoped<ITaxRegulationService, TaxRegulationService>();
        builder.Services.AddScoped<ITaxHistoryService, TaxHistoryService>();
        builder.Services.AddScoped<IProductPriceHistoryService, ProductPriceHistoryService>();
        builder.Services.AddScoped<IRksvPriceChangeComplianceChecker, RksvPriceChangeComplianceChecker>();
        builder.Services.AddScoped<IPriceChangeService, PriceChangeService>();
        builder.Services.AddScoped<ITaxBulkUpdateService, TaxBulkUpdateService>();
        builder.Services.AddScoped<ITaxReportService, TaxReportService>();
        builder.Services.AddScoped<ISalesDetailedReportService, SalesDetailedReportService>();
        builder.Services.AddScoped<IAccountingExportService, AccountingExportService>();
        builder.Services.AddScoped<IRksvReportingService, RksvCompliantReportingService>();
        builder.Services.AddScoped<ITaxComplianceChecker, TaxComplianceChecker>();
        builder.Services.AddScoped<ITaxGroupStatsService, TaxGroupStatsService>();
        builder.Services.AddScoped<IPricingRuleResolver, PricingRuleResolver>();
        builder.Services.AddScoped<IVoucherService, VoucherService>();
        builder.Services.AddScoped<IAdminVoucherService, AdminVoucherService>();
        builder.Services.AddScoped<IVoucherIssuanceService, VoucherIssuanceService>();
        builder.Services.AddScoped<IVoucherExportService, VoucherExportService>();
        builder.Services.Configure<PaymentGatewayOptions>(builder.Configuration.GetSection(PaymentGatewayOptions.SectionName));
        builder.Services.AddStripePaymentGateway();
        // Payment Gateway: Mock in Development, Stripe in non-Development hosts.
        if (isDevelopment)
        {
            builder.Services.AddSingleton<IPaymentGateway, MockCardGateway>();
        }
        else
        {
            builder.Services.AddSingleton<IPaymentGateway, StripeCardGateway>();
        }
        builder.Services.AddScoped<ICardPaymentService, CardPaymentService>();
        builder.Services.AddScoped<IPaymentGatewayService, PaymentGatewayService>();
        builder.Services.AddScoped<IAdminCardTransactionListService, AdminCardTransactionListService>();
        builder.Services.AddScoped<IPaymentReceiptReadService>(sp => new PaymentReceiptReadService(
            sp.GetRequiredService<IReceiptService>(),
            sp.GetRequiredService<IGenericRepository<PaymentDetails>>(),
            sp.GetRequiredService<IAuditLogService>(),
            sp.GetRequiredService<IUserService>(),
            sp.GetRequiredService<ILogger<PaymentService>>()));
        builder.Services.AddScoped<IPaymentFinanzOnlineSubmissionService>(sp => new PaymentFinanzOnlineSubmissionService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<ICompanyProfileProvider>(),
            sp.GetRequiredService<IFinanzOnlineService>(),
            sp.GetRequiredService<IAuditLogService>(),
            sp.GetRequiredService<IUserService>(),
            sp.GetRequiredService<ISettingsTenantResolver>(),
            sp.GetRequiredService<ILogger<PaymentService>>(),
            sp.GetService<IFinanzOnlineMetrics>()));
        builder.Services.AddScoped<IPaymentQueryService>(sp => new PaymentQueryService(
            sp.GetRequiredService<IGenericRepository<PaymentDetails>>(),
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<IPaymentMethodCatalogService>(),
            sp.GetRequiredService<ISettingsTenantResolver>(),
            sp.GetRequiredService<ILogger<PaymentService>>()));
        builder.Services.AddScoped<IPaymentOfflineIntentService>(sp => new PaymentOfflineIntentService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<ILogger<PaymentService>>(),
            sp.GetRequiredService<ISettingsTenantResolver>(),
            sp.GetRequiredService<IDataProtectionProvider>(),
            sp.GetRequiredService<IOptions<OfflineVoucherEncryptionOptions>>(),
            sp.GetRequiredService<IOptions<TseOptions>>().Value,
            sp.GetService<IHostEnvironment>(),
            sp.GetService<IDevelopmentModeService>(),
            sp.GetService<IOptions<LicenseOptions>>()?.Value,
            sp.GetService<ITenantLimitGuard>()));
        builder.Services.AddScoped<IPaymentBenefitService>(sp => new PaymentBenefitService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<IGenericRepository<Customer>>(),
            sp.GetRequiredService<ISettingsTenantResolver>(),
            sp.GetRequiredService<ICountryStrategyContext>(),
            sp.GetRequiredService<ITaxStrategyResolver>(),
            sp.GetRequiredService<IPricingRuleResolver>(),
            sp.GetRequiredService<ICountryTaxTypeRegistry>(),
            sp.GetService<IChMwstEffectiveRates>()));
        builder.Services.AddScoped<IPaymentVoucherLedgerService>(sp => new PaymentVoucherLedgerService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<ILogger<PaymentService>>()));
        builder.Services.AddScoped<IPaymentSaleGateService>(sp => new PaymentSaleGateService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<ILogger<PaymentService>>(),
            sp.GetRequiredService<ISettingsTenantResolver>(),
            sp.GetRequiredService<ICompanyProfileProvider>(),
            sp.GetRequiredService<ICountryStrategyContext>(),
            sp.GetRequiredService<ITaxStrategyResolver>(),
            sp.GetRequiredService<ICashRegisterResolutionService>(),
            sp.GetRequiredService<IHttpContextAccessor>(),
            sp.GetRequiredService<IPaymentOfflineIntentService>(),
            sp.GetRequiredService<IOptions<TseOptions>>().Value,
            sp.GetService<ITseHealthMonitor>() ?? AlwaysOnlineTseHealthMonitor.Instance,
            sp.GetService<KasseAPI_Final.Services.FeatureFlags.IFeatureFlagService>(),
            sp.GetService<IDevelopmentModeService>(),
            sp.GetService<IHostEnvironment>(),
            sp.GetService<IOptionsMonitor<DevelopmentOptions>>(),
            sp.GetService<IVerticalProfileService>(),
            sp.GetService<IVerticalProfileGuard>(),
            sp.GetRequiredService<ICashRegisterOutageService>()));
        builder.Services.AddScoped<IPaymentSettlementService>(sp => new PaymentSettlementService(
            sp.GetRequiredService<ILogger<PaymentService>>(),
            sp.GetRequiredService<IPaymentMethodCatalogService>(),
            sp.GetRequiredService<IPaymentVoucherLedgerService>(),
            sp.GetRequiredService<IOptions<TseOptions>>().Value,
            sp.GetRequiredService<INtpEffectiveSettingsProvider>(),
            sp.GetRequiredService<INtpTimeSyncStatus>(),
            sp.GetService<ICardPaymentService>(),
            sp.GetService<IPreorderService>(),
            sp.GetService<ITenantLimitGuard>()));
        builder.Services.AddScoped<IPaymentDocumentPersistenceService>(sp =>
        {
            var payments = new Lazy<PaymentService>(() => sp.GetRequiredService<PaymentService>());
            return new PaymentDocumentPersistenceService(
                sp.GetRequiredService<AppDbContext>(),
                sp.GetRequiredService<ILogger<PaymentService>>(),
                sp.GetRequiredService<IAuditLogService>(),
                sp.GetRequiredService<KasseAPI_Final.Fiscal.IFiscalSignatureRouter>(),
                sp.GetRequiredService<IReceiptService>(),
                sp.GetRequiredService<IPaymentVoucherLedgerService>(),
                (binding, tx, registerId, registerNumber) => payments.Value.AllocateCountryBelegNrAsync(binding, tx, registerId, registerNumber),
                sp.GetService<KasseAPI_Final.Services.Tickets.ITicketRedemptionService>(),
                sp.GetService<KasseAPI_Final.Services.Extensions.ITenantExtensionRegistry>(),
                sp.GetService<IVerticalProfileGuard>(),
                sp.GetService<IVerticalProfileService>());
        });
        builder.Services.AddScoped<IPaymentPostCommitService>(sp =>
        {
            var payments = new Lazy<PaymentService>(() => sp.GetRequiredService<PaymentService>());
            return new PaymentPostCommitService(
                sp.GetRequiredService<AppDbContext>(),
                sp.GetRequiredService<ILogger<PaymentService>>(),
                sp.GetRequiredService<IAuditLogService>(),
                sp.GetRequiredService<IFinanzOnlineService>(),
                sp.GetRequiredService<IPaymentFinanzOnlineSubmissionService>(),
                sp.GetRequiredService<IOptions<InventoryOptions>>().Value,
                (action, entityType, entityId, userId, amount, paymentMethod, tseSignature, description, responseData, correlationId) =>
                    payments.Value.LogPaymentAuditAsync(action, entityType, entityId, userId, amount, paymentMethod, tseSignature, description, responseData, correlationId),
                (payment, tseRequired) => payments.Value.BuildQrPayloadAndFlagsAsync(payment, tseRequired),
                sp.GetService<IFinanzOnlineMetrics>(),
                sp.GetService<ICardPaymentService>());
        });
        builder.Services.AddScoped<IPaymentCommitFailureHandler>(sp =>
        {
            var payments = new Lazy<PaymentService>(() => sp.GetRequiredService<PaymentService>());
            return new PaymentCommitFailureHandler(
                sp.GetRequiredService<AppDbContext>(),
                sp.GetRequiredService<ILogger<PaymentService>>(),
                (payment, tseRequired) => payments.Value.BuildQrPayloadAndFlagsAsync(payment, tseRequired));
        });
        builder.Services.AddScoped<IPaymentStornoRefundGate>(sp =>
        {
            var payments = new Lazy<PaymentService>(() => sp.GetRequiredService<PaymentService>());
            return new PaymentStornoRefundGate(
                sp.GetRequiredService<AppDbContext>(),
                sp.GetRequiredService<ILogger<PaymentService>>(),
                sp.GetRequiredService<ICashRegisterResolutionService>(),
                sp.GetRequiredService<IHttpContextAccessor>(),
                sp.GetRequiredService<IPaymentStornoService>(),
                sp.GetRequiredService<IPaymentRefundService>(),
                (payment, cancellationToken) => payments.Value.PaymentBelongsToEffectiveTenantAsync(payment, cancellationToken));
        });
        builder.Services.AddScoped<PaymentService>();
        builder.Services.AddScoped<IPaymentStornoService>(sp =>
        {
            var payments = new Lazy<PaymentService>(() => sp.GetRequiredService<PaymentService>());
            return new PaymentStornoService(
                sp.GetRequiredService<AppDbContext>(),
                sp.GetRequiredService<IGenericRepository<PaymentDetails>>(),
                sp.GetRequiredService<IUserService>(),
                sp.GetRequiredService<IReceiptService>(),
                sp.GetRequiredService<ICompanyProfileProvider>(),
                sp.GetRequiredService<ISettingsTenantResolver>(),
                sp.GetRequiredService<ICountryStrategyContext>(),
                sp.GetRequiredService<IOptions<InventoryOptions>>().Value,
                sp.GetRequiredService<ITseService>(),
                sp.GetRequiredService<IPaymentVoucherLedgerService>(),
                sp.GetRequiredService<IPaymentReversalApprovalService>(),
                sp.GetRequiredService<ILogger<PaymentService>>(),
                sp.GetService<ICardPaymentService>(),
                sp.GetService<IPreorderService>(),
                (payment, ct) => payments.Value.PaymentBelongsToEffectiveTenantAsync(payment, ct),
                (binding, tx, registerId, registerNumber) => payments.Value.AllocateCountryBelegNrAsync(binding, tx, registerId, registerNumber),
                (tenantId, hook, paymentId, total, receipt) => payments.Value.RunPaymentHookAsync(tenantId, hook, paymentId, total, receipt),
                (action, entityType, entityId, userId, amount, method, signature, description, response, correlation) =>
                    payments.Value.LogPaymentAuditAsync(action, entityType, entityId, userId, amount, method, signature, description, response, correlation),
                (storno, userId, provider, reason) => payments.Value.LogFiskalyCancellationAuditAsync(storno, userId, provider, reason));
        });
        builder.Services.AddScoped<IPaymentRefundService>(sp =>
        {
            var payments = new Lazy<PaymentService>(() => sp.GetRequiredService<PaymentService>());
            return new PaymentRefundService(
                sp.GetRequiredService<AppDbContext>(),
                sp.GetRequiredService<IGenericRepository<PaymentDetails>>(),
                sp.GetRequiredService<IUserService>(),
                sp.GetRequiredService<IReceiptService>(),
                sp.GetRequiredService<ICompanyProfileProvider>(),
                sp.GetRequiredService<ISettingsTenantResolver>(),
                sp.GetRequiredService<ICountryStrategyContext>(),
                sp.GetRequiredService<IOptions<InventoryOptions>>().Value,
                sp.GetRequiredService<ITseService>(),
                sp.GetRequiredService<IPaymentReversalApprovalService>(),
                sp.GetRequiredService<ILogger<PaymentService>>(),
                sp.GetService<ICardPaymentService>(),
                (payment, ct) => payments.Value.PaymentBelongsToEffectiveTenantAsync(payment, ct),
                (binding, tx, registerId, registerNumber) => payments.Value.AllocateCountryBelegNrAsync(binding, tx, registerId, registerNumber),
                (tenantId, hook, paymentId, total, receipt) => payments.Value.RunPaymentHookAsync(tenantId, hook, paymentId, total, receipt),
                (action, entityType, entityId, userId, amount, method, signature, description, response, correlation) =>
                    payments.Value.LogPaymentAuditAsync(action, entityType, entityId, userId, amount, method, signature, description, response, correlation));
        });
        builder.Services.AddScoped<IPaymentService>(sp => sp.GetRequiredService<PaymentService>());
        builder.Services.AddScoped<IAdminPaymentListService, AdminPaymentListService>();
        builder.Services.AddScoped<IAdminSuspiciousAlertService, AdminSuspiciousAlertService>();
        builder.Services.AddScoped<IPaymentTrendAnalysisService, PaymentTrendAnalysisService>();
        builder.Services.AddScoped<IAdminProductListService, AdminProductListService>();
        builder.Services.AddScoped<IProductService, ProductService>();
        builder.Services.AddScoped<IProductExportService, ProductExportService>();
        builder.Services.AddScoped<ITenantDataExportService, TenantDataExportService>();
        builder.Services.AddScoped<ICustomerExportService, CustomerExportService>();
        builder.Services.AddScoped<IRksvSpecialReceiptFinanzOnlineSubmissionTracker, RksvSpecialReceiptFinanzOnlineSubmissionTracker>();
        builder.Services.AddScoped<IRksvSammelbelegService, RksvSammelbelegService>();
        builder.Services.AddScoped<IManualSaleService, ManualSaleService>();
        builder.Services.AddScoped<IRksvSpecialReceiptService, RksvSpecialReceiptService>();
        builder.Services.AddScoped<IRksvStartbelegPolicy, RksvStartbelegPolicy>();
        builder.Services.AddScoped<IRksvMonatsbelegPolicy, RksvMonatsbelegPolicy>();
        builder.Services.AddScoped<IMonatsbelegReminderService, MonatsbelegReminderService>();
        builder.Services.AddScoped<IRksvReminderService, RksvReminderService>();
        builder.Services.AddScoped<IMonatsbelegOpsService, MonatsbelegOpsService>();
        builder.Services.AddScoped<IRksvMonatsbelegService, RksvMonatsbelegService>();
        builder.Services.Configure<MonatsbelegOpsOptions>(
            builder.Configuration.GetSection(MonatsbelegOpsOptions.SectionName));
        builder.Services.AddSingleton<IRksvReceiptQrPayloadFormatValidator, RksvReceiptQrPayloadFormatValidator>();
        builder.Services.AddScoped<IRksvComplianceReportService, RksvComplianceReportService>();
        builder.Services.AddScoped<IRksvEvidenceBundleService, RksvEvidenceBundleService>();
        builder.Services.AddScoped<IQrImageService, QrImageService>();
        // TableOrderService: constructed in tests; POS cart recovery uses IPosCartTableOpsService / CartController.
        builder.Services.AddScoped<IOrderIntegrationService, OrderIntegrationService>();
        builder.Services.AddScoped<IPreorderService, PreorderService>();
        builder.Services.AddScoped<IOnlineOrderQueryService, OnlineOrderQueryService>();
        builder.Services.AddScoped<IOnlineOrderNotificationService, OnlineOrderNotificationService>();
        builder.Services.AddScoped<IOnlineOrderPushSender, LoggingOnlineOrderPushSender>();
        builder.Services.AddScoped<ILoyaltyService, LoyaltyService>();
        builder.Services.AddScoped<IOnlineOrderLoyaltyService, OnlineOrderLoyaltyService>();
        builder.Services.AddScoped<IOnlineOrderTrackingService, OnlineOrderTrackingService>();
        builder.Services.AddScoped<WoltOrderStatusSync>();
        builder.Services.AddScoped<FoodoraOrderStatusSync>();
        builder.Services.AddScoped<OnlineOrderStatusService>();
        builder.Services.AddScoped<IOnlineOrderStatusService>(sp => sp.GetRequiredService<OnlineOrderStatusService>());
        builder.Services.AddScoped<IOnlineOrderPaymentService, OnlineOrderPaymentService>();
        builder.Services.AddScoped<IOnlinePaymentAdminService, OnlinePaymentAdminService>();
        builder.Services.AddScoped<IOnlineOrderIntakeService, OnlineOrderIntakeService>();
        builder.Services.Configure<KasseAPI_Final.Configuration.OnlineOrderIntegrationOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.OnlineOrderIntegrationOptions.SectionName));
        builder.Services.AddScoped<IOnlineOrderIntegrationProcessor, OnlineOrderIntegrationProcessor>();
        builder.Services.AddScoped<IOnlineOrderIntegrationWebhookService, OnlineOrderIntegrationWebhookService>();
        builder.Services.AddScoped<IOnlineOrderIntegrationLocationService, OnlineOrderIntegrationLocationService>();
        builder.Services.AddScoped<IOnlineOrderIntegrationProductMappingService, OnlineOrderIntegrationProductMappingService>();
        builder.Services.AddHttpClient(WoltOAuthClient.HttpClientName);
        builder.Services.AddHttpClient(FoodoraAuthClient.HttpClientName);
        builder.Services.AddSingleton<OnlineOrderIntegrationTokenProtector>();
        builder.Services.AddScoped<IWoltOAuthClient, WoltOAuthClient>();
        builder.Services.AddScoped<IWoltAccessTokenSource, WoltAccessTokenSource>();
        builder.Services.AddScoped<IWoltOrderNotificationService, WoltOrderNotificationService>();
        builder.Services.AddScoped<IFoodoraAuthClient, FoodoraAuthClient>();
        builder.Services.AddScoped<IFoodoraAccessTokenSource, FoodoraAccessTokenSource>();
        builder.Services.AddScoped<IFoodoraOrderNotificationService, FoodoraOrderNotificationService>();
        builder.Services.AddScoped<IFoodoraTenantCredentialService, FoodoraTenantCredentialService>();
        builder.Services.AddScoped<ILieferandoOrderNotificationService, LieferandoOrderNotificationService>();
        builder.Services.AddScoped<ILieferandoTenantCredentialService, LieferandoTenantCredentialService>();
        builder.Services.AddScoped<FoodoraAckDeadlineScanner>();
        builder.Services.AddScoped<IOnlineOrderIntegrationProviderService, OnlineOrderIntegrationProviderService>();
        builder.Services.AddScoped<IWoltIntegrationConnectService, WoltIntegrationConnectService>();
        if (!OpenApiExportMode.IsEnabled)
            builder.Services.AddHostedService<KasseAPI_Final.Services.Hosted.OnlineOrderIntegrationRetryHostedService>();
        builder.Services.AddScoped<IPublicCustomerDashboardService, PublicCustomerDashboardService>();
        builder.Services.AddSingleton<PublicCustomerLookupRateLimiter>();

        // Register repositories
        builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
        builder.Services.AddScoped<IGenericRepository<Customer>, GenericRepository<Customer>>();
        builder.Services.AddScoped<ICustomerService, CustomerService>();
        builder.Services.AddScoped<IGenericRepository<Product>, TenantScopedProductRepository>();
        builder.Services.AddScoped<IGenericRepository<Category>, GenericRepository<Category>>();
        builder.Services.AddScoped<IGenericRepository<Invoice>, GenericRepository<Invoice>>();
        builder.Services.AddScoped<IGenericRepository<PaymentDetails>, GenericRepository<PaymentDetails>>();

        // Core metrics (Prometheus) for Grafana dashboards
        builder.Services.AddSingleton<ICoreMetrics, CoreMetrics>();
        builder.Services.AddSingleton<ICacheMetricsService, CacheMetricsService>();
        builder.Services.AddSingleton<IDbMetricsService, DbMetricsService>();
        builder.Services.AddSingleton<IBusinessMetricsService, BusinessMetricsService>();
        builder.Services.AddScoped<IPlatformBusinessMetricsService, PlatformBusinessMetricsService>();
        builder.Services.AddSingleton<ApiRequestMetricsAccumulator>();
        builder.Services.AddSingleton<DbQueryDurationInterceptor>();
        builder.Services.AddSingleton<DbConnectionMetricsInterceptor>();
        if (!OpenApiExportMode.IsEnabled)
            builder.Services.AddHostedService<BusinessMetricsRefreshHostedService>();

        // FinanzOnline retry job + metrics + alert sink
        builder.Services.Configure<KasseAPI_Final.Configuration.FinanzOnlineRetryJobOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.FinanzOnlineRetryJobOptions.SectionName));
        builder.Services.AddSingleton<IFinanzOnlineMetrics, FinanzOnlineMetrics>();
        builder.Services.AddSingleton<IFinanzOnlineAlertSink, NoOpFinanzOnlineAlertSink>();
        builder.Services.AddHostedService<FinanzOnlineRetryHostedService>();
        builder.Services.AddSingleton<IFinanzOnlineOutboxWorkerSignal, FinanzOnlineOutboxWorkerSignal>();
        builder.Services.AddHostedService<FinanzOnlineOutboxHostedService>();
        builder.Services.AddHostedService<FinanzOnlineOutboxMonitorHostedService>();
        builder.Services.AddHostedService<NtpTimeSyncService>();

        // ðŸš€ AkÄ±llÄ± Sepet YaÅŸam DÃ¶ngÃ¼sÃ¼ Service'i
        builder.Services.AddHostedService<CartLifecycleService>();
        // CartLifecycleService'i ayrÄ±ca Scoped olarak da kayÄ±t et (logout iÃ§in)
        builder.Services.AddScoped<CartLifecycleService>();

        // Audit log service
        builder.Services.AddScoped<ITenantSessionPolicyService, TenantSessionPolicyService>();
        builder.Services.AddScoped<IUserSessionService, UserSessionService>();
        builder.Services.AddScoped<ISessionManagementService, SessionManagementService>();
        builder.Services.AddScoped<ISessionService, SessionService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Session.IDeviceSessionService, KasseAPI_Final.Services.Session.DeviceSessionService>();
        builder.Services.AddScoped<IUserActivityReportService, UserActivityReportService>();
        builder.Services.AddScoped<IAuditLogService, AuditLogService>();
        builder.Services.AddScoped<IUserPreferencesService, UserPreferencesService>();
        builder.Services.AddScoped<IPermissionAuditService, PermissionAuditService>();
        builder.Services.AddScoped<IPermissionAuditReportService, PermissionAuditReportService>();
        builder.Services.AddScoped<IAuditExportService, AuditExportService>();
        builder.Services.AddSingleton<IAuditExportJobManager, AuditExportJobManager>();
        builder.Services.AddScoped<IAuditReportScheduler, AuditReportScheduler>();
        builder.Services.AddScoped<IAuditReportEmailService, AuditReportEmailService>();
        builder.Services.AddHostedService<AuditReportSchedulerHostedService>();
        builder.Services.AddScoped<IFiscalExportAuditLogReader, FiscalExportAuditLogReader>();
        builder.Services.AddScoped<IPosCriticalActionAuditService, PosCriticalActionAuditService>();

        // Phase 1: backup orchestration (execution off HTTP thread; see BackupOrchestratorHostedService)
        builder.Services.AddSingleton<IBackupChecksumService, BackupChecksumService>();
        builder.Services.AddSingleton<IBackupManifestService, BackupManifestService>();
        // External archive: filesystem copy + post-copy SHA-256 only. WORM/object-lock is not API-enforced; see BackupExternalArchiveBackendDescriptors / admin readiness DTOs.
        builder.Services.AddSingleton<IBackupArtifactExternalArchive, FilesystemBackupArtifactExternalArchive>();
        builder.Services.AddSingleton<FakeBackupExecutionAdapter>();
        builder.Services.AddSingleton<PostgreSqlBackupExecutionAdapterStub>();
        builder.Services.AddSingleton<IPgDumpProcessRunner, PgDumpProcessRunner>();
        builder.Services.AddSingleton<PostgreSqlPgDumpBackupExecutionAdapter>();
        builder.Services.AddSingleton<ICompressionService, CompressionService>();
        builder.Services.AddSingleton<ITenantScopedBackupExporter, TenantScopedBackupExporter>();
        builder.Services.AddSingleton<TenantScopedLogicalBackupExecutionAdapter>();
        builder.Services.AddSingleton<ISystemScopedBackupExporter, SystemScopedBackupExporter>();
        builder.Services.AddSingleton<CompositeSystemBackupExecutionAdapter>();
        builder.Services.Configure<OperationalDrAlertOptions>(
            builder.Configuration.GetSection(OperationalDrAlertOptions.SectionName));
        builder.Services.Configure<OperationalDrObservabilityOptions>(
            builder.Configuration.GetSection(OperationalDrObservabilityOptions.SectionName));
        builder.Services
            .AddHttpClient(WebhookBackupAlertPublisher.HttpClientName)
            .ConfigureHttpClient(c => c.Timeout = TimeSpan.FromMinutes(2));
        builder.Services.AddSingleton<LoggingBackupAlertPublisher>();
        builder.Services.AddSingleton<WebhookBackupAlertPublisher>();
        builder.Services.AddSingleton<IBackupFailureEmailAlertService, BackupFailureEmailAlertService>();
        builder.Services.AddSingleton<EmailBackupAlertPublisher>();
        builder.Services.AddSingleton<IBackupAlertPublisher>(sp =>
            new CompositeBackupAlertPublisher(
                new IBackupAlertPublisher[]
                {
            sp.GetRequiredService<LoggingBackupAlertPublisher>(),
            sp.GetRequiredService<WebhookBackupAlertPublisher>(),
            sp.GetRequiredService<ActivityBackupAlertPublisher>(),
            sp.GetRequiredService<EmailBackupAlertPublisher>(),
                }));
        builder.Services.AddSingleton<IDrOperationalObservabilityMetrics, PrometheusDrOperationalObservabilityMetrics>();
        builder.Services.AddSingleton<DrStaleRunRecoveryAlertingObserver>();
        builder.Services.AddSingleton<IDrStaleRunRecoveryObserver>(sp =>
            sp.GetRequiredService<DrStaleRunRecoveryAlertingObserver>());
        builder.Services.AddHostedService<DrOperationalObservabilityHostedService>();
        builder.Services.AddSingleton<IBackupTimeEstimator, BackupTimeEstimator>();
        builder.Services.AddSingleton<ISmartRetentionService, SmartRetentionService>();
        builder.Services.AddSingleton<IStorageTierService, StorageTierService>();
        builder.Services
            .AddHttpClient(CloudStorageService.HttpClientName)
            .ConfigureHttpClient(c => c.Timeout = TimeSpan.FromMinutes(10));
        builder.Services.AddSingleton<FilesystemWormCloudStorageProvider>();
        builder.Services.AddSingleton<AzureArchiveCloudStorageProvider>(sp =>
            new AzureArchiveCloudStorageProvider(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(CloudStorageService.HttpClientName),
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<BackupOptions>>()));
        builder.Services.AddSingleton<ICloudStorageService, CloudStorageService>();
        builder.Services.AddScoped<IBackupRetentionPolicyService, BackupRetentionPolicyService>();
        builder.Services.AddScoped<IBackupColdArchiveService, BackupColdArchiveService>();
        // IBackupService remains a test-only facade. Incremental enqueue is registered for daily
        // tenant deltas + PITR planning; worker still exports via IBackupManualTriggerService.
        builder.Services.AddScoped<IIncrementalBackupService, IncrementalBackupService>();
        builder.Services.AddSingleton<IWalArchiveService, WalArchiveService>();
        builder.Services.AddScoped<IBackupChainService, BackupChainService>();
        builder.Services.AddScoped<IBackupManualTriggerService, BackupManualTriggerService>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<IBackupRunQueryService, BackupRunQueryService>();
        builder.Services.AddScoped<IBackupRunService, BackupRunService>();
        builder.Services.AddScoped<IPitrService, PitrService>();
        builder.Services.AddScoped<IBackupArtifactDownloadService, BackupArtifactDownloadService>();
        builder.Services.AddScoped<IBackupRunTenantAccessService, BackupRunTenantAccessService>();
        builder.Services.AddScoped<IBackupArtifactImportService, BackupArtifactImportService>();
        builder.Services.AddScoped<IBackupRecoverabilitySummaryService, BackupRecoverabilitySummaryService>();
        builder.Services.AddSingleton<IBackupStagingDiskMonitor, BackupStagingDiskMonitor>();
        builder.Services.AddSingleton<IBackupEncryptionService, BackupEncryptionService>();
        builder.Services.AddScoped<IBackupDashboardStatsService, BackupDashboardStatsService>();
        builder.Services.AddSingleton<RestoreDrillPdfRenderer>();
        builder.Services.AddScoped<IBackupKnownGapAcceptanceService, BackupKnownGapAcceptanceService>();
        builder.Services.AddScoped<IBackupKnownGapStatusService, BackupKnownGapStatusService>();
        builder.Services.AddScoped<IBackupComplianceStatusService, BackupComplianceStatusService>();
        builder.Services.AddScoped<IBackupStorageCostService, BackupStorageCostService>();
        builder.Services.AddScoped<IBackupVerificationService, BackupVerificationService>();
        builder.Services.AddScoped<IBackupVerificationReportService, BackupVerificationReportService>();
        builder.Services.AddScoped<IBackupChecksumVerificationService, BackupChecksumVerificationService>();
        builder.Services.AddScoped<IBackupContentValidationService, BackupContentValidationService>();
        builder.Services.AddSingleton<IRestoreOrchestrationBoundary, DeferredRestoreOrchestrationBoundary>();
        builder.Services.AddSingleton<IBackupPostgresClientToolingProbeState, BackupPostgresClientToolingProbeState>();
        builder.Services.AddSingleton<IBackupOperationalReadiness, BackupOperationalReadinessService>();
        builder.Services.AddSingleton<IBackupScheduledEnqueueService, BackupScheduledEnqueueService>();
        builder.Services.AddSingleton<IBackupOrchestratorMetrics, PrometheusBackupOrchestratorMetrics>();
        builder.Services.AddSingleton<IBackupOrchestratorDistributedLock, BackupOrchestratorPostgreSqlAdvisoryLock>();
        builder.Services.AddScoped<BackupPostSuccessOrchestrationHook>();
        builder.Services.AddScoped<IBackupPostSuccessOrchestrationHook, BackupPostSuccessActivityHook>();
        builder.Services.AddScoped<IBackupSettingsAdminService, BackupSettingsAdminService>();
        builder.Services.AddHostedService<BackupOrchestratorHostedService>();
        builder.Services.AddHostedService<BackupSchedulerService>();
        builder.Services.AddHostedService<BackupRetentionPolicyDiagnosticsHostedService>();
        builder.Services.AddHostedService<StorageAlertService>();
        builder.Services.AddHostedService<BackupReVerificationHostedService>();
        builder.Services.AddHostedService<BackupRpoOverdueAlertService>();
        builder.Services.AddHostedService<BackupDrillReportHostedService>();
        builder.Services.AddHostedService<AutomaticCleanupService>();
        builder.Services.AddHostedService<WalArchiveRetentionHostedService>();
        builder.Services.AddHostedService<IncrementalBackupScheduledEnqueueService>();

        builder.Services.AddSingleton<IPgRestoreListInspector, PgRestoreListInspector>();
        builder.Services.AddSingleton<IPgRestoreIsolatedRestoreRunner, PgRestoreIsolatedRestoreRunner>();
        builder.Services.AddSingleton<IPostRestoreDrillSqlChecker, PostRestoreDrillSqlChecker>();
        builder.Services.AddSingleton<IRestoredDatabaseApplicationSmokeRunner, RestoredDatabaseApplicationSmokeRunner>();
        builder.Services.AddSingleton<IFiscalGoLiveValidationRunner, FiscalGoLiveValidationRunner>();
        builder.Services.AddHttpClient(ApplicationRecoverySmokeProbe.HttpClientName, c =>
        {
            c.Timeout = TimeSpan.FromMinutes(3);
        });
        builder.Services.AddSingleton<IApplicationRecoverySmokeProbe, ApplicationRecoverySmokeProbe>();
        builder.Services.AddSingleton<IExternalDependencyRecoveryEvidenceBuilder, ExternalDependencyRecoveryEvidenceBuilder>();
        builder.Services.AddSingleton<IRestoreVerificationOrchestratorMetrics, PrometheusRestoreVerificationOrchestratorMetrics>();
        builder.Services.AddSingleton<IRestoreVerificationOrchestratorDistributedLock, RestoreVerificationOrchestratorPostgreSqlAdvisoryLock>();
        builder.Services.AddSingleton<IRestoreVerificationOperationalReadiness, RestoreVerificationOperationalReadinessService>();
        builder.Services.AddScoped<IRestoreVerificationManualTriggerService, RestoreVerificationManualTriggerService>();
        builder.Services.Configure<ManualRestoreApprovalOptions>(
            builder.Configuration.GetSection(ManualRestoreApprovalOptions.SectionName));
        builder.Services.AddSingleton<ManualRestoreTargetDatabaseGuard>();
        builder.Services.AddScoped<IManualRestoreApprovalEmailService, ManualRestoreApprovalEmailService>();
        builder.Services.AddScoped<IManualRestoreApprovalNotificationService, ManualRestoreApprovalNotificationService>();
        builder.Services.AddScoped<IRestoreService, RestoreService>();
        builder.Services.AddScoped<IComplianceCheckService, ComplianceCheckService>();
        builder.Services.AddScoped<IRestoreReportService, RestoreReportService>();
        builder.Services.AddScoped<IManualRestoreTriggerService, ManualRestoreTriggerService>();
        builder.Services.Configure<PaymentReversalApprovalOptions>(
            builder.Configuration.GetSection(PaymentReversalApprovalOptions.SectionName));
        builder.Services.AddScoped<IApprovalWorkflowService, ApprovalWorkflowService>();
        builder.Services.AddScoped<IPaymentReversalApprovalEmailService, PaymentReversalApprovalEmailService>();
        builder.Services.AddScoped<IPaymentReversalApprovalService, PaymentReversalApprovalService>();
        builder.Services.AddScoped<IValidationRestoreExecutionService, ValidationRestoreExecutionService>();
        builder.Services.AddScoped<IRestoreVerificationSchedulingQueryService, RestoreVerificationSchedulingQueryService>();
        builder.Services.AddScoped<IRestoreVerificationRunQueryService, RestoreVerificationRunQueryService>();
        builder.Services.AddScoped<IRestoreVerificationReportService, RestoreVerificationReportService>();
        builder.Services.AddScoped<IRestoreProofMilestonesQueryService, RestoreProofMilestonesQueryService>();
        builder.Services.AddHostedService<RestoreVerificationOrchestratorHostedService>();
        builder.Services.AddHostedService<StaleRunReaperHostedService>();
        builder.Services.Configure<KasseAPI_Final.Configuration.OfflineReplayOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.OfflineReplayOptions.SectionName));
        builder.Services.AddScoped<IOfflineTransactionService, OfflineTransactionService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Offline.IOfflineOrderService, KasseAPI_Final.Services.Offline.OfflineOrderService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Offline.ISequenceReservationService, KasseAPI_Final.Services.Offline.SequenceReservationService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Offline.IOfflineMonitoringService, KasseAPI_Final.Services.Offline.OfflineMonitoringService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Offline.ITseOfflineQueueService, KasseAPI_Final.Services.Offline.TseOfflineQueueService>();
        builder.Services.Configure<KasseAPI_Final.Configuration.OfflineMonitoringOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.OfflineMonitoringOptions.SectionName));
        builder.Services.Configure<KasseAPI_Final.Configuration.OfflineAlertRules>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.OfflineAlertRules.SectionName));
        builder.Services.AddHostedService<KasseAPI_Final.Services.Offline.OfflineAlertService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Hosted.OfflineOrderCleanupHostedService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Hosted.OrphanIntentCleanupService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.DataDeletion.AutoPurgeService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Hosted.ShiftAutoCloseHostedService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Reminder.TagesabschlussReminderService>();
        builder.Services.AddScoped<IJahresbelegReminderService, JahresbelegReminderService>();
        builder.Services.AddHostedService<JahresbelegReminderHostedService>();
        builder.Services.AddHostedService<MonatsbelegSchedulerHostedService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.Hosted.AutoTagesabschlussHostedService>();
        builder.Services.AddSingleton<TseHealthStateStore>();
        builder.Services.AddSingleton<ITseHealthMonitor>(sp => sp.GetRequiredService<TseHealthStateStore>());
        builder.Services.AddSingleton<IOfflineReplayCompletionNotifier, LoggingOfflineReplayCompletionNotifier>();
        builder.Services.AddHostedService<TseHealthCheckService>();
        builder.Services.AddHostedService<TseFailoverBackgroundService>();
        builder.Services.AddHostedService<OfflineReplayHostedService>();
        builder.Services.Configure<KasseAPI_Final.Configuration.PayloadHashGuardOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.PayloadHashGuardOptions.SectionName));
        builder.Services.Configure<KasseAPI_Final.Configuration.CoverageGuardOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.CoverageGuardOptions.SectionName));
        builder.Services.Configure<KasseAPI_Final.Configuration.PayloadHashRepairJobOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.PayloadHashRepairJobOptions.SectionName));
        builder.Services.AddScoped<IOfflinePayloadHashMaintenanceService, OfflinePayloadHashMaintenanceService>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.PayloadHashGuardStartupCheck>();
        builder.Services.AddHostedService<KasseAPI_Final.Services.PayloadHashRepairHostedService>();
        builder.Services.AddScoped<ILegalHoldService, LegalHoldService>();
        builder.Services.AddScoped<IIntegrityCheckService, IntegrityCheckService>();
        builder.Services.Configure<KasseAPI_Final.Configuration.FiscalExportOptions>(
            builder.Configuration.GetSection(KasseAPI_Final.Configuration.FiscalExportOptions.SectionName));
        builder.Services.AddScoped<KasseAPI_Final.Filters.RequireDisclaimerAcknowledgmentFilter>();
        builder.Services.AddSingleton<IFiscalExportDownloadTicketStore, FiscalExportDownloadTicketStore>();
        builder.Services.AddSingleton<IDisclaimerService, DisclaimerService>();
        builder.Services.AddScoped<IFiscalExportService, FiscalExportService>();
        builder.Services.AddScoped<IRksvDepExportService, RksvDepExportService>();
        builder.Services.AddSingleton<IRksvDepPrueftoolRunner, RksvDepPrueftoolRunner>();
        builder.Services.AddScoped<IRksvSignatureVerifyService, RksvSignatureVerifyService>();
        builder.Services.AddScoped<IDepExportHistoryService, DepExportHistoryService>();
        builder.Services.AddScoped<IDepExportScheduler, DepExportScheduler>();
        builder.Services.AddScoped<IDepExportRequirementService, DepExportRequirementService>();
        builder.Services.AddScoped<IDepExportComplianceScoreService, DepExportComplianceScoreService>();
        builder.Services.AddScoped<IDepExportStatisticsService, DepExportStatisticsService>();
        builder.Services.AddScoped<IDepExportAuditService, DepExportAuditService>();
        builder.Services.AddScoped<IDepExportValidationService, DepExportValidationService>();
        builder.Services.Configure<DepExportArchiveOptions>(
            builder.Configuration.GetSection(DepExportArchiveOptions.SectionName));
        builder.Services.Configure<DepExportStorageOptions>(
            builder.Configuration.GetSection(DepExportStorageOptions.SectionName));
        builder.Services.AddScoped<IDepExportArchiveService, DepExportArchiveService>();
        builder.Services.Configure<DepExportReminderOptions>(
            builder.Configuration.GetSection(DepExportReminderOptions.SectionName));
        builder.Services.AddScoped<IDepExportReminderService, DepExportReminderService>();
        builder.Services.AddScoped<IDepExportPushNotificationService, DepExportPushNotificationService>();
        builder.Services.AddScoped<KasseAPI_Final.Services.Push.IPushNotificationService,
            KasseAPI_Final.Services.Push.LoggingPushNotificationService>();
        builder.Services.AddHostedService<DepExportSchedulerHostedService>();
        builder.Services.AddHostedService<DepExportReminderHostedService>();
        builder.Services.AddHostedService<DepExportCleanupHostedService>();
        builder.Services.AddHostedService<DepExportArchiveHostedService>();
        builder.Services.Configure<SignaturkarteProgramOptions>(
            builder.Configuration.GetSection(SignaturkarteProgramOptions.SectionName));
        builder.Services.AddScoped<ISignaturkarteProgramService, SignaturkarteProgramService>();
        builder.Services.AddScoped<ISignaturkarteProgramReminderService, SignaturkarteProgramReminderService>();
        builder.Services.AddHostedService<SignaturkarteProgramReminderHostedService>();
        builder.Services.Configure<AusfallOptions>(
            builder.Configuration.GetSection(AusfallOptions.SectionName));
        builder.Services.Configure<DownloadHistoryOptions>(
            builder.Configuration.GetSection(DownloadHistoryOptions.SectionName));
        builder.Services.AddScoped<IDownloadHistoryService, DownloadHistoryService>();
        builder.Services.AddScoped<IBackupDownloadTracker, BackupDownloadTracker>();
        builder.Services.AddHostedService<DownloadHistoryCleanupHostedService>();
        builder.Services.Configure<ExportEmailOptions>(
            builder.Configuration.GetSection(ExportEmailOptions.SectionName));
        builder.Services.AddScoped<IExportEmailSmtpService, ExportEmailSmtpService>();
        builder.Services.AddScoped<IExportEmailDeliveryService, ExportEmailDeliveryService>();
        builder.Services.AddHostedService<ExportEmailSchedulerHostedService>();
        builder.Services.Configure<DownloadSecurityOptions>(
            builder.Configuration.GetSection(DownloadSecurityOptions.SectionName));
        builder.Services.AddScoped<IDownloadSecurityService, DownloadSecurityService>();
        builder.Services.Configure<CriticalActionOptions>(
            builder.Configuration.GetSection(CriticalActionOptions.SectionName));
        builder.Services.Configure<TenantOperationLimitsOptions>(
            builder.Configuration.GetSection(TenantOperationLimitsOptions.SectionName));
        builder.Services.AddSingleton<IOperationLimitService, OperationLimitService>();
        builder.Services.Configure<GracePeriodsOptions>(
            builder.Configuration.GetSection(GracePeriodsOptions.SectionName));
        builder.Services.AddScoped<IGracePeriodService, GracePeriodService>();
        builder.Services.AddHostedService<GracePeriodExecutorHostedService>();
        builder.Services.AddScoped<IApprovalService, ApprovalService>();
        builder.Services.AddScoped<ICriticalActionApprovalService, CriticalActionApprovalService>();
        builder.Services.AddScoped<IOperationLogService, OperationLogService>();
        builder.Services.AddScoped<IOperationUndoService, OperationUndoService>();
        builder.Services.AddScoped<ILegalExportCompletenessService, LegalExportCompletenessService>();
        builder.Services.AddScoped<IActorDisplayNameResolver, ActorDisplayNameResolver>();
        builder.Services.AddScoped<IUserUniquenessValidationService, UserUniquenessValidationService>();
        builder.Services.AddScoped<IUserCreationService, UserCreationService>();

        // HttpContext accessor for audit logging
        builder.Services.AddHttpContextAccessor();

        var app = builder.Build();

        if (!OpenApiExportMode.IsEnabled)
        {
            var fiskalyHost = app.Services.GetRequiredService<IOptions<FiskalyOptions>>().Value.BaseUrl;
            var deHost = app.Services.GetRequiredService<IOptions<KassenSicherheitOptions>>().Value.ApiBaseUrl;
            app.Logger.LogInformation(
                "Fiskaly AT host = {FiskalyHost}; KassenSicherheit DE host = {KassenSicherheitHost}",
                string.IsNullOrWhiteSpace(fiskalyHost) ? "(unset)" : fiskalyHost,
                string.IsNullOrWhiteSpace(deHost) ? "(unset)" : deHost);
        }

        QuestPDF.Settings.License = LicenseType.Community;
        // QuestPDF 2026.9 throws when a family or glyph is missing and no longer reads system fonts.
        // Match the test fallback: missing faces render with the bundled Lato face.
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;

        // Swashbuckle CLI calls SwaggerHostFactory.CreateHost() and never runs RunAsync; without mapped endpoints
        // the API explorer yields an empty document. Only the tooling path registers the minimal endpoint graph.
        if (OpenApiExportMode.IsEnabled)
        {
            app.MapControllers();
            app.MapMetrics();
            app.MapGet("/", () => "Kasse API is running!");
            // Cheap liveness aliases (HealthController also exposes /api/health/live â€” do not duplicate that route).
            app.MapGet("/health", () => "OK").DisableRateLimiting();
            app.MapGet("/health/live", () => "OK").DisableRateLimiting();
        }

        return app;
    }

    private static string RequireMandatoryNonEmpty(IConfiguration configuration, string key, int minLength = 1)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length < minLength)
        {
            var envKey = key.Replace(":", "__", StringComparison.Ordinal);
            throw new InvalidOperationException(
                $"Missing or invalid required configuration: {key}. Set user secrets or environment variable {envKey}. See backend/CONFIGURATION.md.");
        }

        return value.Trim();
    }

    /// <summary>
    /// <see cref="IdentityBuilder"/> registers <see cref="PasswordValidator{TUser}"/> via TryAdd;
    /// remove it so only <see cref="Validators.RegkassePasswordValidator{TUser}"/> runs (no duplicate errors).
    /// </summary>
    private static void ReplaceDefaultPasswordValidator(IServiceCollection services)
    {
        var defaults = services
            .Where(d =>
                d.ServiceType == typeof(IPasswordValidator<ApplicationUser>)
                && d.ImplementationType == typeof(PasswordValidator<ApplicationUser>))
            .ToList();
        foreach (var descriptor in defaults)
            services.Remove(descriptor);
    }

    public static async Task RunAsync(WebApplication app)
    {
        FinanzOnlineTransportStartupDiagnostics.LogTransportModesAtStartup(app.Services);

        // Diagnostic: log which database the API actually uses (runtime resolution; env vars can override appsettings)
        var connStr = app.Configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrEmpty(connStr))
        {
            var masked = ConnectionStringMasking.Mask(connStr);
            Console.WriteLine($"[DbDiagnostic] Resolved DefaultConnection (masked): {masked}");
        }
        else
        {
            Console.WriteLine("[DbDiagnostic] DefaultConnection is null or empty.");
        }

        // Startup bootstrap: migration, migration gate, roles, users, demo data, product seed, guest customer
        if (!OpenApiExportMode.IsEnabled)
        {
            using (var scope = app.Services.CreateScope())
            {
                try
                {
                    await StartupBootstrapRunner.RunAsync(scope.ServiceProvider);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Fatal startup bootstrap error: {ex.Message}");
                    throw;
                }
            }
        }

        // Port ayarÄ±nÄ± sadece development ortamÄ±nda zorla.
        if (app.Environment.IsDevelopment())
        {
            var devListenPort = GetDevelopmentHttpListenPort(app.Configuration);
            app.Urls.Clear();
            app.Urls.Add($"http://localhost:{devListenPort}");
        }

        // Capture unhandled exceptions for Sentry, then rethrow so response bodies stay unchanged.
        app.UseMiddleware<SentryExceptionCaptureMiddleware>();

        // Real client IP behind a proxy/load balancer — must run before the rate limiter partitions by IP.
        app.UseForwardedHeaders(new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
        });

        // Middleware pipeline â€” Swagger UI at /swagger (JSON at /swagger/v1/swagger.json).
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI(c =>
            {
                c.SwaggerEndpoint("/swagger/v1/swagger.json", "Kasse API v1");
                c.RoutePrefix = "swagger";
            });
        }

        if (!app.Environment.IsDevelopment())
        {
            // HSTS is set by SecurityHeadersMiddleware (Production only; skipped in Staging).
            app.UseHttpsRedirection();
        }

        // Compress JSON/API responses when the client sends Accept-Encoding (before body-writing middleware).
        // No explicit UseRouting() in this host (ASP.NET Core 6+ endpoint routing); place early in the pipeline.
        app.UseResponseCompression();

        // Security headers on every response (HSTS only outside Development/Staging).
        app.UseMiddleware<KasseAPI_Final.Middleware.SecurityHeadersMiddleware>();
        app.UseCors(CorsPolicyName);

        // API request metrics (Prometheus): early so duration/active include most of the pipeline.
        // Skips /metrics, health, and swagger to keep scrape/liveness noise out of api_* series.
        var monitoringOptions = app.Configuration.GetSection(MonitoringOptions.SectionName).Get<MonitoringOptions>()
            ?? new MonitoringOptions();
        var prometheusEnabled = monitoringOptions.Enabled && monitoringOptions.Prometheus.Enabled;
        if (monitoringOptions.Enabled)
            app.UseMiddleware<KasseAPI_Final.Middleware.MetricsMiddleware>();
        if (prometheusEnabled)
        {
            app.UseMiddleware<KasseAPI_Final.Middleware.PrometheusMetricsAccessMiddleware>();
            var metricsPath = string.IsNullOrWhiteSpace(monitoringOptions.MetricsEndpoint)
                ? "/metrics"
                : monitoringOptions.MetricsEndpoint.Trim();
            app.UseMetricServer(url: metricsPath);
        }

        app.UseMiddleware<KasseAPI_Final.Middleware.LanguageMiddleware>();
        // CorrelationId: propagate from request (X-Correlation-Id) or generate; required for audit traceability
        app.UseMiddleware<KasseAPI_Final.Middleware.CorrelationIdMiddleware>();

        // Global rate limiting (non-breaking): Production-only when RateLimiting:Enabled; skips health/swagger/metrics.
        // Placed before auth/tenant work so excess traffic is rejected early (after ForwardedHeaders for real client IP).
        app.UseMiddleware<KasseAPI_Final.Middleware.RateLimitingMiddleware>();

        // CSRF (double-submit) â†’ TenantResolution â†’ Auth â†’ TenantContext â†’ Validation â†’ License â†’ Authorization.
        // CSRF stays before Resolution (no tenant dependency; fail cheap). License stays after Context so mandant lockdown sees JWT tenant.
        app.UseMiddleware<CsrfMiddleware>();

        // Pre-auth host/dev header â†’ Guid on ICurrentTenantAccessor (JWT tenant_id binds after auth in Production).
        app.UseMiddleware<KasseAPI_Final.Middleware.TenantResolutionMiddleware>();
        // TenantValidationMiddleware is registered after TenantContextMiddleware (below) so JWT tenant_id
        // and Development X-Tenant-Id overrides are applied before fail-closed validation runs.

        // Public GET for product images saved by admin upload (anonymous; unguessable file names).
        var productMediaOpts = app.Services.GetRequiredService<IOptions<ProductMediaOptions>>().Value;
        var webHostEnv = app.Services.GetRequiredService<IWebHostEnvironment>();
        var productMediaRoot = Path.Combine(webHostEnv.ContentRootPath, productMediaOpts.RootRelativeDirectory);
        Directory.CreateDirectory(productMediaRoot);
        var productMediaRequestPath = productMediaOpts.PublicUrlPathPrefix.TrimEnd('/');
        var normalizedMediaRequestPath = productMediaRequestPath.StartsWith('/')
            ? productMediaRequestPath
            : "/" + productMediaRequestPath;
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(productMediaRoot),
            RequestPath = normalizedMediaRequestPath,
            OnPrepareResponse = ctx =>
            {
                ctx.Context.Response.Headers.CacheControl = "public,max-age=86400";
            }
        });

        // Public GET for one-click generated tenant websites / PWAs (anonymous; slug-scoped paths).
        var websiteOpts = app.Services.GetRequiredService<IOptions<WebsiteGeneratorOptions>>().Value;
        var websiteRoot = Path.Combine(webHostEnv.ContentRootPath, websiteOpts.RootRelativeDirectory);
        Directory.CreateDirectory(websiteRoot);
        var websiteRequestPath = websiteOpts.PublicUrlPathPrefix.TrimEnd('/');
        var normalizedWebsiteRequestPath = websiteRequestPath.StartsWith('/')
            ? websiteRequestPath
            : "/" + websiteRequestPath;
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(websiteRoot),
            RequestPath = normalizedWebsiteRequestPath,
            OnPrepareResponse = ctx =>
            {
                ctx.Context.Response.Headers.CacheControl = "public,max-age=300";
            }
        });

        // Authentication ve Authorization middleware
        // Revoked access tokens (logout blacklist) â€” before JWT principal is established.
        app.UseMiddleware<KasseAPI_Final.Middleware.TokenValidationMiddleware>();
        app.UseAuthentication();
        app.UseMiddleware<KasseAPI_Final.Middleware.TenantContextMiddleware>();
        // Push Tenant/User/Role/CorrelationId into logging scopes for subsequent middleware + controllers.
        app.UseMiddleware<KasseAPI_Final.Middleware.RequestLoggingScopeMiddleware>();
        // Fail-closed: tenant-scoped API paths return 404 when ICurrentTenantAccessor.TenantId is unset.
        app.UseMiddleware<KasseAPI_Final.Middleware.TenantValidationMiddleware>();
        app.UseMiddleware<KasseAPI_Final.Middleware.SessionActivityMiddleware>();
        // FA mandant lockdown (read-only + renewal / data-management) before broader tenant operational gates.
        app.UseMiddleware<KasseAPI_Final.Middleware.LicenseLockdownMiddleware>();
        app.UseMiddleware<KasseAPI_Final.Middleware.TenantOperationalGateMiddleware>();
        app.UseMiddleware<KasseAPI_Final.Middleware.LicenseMiddleware>();
        app.UseMiddleware<KasseAPI_Final.Middleware.MaintenanceMiddleware>();
        app.UseAuthorization();
        // After authentication so the api partition can read HttpContext.User; after routing so
        // [EnableRateLimiting] endpoint metadata is available.
        app.UseRateLimiter();
        app.UseMiddleware<KasseAPI_Final.Middleware.PosPinGateMiddleware>();
        if (!app.Environment.IsDevelopment() && !OpenApiExportMode.IsEnabled)
        {
            app.UseElmah();
        }
        app.UseMiddleware<KasseAPI_Final.Middleware.MustChangePasswordMiddleware>();

        // Payment Security Middleware
        app.UseMiddleware<KasseAPI_Final.Middleware.PaymentSecurityMiddleware>();

        // Critical admin actions (2FA / SuperAdmin approval header) — gated by CriticalActions:Enabled
        app.UseMiddleware<KasseAPI_Final.Middleware.CriticalActionMiddleware>();
        // Tenant operation quotas (bulk delete / create / export…) — gated by TenantOperationLimits:Enabled
        app.UseMiddleware<KasseAPI_Final.Middleware.OperationLimitMiddleware>();

        if (OpenApiExportMode.IsEnabled)
        {
            // CreateWebApplication (OpenAPI / integration-test host) already mapped controllers, metrics, and liveness probes.
            app.MapHub<DemoImportProgressHub>("/hubs/demo-import-progress");
            app.MapHub<FiskalyOperationStatusHub>(FiskalyOperationStatusHub.HubPath);
            app.MapHub<KasseAPI_Final.Hubs.KitchenHub>(KasseAPI_Final.Hubs.KitchenHub.HubPath);
        }
        else
        {
            app.MapControllers();
            app.MapHub<DemoImportProgressHub>("/hubs/demo-import-progress");
            app.MapHub<FiskalyOperationStatusHub>(FiskalyOperationStatusHub.HubPath);
            app.MapHub<KasseAPI_Final.Hubs.KitchenHub>(KasseAPI_Final.Hubs.KitchenHub.HubPath);

            // Prometheus /metrics endpoint for scraping (Grafana dashboards)
            if (prometheusEnabled)
                app.MapMetrics(string.IsNullOrWhiteSpace(monitoringOptions.MetricsEndpoint)
                    ? "/metrics"
                    : monitoringOptions.MetricsEndpoint.Trim());

            // Test endpoint
            app.MapGet("/", () => "Kasse API is running!");
            // Liveness (no dependency I/O). Dependency probes: HealthController (/api/health, /ready, /live)
            // and MapHealthChecks aliases below for orchestrators that prefer /health/*.
            // Ready = database + fiscal config (TSE lock + FinanzOnline simulation gate); not device TSE/NTP.
            app.MapGet("/health", () => Results.Text("OK")).AllowAnonymous().DisableRateLimiting();
            app.MapGet("/health/live", () => Results.Text("OK")).AllowAnonymous().DisableRateLimiting();
            app.MapHealthChecks("/health/ready", new HealthCheckOptions
            {
                Predicate = check => check.Tags.Contains(DatabaseHealthCheck.ReadyTag),
                AllowCachingResponses = false,
                ResponseWriter = HealthCheckJsonResponse.WriteAsync,
                ResultStatusCodes =
        {
            [HealthStatus.Healthy] = StatusCodes.Status200OK,
            [HealthStatus.Degraded] = StatusCodes.Status200OK,
            [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
        },
            }).AllowAnonymous();
        }

        app.MapGet("/health/finanzonline", (IServiceProvider services) =>
            Results.Json(FinanzOnlineReadinessEvaluator.EvaluateFromRootServices(services)))
            .AllowAnonymous();
        app.MapHealthChecks("/health/finanzonline/mode", new HealthCheckOptions
        {
            Predicate = check => check.Name == FinanzOnlineHealthCheck.Name,
            AllowCachingResponses = false,
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status200OK,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
        }).AllowAnonymous();
        app.MapHealthChecks("/health/backup/mode", new HealthCheckOptions
        {
            Predicate = check => check.Name == "backup",
            AllowCachingResponses = false,
        }).AllowAnonymous();
        app.MapHealthChecks("/health/fiskaly", new HealthCheckOptions
        {
            Predicate = check => check.Name == FiskalyTseHealthCheck.Name,
            AllowCachingResponses = false,
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status200OK,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
        }).AllowAnonymous();
        app.MapHealthChecks("/health/tse/mode", new HealthCheckOptions
        {
            Predicate = check => check.Name == TseFiscalConfigHealthCheck.Name,
            AllowCachingResponses = false,
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status200OK,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
        }).AllowAnonymous();
        app.MapHealthChecks("/health/elmah", new HealthCheckOptions
        {
            Predicate = check => check.Name == "elmah",
            AllowCachingResponses = false,
        }).AllowAnonymous();
        app.MapHealthChecks("/health/migrations", new HealthCheckOptions
        {
            Predicate = check => check.Name == EfMigrationsHealthCheck.Name,
            AllowCachingResponses = false,
            ResponseWriter = HealthCheckJsonResponse.WriteAsync,
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status200OK,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
        }).AllowAnonymous();
        app.MapGet("/api/health/license", async (
            ILicenseService lic,
            ILicenseReminderNotificationStore licenseReminders,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var result = await LicenseHealthProbe
                .CheckAsync(lic, licenseReminders, db, cancellationToken)
                .ConfigureAwait(false);
            return result.Status == LicenseHealthProbe.Unhealthy
                ? Results.Json(result, statusCode: StatusCodes.Status503ServiceUnavailable)
                : Results.Json(result);
        }).AllowAnonymous();
        app.MapGet("/health/auth-schema", async (AppDbContext db) =>
        {
            static async Task<bool> TableExistsAsync(AppDbContext context, string tableName)
            {
                var conn = context.Database.GetDbConnection();
                if (conn.State != System.Data.ConnectionState.Open)
                    await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "select to_regclass(@t) is not null";
                var p = cmd.CreateParameter();
                p.ParameterName = "@t";
                p.Value = tableName;
                cmd.Parameters.Add(p);
                var result = await cmd.ExecuteScalarAsync();
                return result is bool b && b;
            }

            var hasAuthSessions = await TableExistsAsync(db, "public.auth_sessions");
            var hasRefreshTokens = await TableExistsAsync(db, "public.refresh_tokens");
            if (!hasAuthSessions || !hasRefreshTokens)
            {
                return Results.Problem(
                    title: "Auth schema not ready",
                    detail: $"auth_sessions={hasAuthSessions}, refresh_tokens={hasRefreshTokens}",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            return Results.Ok(new
            {
                status = "ok",
                authSessions = hasAuthSessions,
                refreshTokens = hasRefreshTokens
            });
        });

        var devPortForBanner = GetDevelopmentHttpListenPort(app.Configuration);
        Console.WriteLine("=== KASSE API STARTED ===");
        Console.WriteLine($"=== LOCALHOST: http://localhost:{devPortForBanner} ===");
        Console.WriteLine($"=== NETWORK: http://0.0.0.0:{devPortForBanner} ===");
        Console.WriteLine($"=== LOCAL IP: http://192.168.1.2:{devPortForBanner} ===");
        Console.WriteLine($"=== SWAGGER: http://localhost:{devPortForBanner}/swagger ===");

        BackupStartupDiagnostics.LogAtStartup(app.Services);

        await app.RunAsync();
    }
}


