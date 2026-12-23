using System.Text;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace KasseAPI_Final.Tests;

/// <summary>
/// HTTP pipeline host for POS critical-flow integration tests.
/// Defaults to EF InMemory. Pass a PostgreSQL connection string for fiscal payment / TSE signing.
/// </summary>
public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    internal const string TenantSlug = "pos-http";
    internal const string CashierEmail = "cashier-http@test.com";
    internal const string KitchenEmail = "kitchen-http@test.com";
    internal const string ManagerEmail = "manager-http@test.com";
    internal const string Password = "TestPass123!";
    internal const string JwtIssuer = "OpenApiExport";
    internal const string JwtAudience = "OpenApiExport";
    internal const decimal ProductPrice = 6.90m;

    internal static readonly Guid TenantId = Guid.Parse("a0b0c0d0-1111-2222-3333-444444444444");
    internal static readonly Guid CategoryId = Guid.Parse("a0b0c0d0-1111-2222-3333-555555555555");
    internal static readonly Guid ProductId = Guid.Parse("a0b0c0d0-1111-2222-3333-666666666666");
    internal static readonly Guid CustomerId = Guid.Parse("a0b0c0d0-1111-2222-3333-777777777777");
    internal static readonly Guid CashRegisterId = Guid.Parse("a0b0c0d0-1111-2222-3333-888888888888");

    internal const string CashierUserId = "pos-http-cashier";
    internal const string KitchenUserId = "pos-http-kitchen";
    internal const string ManagerUserId = "pos-http-manager";

    private static readonly string JwtSecretKey = new string('x', 32);

    private readonly string? _postgresConnectionString;
    private readonly string _databaseName = $"CriticalFlows_{Guid.NewGuid():N}";
    private readonly string? _previousOpenApiExportFlag;
    private readonly string? _previousInMemoryDbName;
    private readonly bool _enableRateLimitingInTests;
    private readonly int _rateLimitAuthWindowSeconds;

    public CustomWebApplicationFactory()
        : this(postgresConnectionString: null)
    {
    }

    internal static CustomWebApplicationFactory CreatePostgreSql(string postgresConnectionString) =>
        new(postgresConnectionString);

    internal static CustomWebApplicationFactory CreateWithRateLimiting(int authWindowSeconds = 60) =>
        new(postgresConnectionString: null, enableRateLimitingInTests: true, rateLimitAuthWindowSeconds: authWindowSeconds);

    private CustomWebApplicationFactory(
        string? postgresConnectionString,
        bool enableRateLimitingInTests = false,
        int rateLimitAuthWindowSeconds = 60)
    {
        _postgresConnectionString = string.IsNullOrWhiteSpace(postgresConnectionString)
            ? null
            : postgresConnectionString.Trim();
        _enableRateLimitingInTests = enableRateLimitingInTests;
        _rateLimitAuthWindowSeconds = rateLimitAuthWindowSeconds > 0 ? rateLimitAuthWindowSeconds : 60;
        _previousOpenApiExportFlag = Environment.GetEnvironmentVariable(OpenApiExportMode.EnvironmentVariableName);
        _previousInMemoryDbName = Environment.GetEnvironmentVariable(OpenApiExportMode.IntegrationTestInMemoryDatabaseEnvironmentVariable);
        Environment.SetEnvironmentVariable(OpenApiExportMode.EnvironmentVariableName, "true");
        Environment.SetEnvironmentVariable(
            OpenApiExportMode.IntegrationTestInMemoryDatabaseEnvironmentVariable,
            _postgresConnectionString is null ? _databaseName : null);
    }

    public bool UsesPostgreSql => _postgresConnectionString is not null;

    protected override void Dispose(bool disposing)
    {
        Environment.SetEnvironmentVariable(OpenApiExportMode.EnvironmentVariableName, _previousOpenApiExportFlag);
        Environment.SetEnvironmentVariable(OpenApiExportMode.IntegrationTestInMemoryDatabaseEnvironmentVariable, _previousInMemoryDbName);
        base.Dispose(disposing);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);

        builder.ConfigureAppConfiguration((_, config) =>
        {
            var values = new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _postgresConnectionString
                    ?? "Host=127.0.0.1;Database=unused;Username=u;Password=p",
                ["JwtSettings:SecretKey"] = JwtSecretKey,
                ["JwtSettings:Issuer"] = JwtIssuer,
                ["JwtSettings:Audience"] = JwtAudience,
                ["Cors:AllowedOrigins:0"] = "https://test.local",
                ["NtpSettings:Enabled"] = "false",
                ["Tse:TseMode"] = "Demo",
                ["Tse:Mode"] = "Fake",
                ["Tse:Provider"] = "fake",
                ["FinanzOnline:Mode"] = "Simulation",
                ["Csrf:Enabled"] = "false",
                ["RateLimiting:Enabled"] = _enableRateLimitingInTests ? "true" : "false",
                ["RateLimiting:EnableInTests"] = _enableRateLimitingInTests ? "true" : "false",
                ["RateLimiting:Limit"] = "100",
                ["RateLimiting:WindowSeconds"] = _rateLimitAuthWindowSeconds.ToString(),
                ["RateLimiting:AuthPermitLimit"] = "5",
                ["RateLimiting:AuthWindowSeconds"] = _rateLimitAuthWindowSeconds.ToString(),
            };
            config.AddInMemoryCollection(values);
        });

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.TokenValidationParameters.IssuerSigningKey =
                    new SymmetricSecurityKey(Encoding.ASCII.GetBytes(JwtSecretKey));
                options.TokenValidationParameters.ValidIssuer = JwtIssuer;
                options.TokenValidationParameters.ValidAudience = JwtAudience;
            });

            if (_postgresConnectionString is not null)
                ReplaceWithPostgreSql(services, _postgresConnectionString);
        });
    }

    private static void ReplaceWithPostgreSql(IServiceCollection services, string connectionString)
    {
        services.RemoveAll<AppDbContext>();
        services.RemoveAll<DbContextOptions<AppDbContext>>();
        services.RemoveAll<IDbContextFactory<AppDbContext>>();

        services.AddDbContext<AppDbContext>((_, options) =>
        {
            options.UseNpgsql(connectionString);
            options.AddInterceptors(NpgsqlTimestamptzUtcParameterInterceptor.Instance);
            options.ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
        }, ServiceLifetime.Scoped, ServiceLifetime.Scoped);

        services.AddDbContextFactory<AppDbContext>((_, options) =>
        {
            options.UseNpgsql(connectionString);
            options.AddInterceptors(NpgsqlTimestamptzUtcParameterInterceptor.Instance);
            options.ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
        }, ServiceLifetime.Scoped);
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        using var scope = host.Services.CreateScope();
        SeedAsync(scope.ServiceProvider).GetAwaiter().GetResult();

        return host;
    }

    public HttpClient CreateTenantClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri($"https://{TenantSlug}.regkasse.local"),
            AllowAutoRedirect = false,
        });

    private async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AppDbContext>();
        if (_postgresConnectionString is not null)
            await db.Database.MigrateAsync().ConfigureAwait(false);
        else
            await db.Database.EnsureCreatedAsync().ConfigureAwait(false);

        if (await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == TenantId).ConfigureAwait(false))
            return;

        var now = DateTime.UtcNow;
        if (!await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == SystemTenantIds.Platform).ConfigureAwait(false))
        {
            db.Tenants.Add(new Tenant
            {
                Id = SystemTenantIds.Platform,
                Name = "Platform",
                Slug = SystemTenantIds.PlatformSlug,
                Status = TenantStatuses.Active,
                IsActive = true,
                CreatedAt = now,
                LicenseValidUntilUtc = now.AddYears(1),
            });
        }

        db.Tenants.Add(new Tenant
        {
            Id = TenantId,
            Name = "POS HTTP Tenant",
            Slug = TenantSlug,
            Status = TenantStatuses.Active,
            IsActive = true,
            CreatedAt = now,
            LicenseValidUntilUtc = now.AddYears(1),
        });

        var taxGroupId = TenantTestDoubles.EnsureTaxGroup(db, TenantId);
        db.Categories.Add(new Category
        {
            Id = CategoryId,
            TenantId = TenantId,
            Name = "Speisen",
            VatRate = 10m,
        });
        db.Products.Add(new Product
        {
            Id = ProductId,
            TenantId = TenantId,
            Name = "Doener",
            Description = "-",
            Price = ProductPrice,
            CategoryId = CategoryId,
            TaxGroupId = taxGroupId,
            Category = "Speisen",
            StockQuantity = 1000,
            MinStockLevel = 0,
            Unit = "Stk",
            TaxType = TaxTypes.Reduced,
            TaxRate = TaxTypes.GetTaxRate(TaxTypes.Reduced),
            Barcode = "pos-http-doener",
            IsFiscalCompliant = true,
            IsTaxable = true,
            RksvProductType = RksvProductTypes.Standard,
            IsActive = true,
        });
        db.Customers.Add(new Customer
        {
            Id = CustomerId,
            TenantId = TenantId,
            Name = "HTTP Guest",
            Email = "guest-http@test.com",
            Phone = "1",
            IsActive = true,
        });
        db.Customers.Add(new Customer
        {
            Id = KasseAPI_Final.Constants.WalkInCustomerConstants.GuestCustomerId,
            TenantId = TenantId,
            Name = "Gast",
            Email = "walkin-http@test.com",
            Phone = "0",
            IsActive = true,
            IsSystem = true,
        });
        db.CashRegisters.Add(new CashRegister
        {
            Id = CashRegisterId,
            TenantId = TenantId,
            RegisterNumber = "K-HTTP-01",
            Location = "Test",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = now,
            Status = RegisterStatus.Open,
            CreatedAt = now,
            IsActive = true,
        });
        db.CompanySettings.Add(new CompanySettings
        {
            TenantId = TenantId,
            CompanyName = "POS HTTP GmbH",
            CompanyAddress = "Teststrasse 1, 1010 Wien",
            CompanyTaxNumber = "ATU12345678",
            Currency = "EUR",
            Country = "AT",
            BusinessHours = new Dictionary<string, string>(),
        });

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { Roles.Cashier, Roles.Kitchen, Roles.Manager })
        {
            if (!await roleManager.RoleExistsAsync(role).ConfigureAwait(false))
                await roleManager.CreateAsync(new IdentityRole(role)).ConfigureAwait(false);
        }

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        await CreateUserAsync(userManager, CashierUserId, CashierEmail, Roles.Cashier, "CASH-HTTP", now)
            .ConfigureAwait(false);
        await CreateUserAsync(userManager, KitchenUserId, KitchenEmail, Roles.Kitchen, "KIT-HTTP", now)
            .ConfigureAwait(false);
        await CreateUserAsync(userManager, ManagerUserId, ManagerEmail, Roles.Manager, "MGR-HTTP", now)
            .ConfigureAwait(false);

        var register = await db.CashRegisters.IgnoreQueryFilters()
            .SingleAsync(r => r.Id == CashRegisterId)
            .ConfigureAwait(false);
        register.CurrentUserId = CashierUserId;

        db.UserTenantMemberships.AddRange(
            new UserTenantMembership
            {
                UserId = CashierUserId,
                TenantId = TenantId,
                IsActive = true,
                IsOwner = true,
                CreatedAtUtc = now,
            },
            new UserTenantMembership
            {
                UserId = KitchenUserId,
                TenantId = TenantId,
                IsActive = true,
                CreatedAtUtc = now,
            },
            new UserTenantMembership
            {
                UserId = ManagerUserId,
                TenantId = TenantId,
                IsActive = true,
                CreatedAtUtc = now,
            });

        await db.SaveChangesAsync().ConfigureAwait(false);
    }

    private static async Task CreateUserAsync(
        UserManager<ApplicationUser> userManager,
        string id,
        string email,
        string role,
        string employeeNumber,
        DateTime now)
    {
        var user = new ApplicationUser
        {
            Id = id,
            UserName = email,
            Email = email,
            FirstName = role,
            LastName = "Http",
            Role = role,
            EmployeeNumber = employeeNumber,
            IsActive = true,
            EmailConfirmed = true,
            CreatedAt = now,
            MustChangePasswordOnNextLogin = false,
        };

        var create = await userManager.CreateAsync(user, Password).ConfigureAwait(false);
        if (!create.Succeeded)
        {
            throw new InvalidOperationException(
                "POS HTTP seed failed: " + string.Join("; ", create.Errors.Select(e => e.Description)));
        }

        await userManager.AddToRoleAsync(user, role).ConfigureAwait(false);
    }
}
