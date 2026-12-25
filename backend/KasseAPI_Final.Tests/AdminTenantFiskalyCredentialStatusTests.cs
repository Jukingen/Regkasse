using System.Runtime.CompilerServices;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Enums;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.AdminCashRegisters;
using KasseAPI_Final.Services.AdminTenants;
using KasseAPI_Final.Services.Tenancy;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class AdminTenantFiskalyCredentialStatusTests
{
    private static readonly ConditionalWeakTable<AppDbContext, IServiceScopeFactory> DbScopeFactories = new();

    private static AppDbContext CreateDb()
    {
        var dbName = $"AdminTenantFiskalyStatus_{Guid.NewGuid():N}";
        var accessor = NullCurrentTenantAccessor.Instance;
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var db = new AppDbContext(options, accessor);

        var services = new ServiceCollection();
        services.AddSingleton<ICurrentTenantAccessor>(accessor);
        services.AddDbContextFactory<AppDbContext>(builder =>
            builder
                .UseInMemoryDatabase(dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        DbScopeFactories.Add(db, services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
        return db;
    }

    private static IServiceScopeFactory CreateScopeFactoryForDb(AppDbContext db)
    {
        if (DbScopeFactories.TryGetValue(db, out var scopeFactory))
            return scopeFactory;

        throw new InvalidOperationException("CreateDb() must be used before wiring TenantDeletionService for tests.");
    }

    private static UserManager<ApplicationUser> CreateUserManagerStub()
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        return new UserManager<ApplicationUser>(
            store.Object,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(),
            new List<IUserValidator<ApplicationUser>>(),
            new List<IPasswordValidator<ApplicationUser>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            null!,
            Mock.Of<ILogger<UserManager<ApplicationUser>>>());
    }

    private static IConfiguration CreateConfiguration(bool fiskalyEnabled) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fiskaly:Enabled"] = fiskalyEnabled ? "true" : "false",
            })
            .Build();

    private static AdminTenantService CreateService(AppDbContext db, bool fiskalyEnabled)
    {
        var audit = Mock.Of<IAuditLogService>();
        var tenantDeletion = new TenantDeletionService(
            CreateScopeFactoryForDb(db),
            new TenantHardDeletePolicy(
                Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Development),
                Options.Create(new TenantDeletionOptions())));
        var tenantLifecycle = new TenantService(db, audit, tenantDeletion, Mock.Of<ILogger<TenantService>>());

        return new AdminTenantService(
            db,
            CreateUserManagerStub(),
            Mock.Of<ITokenClaimsService>(),
            Mock.Of<IRefreshTokenService>(),
            Mock.Of<IJwtAccessTokenIssuer>(),
            Options.Create(new AuthOptions()),
            Mock.Of<ITenantOnboardingService>(),
            tenantLifecycle,
            tenantDeletion,
            Mock.Of<ICashRegisterDecommissionService>(),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
            NullCurrentTenantAccessor.Instance,
            Mock.Of<ILogger<AdminTenantService>>(),
            configuration: CreateConfiguration(fiskalyEnabled));
    }

    private static Tenant SeedTenant(AppDbContext db, string slug)
    {
        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            Name = slug,
            Slug = slug,
            Status = TenantStatuses.Active,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };
        db.Tenants.Add(tenant);
        return tenant;
    }

    private static void SeedCompanySettings(AppDbContext db, Guid tenantId, string country)
    {
        db.CompanySettings.Add(new CompanySettings
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CompanyName = "Demo GmbH",
            CompanyAddress = "Wien 1",
            CompanyTaxNumber = country == "DE" ? "DE123456789" : "ATU12345678",
            Currency = "EUR",
            Country = country,
            VatRegime = country == "DE" ? VatRegime.DE_USTG_STANDARD : VatRegime.AT_RKSV_STANDARD,
            Language = "de",
            TimeZone = "Europe/Vienna",
            DateFormat = "dd.MM.yyyy",
            TimeFormat = "HH:mm",
            TaxCalculationMethod = "inclusive",
            InvoiceNumbering = "INV-{yyyy}-{seq}",
            ReceiptNumbering = "R-{seq}",
            DefaultPaymentMethod = "Cash",
            BusinessHours = new Dictionary<string, string>(),
            WorkingHours = WorkingHoursSettings.CreateDefault(),
            CreatedAt = DateTime.UtcNow,
            IsActive = true,
        });
    }

    private static void SeedActiveCredential(AppDbContext db, Guid tenantId)
    {
        db.TenantFiskalyCredentials.Add(new TenantFiskalyCredential
        {
            TenantId = tenantId,
            ApiKeyProtected = "protected-key",
            ApiSecretProtected = "protected-secret",
            ApiKeyHint = "abcd",
            ScuId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
            Environment = "TEST",
            CreatedAt = DateTime.UtcNow,
            IsActive = true,
        });
    }

    private static async Task AssertStatusAsync(AppDbContext db, Guid tenantId, bool fiskalyEnabled, string? expected)
    {
        var service = CreateService(db, fiskalyEnabled);
        var listItem = Assert.Single(await service.ListAsync(includeDeleted: false), row => row.Id == tenantId);
        Assert.Equal(expected, listItem.FiskalyCredentialStatus);

        var detail = await service.GetByIdAsync(tenantId);
        Assert.NotNull(detail);
        Assert.Equal(expected, detail!.FiskalyCredentialStatus);
    }

    [Fact]
    public async Task ListAndGetById_AtFiskalyEnabledWithActiveCredential_ReturnsPresent()
    {
        await using var db = CreateDb();
        var tenant = SeedTenant(db, "at-present");
        SeedCompanySettings(db, tenant.Id, "AT");
        SeedActiveCredential(db, tenant.Id);
        await db.SaveChangesAsync();

        await AssertStatusAsync(db, tenant.Id, fiskalyEnabled: true, expected: "present");
    }

    [Fact]
    public async Task ListAndGetById_AtFiskalyEnabledWithoutActiveCredential_ReturnsMissing()
    {
        await using var db = CreateDb();
        var tenant = SeedTenant(db, "at-missing");
        SeedCompanySettings(db, tenant.Id, "AT");
        await db.SaveChangesAsync();

        await AssertStatusAsync(db, tenant.Id, fiskalyEnabled: true, expected: "missing");
    }

    [Fact]
    public async Task ListAndGetById_AtFiskalyDisabled_ReturnsNull()
    {
        await using var db = CreateDb();
        var tenant = SeedTenant(db, "at-disabled");
        SeedCompanySettings(db, tenant.Id, "AT");
        await db.SaveChangesAsync();

        await AssertStatusAsync(db, tenant.Id, fiskalyEnabled: false, expected: null);
    }

    [Fact]
    public async Task ListAndGetById_DeFiskalyEnabledWithActiveCredential_ReturnsNull()
    {
        await using var db = CreateDb();
        var tenant = SeedTenant(db, "de-present");
        SeedCompanySettings(db, tenant.Id, "DE");
        SeedActiveCredential(db, tenant.Id);
        await db.SaveChangesAsync();

        await AssertStatusAsync(db, tenant.Id, fiskalyEnabled: true, expected: null);
    }
}
