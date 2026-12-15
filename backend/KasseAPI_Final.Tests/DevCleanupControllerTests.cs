using System.Security.Claims;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Controllers;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Dev;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class DevCleanupControllerTests
{
    private static AppDbContext CreateDb() =>
        new(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase($"DevCleanup_{Guid.NewGuid():N}")
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options,
            NullCurrentTenantAccessor.Instance);

    private static DevCleanupController CreateController(
        AppDbContext db,
        bool isDevelopment,
        ClaimsPrincipal? user = null,
        IAuditLogService? audit = null)
    {
        var env = new Mock<IHostEnvironment>();
        env.Setup(e => e.EnvironmentName)
            .Returns(isDevelopment ? Environments.Development : Environments.Production);

        var controller = new DevCleanupController(
            env.Object,
            db,
            TenantTestDoubles.SettingsResolverReturning(SystemTenantIds.Platform),
            audit ?? Mock.Of<IAuditLogService>(),
            Mock.Of<ILogger<DevCleanupController>>());

        if (user != null)
        {
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = user },
            };
        }

        return controller;
    }

    private static ClaimsPrincipal SuperAdminUser(string userId = "actor-1") =>
        new(new ClaimsIdentity(
            [
                new Claim("userId", userId),
                new Claim(ClaimTypes.Role, Roles.SuperAdmin),
            ],
            authenticationType: "test"));

    private static ApplicationUser LoadTestUser(string id, string userName, string role) =>
        new()
        {
            Id = id,
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            Email = $"{userName}@load.test",
            NormalizedEmail = $"{userName}@load.test".ToUpperInvariant(),
            FirstName = "Load",
            LastName = userName,
            Role = role,
            EmployeeNumber = $"EMP-{id[..8]}",
            EmailConfirmed = true,
        };

    private static Mock<IAuditLogService> AuditMock()
    {
        var audit = new Mock<IAuditLogService>();
        audit.Setup(service => service.LogSystemOperationAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()))
            .ReturnsAsync(new AuditLog());
        return audit;
    }

    [Fact]
    public async Task CleanupOrphanedUsers_OutsideDevelopment_ReturnsNotFound()
    {
        await using var db = CreateDb();
        var controller = CreateController(db, isDevelopment: false);

        var result = await controller.CleanupOrphanedUsers();

        var forbidden = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(403, forbidden.StatusCode);
    }

    [Fact]
    public async Task CleanupOrphanedUsers_InDevelopment_RemovesMatchingUsersAndMemberships()
    {
        await using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = "Test Bar",
            Slug = "prod",
            IsActive = false,
            Status = "deleted",
        });

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "admin@prod.regkasse.at",
            Email = "admin@prod.regkasse.at",
            NormalizedEmail = "ADMIN@BAR.REGKASSE.AT",
            NormalizedUserName = "ADMIN@BAR.REGKASSE.AT",
            FirstName = "Admin",
            LastName = "Bar",
            EmployeeNumber = "EMP-ORPH-1",
        };
        db.Users.Add(user);
        db.UserTenantMemberships.Add(new UserTenantMembership
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TenantId = tenantId,
            IsActive = true,
            IsOwner = true,
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true);
        var result = await controller.CleanupOrphanedUsers();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevOrphanedUserCleanupResponse>(ok.Value);
        Assert.Equal(1, body.DeletedUsers);
        Assert.Equal(1, body.DeletedMemberships);
        Assert.Empty(await db.Users.ToListAsync());
        Assert.Empty(await db.UserTenantMemberships.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task CleanupOrphanedUsers_InDevelopment_DoesNotRemoveUnrelatedUsers()
    {
        await using var db = CreateDb();
        db.Users.Add(new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "keepme@example.com",
            Email = "keepme@example.com",
            NormalizedEmail = "KEEPME@EXAMPLE.COM",
            NormalizedUserName = "KEEPME@EXAMPLE.COM",
            FirstName = "Admin",
            LastName = "Dev",
            EmployeeNumber = "EMP-KEEP-1",
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true);
        var result = await controller.CleanupOrphanedUsers();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevOrphanedUserCleanupResponse>(ok.Value);
        Assert.Equal(0, body.DeletedUsers);
        Assert.Single(await db.Users.ToListAsync());
    }

    [Fact]
    public async Task PreviewLoadTestUsers_ReturnsDeletableAndSkipCounts()
    {
        await using var db = CreateDb();
        var cleanId = Guid.NewGuid().ToString();
        var dailyId = Guid.NewGuid().ToString();
        var registerId = Guid.NewGuid().ToString();
        var paymentId = Guid.NewGuid().ToString();
        var customerId = Guid.NewGuid().ToString();
        var bothId = Guid.NewGuid().ToString();

        db.Users.AddRange(
            LoadTestUser(cleanId, "lt-cashier-001", Roles.Cashier),
            LoadTestUser(dailyId, "lt-cashier-002", Roles.Cashier),
            LoadTestUser(registerId, "lt-cashier-003", Roles.Cashier),
            LoadTestUser(paymentId, "lt-t001-c01", Roles.Cashier),
            LoadTestUser(customerId, "lt-t002-c01", Roles.Cashier),
            LoadTestUser(bothId, "lt-t003-c01", Roles.Cashier),
            LoadTestUser(Guid.NewGuid().ToString(), "cashier1", Roles.Cashier),
            LoadTestUser(Guid.NewGuid().ToString(), "lt-cashier-900", Roles.Manager),
            LoadTestUser(Guid.NewGuid().ToString(), "lt-cashier-01", Roles.Cashier),
            LoadTestUser(Guid.NewGuid().ToString(), "admin@admin.com", Roles.SuperAdmin));

        db.DailyClosings.Add(new DailyClosing
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            UserId = dailyId,
            CashRegisterId = Guid.NewGuid(),
            ClosingDate = DateTime.UtcNow,
            ClosingType = "Daily",
            Status = "Completed",
        });
        db.DailyClosings.Add(new DailyClosing
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            UserId = bothId,
            CashRegisterId = Guid.NewGuid(),
            ClosingDate = DateTime.UtcNow,
            ClosingType = "Daily",
            Status = "Completed",
        });
        db.CashRegisterTransactions.Add(new CashRegisterTransaction
        {
            CashRegisterId = Guid.NewGuid(),
            TransactionType = TransactionType.Sale,
            Amount = 1m,
            Description = "load test",
            UserId = registerId,
            TransactionDate = DateTime.UtcNow,
        });
        db.PaymentDetails.Add(new PaymentDetails
        {
            CashierId = paymentId,
            CustomerName = "Walk-in",
        });
        var linkedCustomer = Guid.NewGuid();
        db.Customers.Add(new Customer
        {
            Id = linkedCustomer,
            TenantId = Guid.NewGuid(),
            Name = "Linked",
            ApplicationUserId = customerId,
        });
        db.Customers.Add(new Customer
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Name = "Linked both",
            ApplicationUserId = bothId,
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.PreviewLoadTestUsers(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestUserCleanupPreview>(ok.Value);
        Assert.Equal(6, body.Total);
        Assert.Equal(1, body.Deletable);
        Assert.Equal(4, body.SkippedFiscal);
        Assert.Equal(2, body.SkippedCustomerLink);
        Assert.Equal(6, body.Sample.Count);
        Assert.Equal("lt-cashier-001", body.Sample[0].UserName);
        Assert.False(body.Sample[0].HasFiscalTrace);
        Assert.False(body.Sample[0].HasCustomerLink);
        Assert.Contains(body.Sample, row => row.UserName == "lt-cashier-002" && row.HasFiscalTrace);
        Assert.Contains(body.Sample, row => row.UserName == "lt-t002-c01" && row.HasCustomerLink && !row.HasFiscalTrace);
        Assert.DoesNotContain(body.Sample, row => row.UserName == "lt-cashier-900" || row.UserName == "cashier1");
        Assert.Equal(10, await db.Users.CountAsync());
    }

    [Fact]
    public async Task DeleteLoadTestUsers_WithoutConfirmation_ReturnsBadRequest()
    {
        await using var db = CreateDb();
        var id = Guid.NewGuid().ToString();
        db.Users.Add(LoadTestUser(id, "lt-cashier-001", Roles.Cashier));
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());

        var missing = await controller.DeleteLoadTestUsers(null, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(missing.Result);

        var wrong = await controller.DeleteLoadTestUsers(
            new DevLoadTestUserCleanupRequest { Confirmation = "delete" },
            CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(wrong.Result);
        Assert.Single(await db.Users.ToListAsync());
    }

    [Fact]
    public async Task DeleteLoadTestUsers_Confirmed_DeletesOnlyCleanUsersAndWritesAudit()
    {
        await using var db = CreateDb();
        var cleanId = Guid.NewGuid().ToString();
        var fiscalId = Guid.NewGuid().ToString();
        var customerId = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();

        db.Users.AddRange(
            LoadTestUser(cleanId, "lt-cashier-001", Roles.Cashier),
            LoadTestUser(fiscalId, "lt-cashier-002", Roles.Cashier),
            LoadTestUser(customerId, "lt-t001-c01", Roles.Cashier),
            LoadTestUser(Guid.NewGuid().ToString(), "cashier1", Roles.Cashier));
        db.AuthSessions.Add(new AuthSession
        {
            UserId = cleanId,
            ClientApp = "pos",
        });
        db.AuthSessions.Add(new AuthSession
        {
            UserId = fiscalId,
            ClientApp = "pos",
        });
        db.UserTenantMemberships.Add(new UserTenantMembership
        {
            UserId = cleanId,
            TenantId = tenantId,
            IsActive = true,
        });
        db.DailyClosings.Add(new DailyClosing
        {
            TenantId = tenantId,
            UserId = fiscalId,
            CashRegisterId = Guid.NewGuid(),
            ClosingDate = DateTime.UtcNow,
            ClosingType = "Daily",
            Status = "Completed",
        });
        db.Customers.Add(new Customer
        {
            TenantId = tenantId,
            Name = "Portal",
            ApplicationUserId = customerId,
        });
        await db.SaveChangesAsync();

        var audit = AuditMock();
        var controller = CreateController(db, isDevelopment: true, SuperAdminUser("actor-1"), audit.Object);
        var result = await controller.DeleteLoadTestUsers(
            new DevLoadTestUserCleanupRequest { Confirmation = DevLoadTestUserCleanup.ConfirmPhrase },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestUserCleanupResult>(ok.Value);
        Assert.Equal(1, body.Deleted);
        Assert.Equal(1, body.SkippedFiscal);
        Assert.Equal(1, body.SkippedCustomerLink);

        var remaining = await db.Users.AsNoTracking().Select(user => user.UserName).ToListAsync();
        Assert.DoesNotContain("lt-cashier-001", remaining);
        Assert.Contains("lt-cashier-002", remaining);
        Assert.Contains("lt-t001-c01", remaining);
        Assert.Contains("cashier1", remaining);
        Assert.Equal(1, await db.DailyClosings.IgnoreQueryFilters().CountAsync());
        Assert.Equal(1, await db.Customers.IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await db.AuthSessions.IgnoreQueryFilters().CountAsync(session => session.UserId == cleanId));
        Assert.Equal(1, await db.AuthSessions.IgnoreQueryFilters().CountAsync(session => session.UserId == fiscalId));
        Assert.Equal(0, await db.UserTenantMemberships.IgnoreQueryFilters().CountAsync(row => row.UserId == cleanId));

        audit.Verify(service => service.LogSystemOperationAsync(
            "LOAD_TEST_USER_CLEANUP",
            "ApplicationUser",
            "actor-1",
            Roles.SuperAdmin,
            It.IsAny<string?>(),
            null,
            AuditLogStatus.Success,
            null,
            null,
            null,
            null,
            null,
            AuditEventType.UserDeleted,
            null,
            null,
            null,
            It.Is<DevLoadTestUserCleanupResult>(value => value.Deleted == 1),
            null), Times.Once);
    }

    [Fact]
    public async Task DeleteLoadTestUsers_Confirmed_DeletesAcrossBatches()
    {
        await using var db = CreateDb();
        for (var i = 0; i < 51; i++)
        {
            var name = $"lt-cashier-{(i + 100):D3}";
            db.Users.Add(LoadTestUser(Guid.NewGuid().ToString(), name, Roles.Cashier));
        }

        await db.SaveChangesAsync();

        var audit = AuditMock();
        var controller = CreateController(db, isDevelopment: true, SuperAdminUser(), audit.Object);
        var result = await controller.DeleteLoadTestUsers(
            new DevLoadTestUserCleanupRequest { Confirmation = DevLoadTestUserCleanup.ConfirmPhrase },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestUserCleanupResult>(ok.Value);
        Assert.Equal(51, body.Deleted);
        Assert.Equal(0, body.SkippedFiscal);
        Assert.Equal(0, await db.Users.CountAsync(user => user.UserName!.StartsWith("lt-cashier-")));
        audit.Verify(service => service.LogSystemOperationAsync(
            "LOAD_TEST_USER_CLEANUP",
            "ApplicationUser",
            "actor-1",
            Roles.SuperAdmin,
            It.IsAny<string?>(),
            null,
            AuditLogStatus.Success,
            null,
            null,
            null,
            null,
            null,
            AuditEventType.UserDeleted,
            null,
            null,
            null,
            It.IsAny<object?>(),
            null), Times.Once);
    }

    [Fact]
    public async Task LoadTestUsers_OutsideDevelopment_ReturnsForbidden()
    {
        await using var db = CreateDb();
        db.Users.Add(LoadTestUser(Guid.NewGuid().ToString(), "lt-cashier-001", Roles.Cashier));
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: false, SuperAdminUser());

        var preview = await controller.PreviewLoadTestUsers(CancellationToken.None);
        var previewForbidden = Assert.IsType<ObjectResult>(preview.Result);
        Assert.Equal(403, previewForbidden.StatusCode);

        var delete = await controller.DeleteLoadTestUsers(
            new DevLoadTestUserCleanupRequest { Confirmation = DevLoadTestUserCleanup.ConfirmPhrase },
            CancellationToken.None);
        var deleteForbidden = Assert.IsType<ObjectResult>(delete.Result);
        Assert.Equal(403, deleteForbidden.StatusCode);
        Assert.Single(await db.Users.ToListAsync());
    }

    [Fact]
    public async Task LoadTestUsers_WithoutSuperAdmin_ReturnsForbidden()
    {
        await using var db = CreateDb();
        var cashier = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, Roles.Cashier)],
            authenticationType: "test"));
        var controller = CreateController(db, isDevelopment: true, cashier);

        var preview = await controller.PreviewLoadTestUsers(CancellationToken.None);
        var forbidden = Assert.IsType<ObjectResult>(preview.Result);
        Assert.Equal(403, forbidden.StatusCode);
    }
}
