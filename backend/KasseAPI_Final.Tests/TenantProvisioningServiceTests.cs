using KasseAPI_Final.Authorization;
using KasseAPI_Final.Data;
using KasseAPI_Final.Helpers;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.DTOs;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.AdminTenants;
using KasseAPI_Final.Services.Countries;
using KasseAPI_Final.Services.Trial;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class TenantProvisioningServiceTests
{
    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tenant_provision_{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
    }

    private static ITrialService CreateTrialServiceStub(int defaultDays = 14)
    {
        var trial = new Mock<ITrialService>();
        trial.Setup(x => x.ResolveDurationDays(It.IsAny<int?>()))
            .Returns((int? requested) => requested is > 0 ? requested.Value : defaultDays);
        trial.Setup(x => x.ApplyTrialGrant(It.IsAny<Tenant>(), It.IsAny<int>(), It.IsAny<DateTime>()))
            .Callback<Tenant, int, DateTime>((tenant, days, now) =>
            {
                tenant.TrialStartedAtUtc = now;
                tenant.TrialEndsAtUtc = now.AddDays(days);
                tenant.TrialStatus = TrialStatuses.Active;
                tenant.LicenseKey = null;
                tenant.LicenseValidUntilUtc = tenant.TrialEndsAtUtc;
                tenant.UpdatedAt = now;
            });
        return trial.Object;
    }

    private static Mock<UserManager<ApplicationUser>> CreateUserManagerMock()
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        var mgr = new Mock<UserManager<ApplicationUser>>(
            store.Object,
            Microsoft.Extensions.Options.Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(),
            new List<IUserValidator<ApplicationUser>>(),
            new List<IPasswordValidator<ApplicationUser>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            null!,
            Mock.Of<ILogger<UserManager<ApplicationUser>>>());

        mgr.Setup(m => m.FindByEmailAsync(It.IsAny<string>())).ReturnsAsync((ApplicationUser?)null);
        mgr.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .ReturnsAsync(IdentityResult.Success)
            .Callback<ApplicationUser, string>((u, _) => u.Id = Guid.NewGuid().ToString("D"));
        mgr.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), Roles.Manager))
            .ReturnsAsync(IdentityResult.Success);

        return mgr;
    }

    [Fact]
    public void GenerateSecurePassword_MeetsIdentityRules()
    {
        var password = PasswordGenerator.GenerateSecurePassword(16);
        Assert.True(password.Length >= 12);
        Assert.Contains(password, c => char.IsLower(c));
        Assert.Contains(password, c => char.IsUpper(c));
        Assert.Contains(password, c => char.IsDigit(c));
        Assert.Contains(password, c => !char.IsLetterOrDigit(c));
    }

    [Fact]
    public async Task ProvisionAsync_CreatesRegisterCategoryProductsAndMembership()
    {
        await using var db = CreateDb();
        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            Name = "Cafe Demo",
            Slug = "cafe_demo",
            Status = TenantStatuses.Active,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var uniqueness = new Mock<IUserUniquenessValidationService>();
        uniqueness.Setup(x => x.IsEmailTakenByOtherUserAsync(It.IsAny<string?>(), It.IsAny<string?>()))
            .ReturnsAsync(false);

        var userManager = CreateUserManagerMock();
        var service = new TenantProvisioningService(
            db,
            userManager.Object,
            new UserTenantMembershipProvisioner(db),
            uniqueness.Object,
            Mock.Of<IDemoProductImportService>(),
            new PaymentMethodDefinitionBootstrapService(db),
            TseProvisioningTestDoubles.Successful(),
            CreateTrialServiceStub(),
            Mock.Of<ILogger<TenantProvisioningService>>());

        var (result, error) = await service.ProvisionAsync(tenant, null, null, grantTrialLicense: true);

        Assert.Null(error);
        Assert.NotNull(result);
        Assert.Equal("KASSE-001", result!.CashRegisterNumber);
        Assert.Equal("admin@cafe_demo.regkasse.at", result.AdminEmail);
        Assert.Equal(3, result.ProductIds.Count);

        var register = await db.CashRegisters.IgnoreQueryFilters().SingleAsync(r => r.TenantId == tenant.Id);
        Assert.Equal(RegisterStatus.Closed, register.Status);
        Assert.Equal("Hauptkasse", register.Location);

        var category = await db.Categories.IgnoreQueryFilters().SingleAsync(c => c.TenantId == tenant.Id);
        Assert.Equal("Allgemein", category.Name);

        var products = await db.Products.IgnoreQueryFilters().Where(p => p.TenantId == tenant.Id).ToListAsync();
        Assert.Equal(3, products.Count);
        Assert.All(products, p => Assert.False(string.IsNullOrWhiteSpace(p.Description)));

        var paymentMethods = await db.PaymentMethodDefinitions.IgnoreQueryFilters()
            .Where(p => p.CashRegisterId == register.Id)
            .ToListAsync();
        Assert.NotEmpty(paymentMethods);

        var membership = await db.UserTenantMemberships.IgnoreQueryFilters().SingleAsync(m => m.TenantId == tenant.Id);
        Assert.True(membership.IsActive);
        Assert.True(membership.IsOwner);
        Assert.Equal(result.AdminUserId, membership.UserId);

        userManager.Verify(
            m => m.CreateAsync(
                It.Is<ApplicationUser>(u =>
                    u.EmployeeNumber != null
                    && u.EmployeeNumber.Length <= 20
                    && u.EmployeeNumber != "ADMIN001"
                    && u.EmployeeNumber.StartsWith("A", StringComparison.Ordinal)),
                It.IsAny<string>()),
            Times.Once);

        var settings = await db.UserSettings.SingleAsync(s => s.UserId == result.AdminUserId);
        Assert.Equal(register.Id.ToString("D"), settings.CashRegisterId);

        Assert.True(result.TseProvisioned);

        var at = new CountryProfileRegistry().Default;
        var company = await db.CompanySettings.IgnoreQueryFilters()
            .SingleAsync(s => s.TenantId == tenant.Id);
        Assert.Equal(at.Code, company.Country);
        Assert.Equal(VatRegime.AT_RKSV_STANDARD, company.VatRegime);
        Assert.Equal(at.Currency, company.Currency);
        Assert.Equal(at.DefaultLocale, company.Language);
        Assert.Equal(at.DefaultTimeZone, company.TimeZone);

        var reloadedTenant = await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == tenant.Id);
        Assert.NotNull(reloadedTenant.LicenseValidUntilUtc);
        Assert.Equal(TrialStatuses.Active, reloadedTenant.TrialStatus);
        Assert.NotNull(reloadedTenant.TrialEndsAtUtc);
        Assert.NotNull(result.TrialLicenseValidUntilUtc);
    }

    [Fact]
    public async Task ProvisionAsync_UsesCustomCashRegisterNumber()
    {
        await using var db = CreateDb();
        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            Name = "Custom Register",
            Slug = "custom-reg",
            Status = TenantStatuses.Active,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var uniqueness = new Mock<IUserUniquenessValidationService>();
        uniqueness.Setup(x => x.IsEmailTakenByOtherUserAsync(It.IsAny<string?>(), It.IsAny<string?>()))
            .ReturnsAsync(false);

        var service = new TenantProvisioningService(
            db,
            CreateUserManagerMock().Object,
            new UserTenantMembershipProvisioner(db),
            uniqueness.Object,
            Mock.Of<IDemoProductImportService>(),
            new PaymentMethodDefinitionBootstrapService(db),
            TseProvisioningTestDoubles.Successful(),
            CreateTrialServiceStub(),
            Mock.Of<ILogger<TenantProvisioningService>>());

        var (result, error) = await service.ProvisionAsync(
            tenant,
            null,
            null,
            grantTrialLicense: false,
            importDemoMenu: false,
            cashRegisterNumber: "KASSE-007");

        Assert.Null(error);
        Assert.NotNull(result);
        Assert.Equal("KASSE-007", result!.CashRegisterNumber);

        var register = await db.CashRegisters.IgnoreQueryFilters().SingleAsync(r => r.TenantId == tenant.Id);
        Assert.Equal("KASSE-007", register.RegisterNumber);
    }

    [Fact]
    public async Task ProvisionAsync_ImportDemoMenu_UsesImportServiceInsteadOfGenericProducts()
    {
        await using var db = CreateDb();
        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            Name = "Pizzeria Demo",
            Slug = "pizzeria_demo",
            Status = TenantStatuses.Active,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var uniqueness = new Mock<IUserUniquenessValidationService>();
        uniqueness.Setup(x => x.IsEmailTakenByOtherUserAsync(It.IsAny<string?>(), It.IsAny<string?>()))
            .ReturnsAsync(false);

        var categoryId = Guid.NewGuid();
        var productIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        var importMock = new Mock<IDemoProductImportService>();
        importMock
            .Setup(s => s.ImportDemoProductsAsync(tenant.Id, It.IsAny<DemoImportRequest>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ImportResult
            {
                Success = true,
                Created = 2,
                CategoryIds = new List<Guid> { categoryId },
                ProductIds = productIds,
            });

        var service = new TenantProvisioningService(
            db,
            CreateUserManagerMock().Object,
            new UserTenantMembershipProvisioner(db),
            uniqueness.Object,
            importMock.Object,
            new PaymentMethodDefinitionBootstrapService(db),
            TseProvisioningTestDoubles.Successful(),
            CreateTrialServiceStub(),
            Mock.Of<ILogger<TenantProvisioningService>>());

        db.Categories.Add(new Category
        {
            Id = categoryId,
            TenantId = tenant.Id,
            Name = "Salate",
            SortOrder = 1,
            VatRate = 10m,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var (result, error) = await service.ProvisionAsync(
            tenant,
            null,
            null,
            grantTrialLicense: false,
            importDemoMenu: true);

        Assert.Null(error);
        Assert.NotNull(result);
        Assert.Equal(productIds, result!.ProductIds);
        importMock.Verify(
            s => s.ImportDemoProductsAsync(tenant.Id, It.IsAny<DemoImportRequest>(), null, It.IsAny<CancellationToken>()),
            Times.Once);

        var products = await db.Products.Where(p => p.TenantId == tenant.Id).ToListAsync();
        Assert.Empty(products);
    }

    [Fact]
    public async Task ProvisionAsync_ContinuesWhenTseProvisioningFails()
    {
        await using var db = CreateDb();
        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            Name = "TSE Fail Cafe",
            Slug = "tse-fail",
            Status = TenantStatuses.Active,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var uniqueness = new Mock<IUserUniquenessValidationService>();
        uniqueness.Setup(x => x.IsEmailTakenByOtherUserAsync(It.IsAny<string?>(), It.IsAny<string?>()))
            .ReturnsAsync(false);

        var service = new TenantProvisioningService(
            db,
            CreateUserManagerMock().Object,
            new UserTenantMembershipProvisioner(db),
            uniqueness.Object,
            Mock.Of<IDemoProductImportService>(),
            new PaymentMethodDefinitionBootstrapService(db),
            TseProvisioningTestDoubles.Failed("fiskaly timeout"),
            CreateTrialServiceStub(),
            Mock.Of<ILogger<TenantProvisioningService>>());

        var (result, error) = await service.ProvisionAsync(tenant, null, null, grantTrialLicense: false);

        Assert.Null(error);
        Assert.NotNull(result);
        Assert.False(result!.TseProvisioned);
        Assert.Null(result.TseDeviceId);
        Assert.False(result.TseFellBackToSoft);
        Assert.Equal(1, await db.CashRegisters.IgnoreQueryFilters().CountAsync(r => r.TenantId == tenant.Id));
    }
}
