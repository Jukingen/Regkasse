using KasseAPI_Final.Authorization;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.DTOs;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.AdminTenants;
using KasseAPI_Final.Services.VerticalProfiles;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class TenantOnboardingSetupServiceTests
{
    [Fact]
    public async Task GetStatusAsync_UnknownTenant_ReturnsNotFound()
    {
        var tenants = new Mock<IAdminTenantService>();
        tenants.Setup(x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AdminTenantDetailDto?)null);

        var (service, _, _) = CreateSut(tenants: tenants.Object);
        var missingId = Guid.NewGuid();
        var (status, error) = await service.GetStatusAsync(missingId);

        Assert.Null(status);
        Assert.NotNull(error);
        Assert.Equal(404, error!.StatusCode);
    }

    [Fact]
    public async Task BindTenantAsync_SetsAccessorToRouteTenant()
    {
        var tenantId = Guid.NewGuid();
        var accessor = new TenantTestDoubles.MutableTenantAccessor(null);
        var tenants = TenantServiceReturning(tenantId, "cafe-beispiel", "AT");
        var (service, _, _) = CreateSut(tenants: tenants, accessor: accessor);

        await service.BindTenantAsync(tenantId);

        Assert.Equal(tenantId, accessor.TenantId);
        Assert.Equal("cafe-beispiel", accessor.TenantSlug);
    }

    [Fact]
    public async Task UpdateCompanySettingsAsync_PersistsRequiredReceiptFields()
    {
        var tenantId = Guid.NewGuid();
        var tenants = TenantServiceReturning(tenantId, "cafe-beispiel", "AT");
        var (service, db, _) = CreateSut(tenants: tenants);

        db.CompanySettings.Add(new CompanySettings
        {
            TenantId = tenantId,
            CompanyName = string.Empty,
            CompanyAddress = string.Empty,
            CompanyTaxNumber = string.Empty,
            BusinessHours = new Dictionary<string, string>(),
            WorkingHours = WorkingHoursSettings.CreateDefault(),
            AutoTagesabschluss = AutoTagesabschlussSettings.CreateDefault(),
        });
        await db.SaveChangesAsync();

        var (settings, error) = await service.UpdateCompanySettingsAsync(
            tenantId,
            new UpdateTenantOnboardingCompanySettingsRequest
            {
                CompanyName = "Café Beispiel",
                CompanyAddress = "Teststrasse 1",
                CompanyTaxNumber = "ATU12345678",
                ThankYouMessage = "Danke",
            },
            "admin-1",
            Roles.SuperAdmin);

        Assert.Null(error);
        Assert.Equal("Café Beispiel", settings!.CompanyName);
        Assert.Equal("ATU12345678", settings.CompanyTaxNumber);

        var stored = await db.CompanySettings.IgnoreQueryFilters().SingleAsync(s => s.TenantId == tenantId);
        Assert.Equal("Teststrasse 1", stored.CompanyAddress);
    }

    [Fact]
    public async Task GetStatusAsync_ReportsCashierRegisterAndRksvRequired()
    {
        var tenantId = Guid.NewGuid();
        var registerId = Guid.NewGuid();
        var tenants = TenantServiceReturning(tenantId, "cafe-beispiel", "AT");
        var users = new Mock<ITenantUserService>();
        users.Setup(x => x.ListAsync(tenantId, 1, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantUserListPage
            {
                Items =
                [
                    new TenantUserDto("cashier-1", "kasse", "kasse@cafe-beispiel.at", "Kasse", Roles.Cashier, false, DateTime.UtcNow),
                ],
                Page = 1,
                PageSize = 100,
                TotalCount = 1,
            });

        var (service, db, _) = CreateSut(tenants: tenants, users: users.Object);
        db.CashRegisters.Add(new CashRegister
        {
            Id = registerId,
            TenantId = tenantId,
            RegisterNumber = "KASSE-001",
            Location = "Hauptkasse",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Closed,
            IsDefaultForTenant = true,
            IsActive = true,
        });
        await db.SaveChangesAsync();

        var (status, error) = await service.GetStatusAsync(tenantId);

        Assert.Null(error);
        Assert.True(status!.RksvRequired);
        Assert.Equal(registerId, status.CashRegisterId);
        Assert.Equal("KASSE-001", status.CashRegisterNumber);
        Assert.Single(status.Cashiers);
        Assert.Equal("kasse@cafe-beispiel.at", status.Cashiers[0].Email);
    }

    private static IAdminTenantService TenantServiceReturning(Guid tenantId, string slug, string country)
    {
        var tenants = new Mock<IAdminTenantService>();
        tenants.Setup(x => x.GetByIdAsync(tenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AdminTenantDetailDto(
                tenantId,
                "Café Beispiel",
                slug,
                "chef@cafe-beispiel.at",
                null,
                "Teststrasse 1",
                "active",
                true,
                null,
                null,
                DateTime.UtcNow,
                null,
                null,
                Country: country));
        return tenants.Object;
    }

    private static (TenantOnboardingSetupService Service, AppDbContext Db, ICurrentTenantAccessor Accessor) CreateSut(
        IAdminTenantService? tenants = null,
        ITenantUserService? users = null,
        ICurrentTenantAccessor? accessor = null)
    {
        accessor ??= TenantTestDoubles.TenantAccessorReturning(null);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"onboarding_setup_{Guid.NewGuid():N}")
            .Options;
        var db = new AppDbContext(options, accessor);
        var service = new TenantOnboardingSetupService(
            db,
            tenants ?? Mock.Of<IAdminTenantService>(),
            users ?? Mock.Of<ITenantUserService>(),
            accessor,
            Mock.Of<IVerticalProfileService>(),
            Mock.Of<IAuditLogService>(),
            Mock.Of<ILogger<TenantOnboardingSetupService>>());
        return (service, db, accessor);
    }
}
