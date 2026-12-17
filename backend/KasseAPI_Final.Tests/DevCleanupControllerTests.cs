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
    public async Task CleanupOrphanedUsers_CartWithSplitSession_DeletesWithoutRestrict()
    {
        await using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "admin@dev.regkasse.at",
            Email = "admin@dev.regkasse.at",
            NormalizedEmail = "ADMIN@DEV.REGKASSE.AT",
            NormalizedUserName = "ADMIN@DEV.REGKASSE.AT",
            FirstName = "Admin",
            LastName = "Dev",
            EmployeeNumber = "EMP-SPLIT-1",
        };
        var kept = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "keepme@example.com",
            Email = "keepme@example.com",
            NormalizedEmail = "KEEPME@EXAMPLE.COM",
            NormalizedUserName = "KEEPME@EXAMPLE.COM",
            FirstName = "Keep",
            LastName = "Me",
            EmployeeNumber = "EMP-KEEP-2",
        };
        db.Users.AddRange(user, kept);
        var cart = new Cart
        {
            Id = Guid.NewGuid(),
            CartId = "cart-split-1",
            UserId = user.Id,
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            Status = CartStatus.Active,
        };
        var keptCart = new Cart
        {
            Id = Guid.NewGuid(),
            CartId = "cart-keep-1",
            UserId = kept.Id,
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            Status = CartStatus.Active,
        };
        db.Carts.AddRange(cart, keptCart);
        db.SplitSessions.Add(new SplitSession
        {
            TenantId = tenantId,
            OriginalCartId = cart.Id,
            CashierId = user.Id,
            IsCompleted = false,
        });
        db.SplitSessions.Add(new SplitSession
        {
            TenantId = tenantId,
            OriginalCartId = keptCart.Id,
            CashierId = kept.Id,
            IsCompleted = false,
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true);
        var result = await controller.CleanupOrphanedUsers();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevOrphanedUserCleanupResponse>(ok.Value);
        Assert.Equal(1, body.DeletedUsers);
        Assert.DoesNotContain(await db.Users.Select(row => row.Id).ToListAsync(), id => id == user.Id);
        Assert.Empty(await db.Carts.IgnoreQueryFilters().Where(row => row.UserId == user.Id).ToListAsync());
        Assert.Empty(await db.SplitSessions.IgnoreQueryFilters().Where(row => row.OriginalCartId == cart.Id).ToListAsync());
        Assert.Single(await db.Carts.IgnoreQueryFilters().Where(row => row.UserId == kept.Id).ToListAsync());
        Assert.Single(await db.SplitSessions.IgnoreQueryFilters().Where(row => row.OriginalCartId == keptCart.Id).ToListAsync());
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
        Assert.Equal(3, body.Deletable);
        Assert.Equal(1, body.SkippedFiscal);
        Assert.Equal(2, body.SkippedCustomerLink);
        Assert.Equal(0, body.SkippedRestrict);
        Assert.Equal(6, body.Sample.Count);
        Assert.Equal("lt-cashier-001", body.Sample[0].UserName);
        Assert.False(body.Sample[0].HasFiscalTrace);
        Assert.False(body.Sample[0].HasCustomerLink);
        Assert.Contains(body.Sample, row => row.UserName == "lt-cashier-002" && !row.HasFiscalTrace);
        Assert.Contains(body.Sample, row => row.UserName == "lt-t001-c01" && row.HasFiscalTrace == false);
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
        db.CashRegisterTransactions.Add(new CashRegisterTransaction
        {
            CashRegisterId = Guid.NewGuid(),
            TransactionType = TransactionType.Sale,
            Amount = 1m,
            Description = "load test",
            UserId = fiscalId,
            TransactionDate = DateTime.UtcNow,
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
        Assert.Equal(0, body.SkippedRestrict);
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
    public async Task DeleteLoadTestUsers_ShiftAndDailyClosing_DeletesUserWithoutRestrict()
    {
        await using var db = CreateDb();
        var tenantId = await SeedTenantAsync(db, "dev");
        var register = Register(tenantId, "kasse-03-dev");
        db.CashRegisters.Add(register);
        var userId = Guid.NewGuid().ToString();
        var otherId = Guid.NewGuid().ToString();
        db.Users.Add(LoadTestUser(userId, "lt-cashier-010", Roles.Cashier));
        db.Users.Add(LoadTestUser(otherId, "cashier1", Roles.Cashier));
        var closing = new DailyClosing
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = userId,
            CashRegisterId = register.Id,
            ClosingDate = DateTime.UtcNow,
            ClosingType = "Daily",
            Status = "Completed",
        };
        db.DailyClosings.Add(closing);
        db.CashierShifts.Add(new CashierShift
        {
            TenantId = tenantId,
            CashRegisterId = register.Id,
            CashierId = userId,
            CashierName = "Load",
            StartedAt = DateTime.UtcNow,
            Status = "Completed",
            DailyClosingId = closing.Id,
        });
        var otherShift = new CashierShift
        {
            TenantId = tenantId,
            CashRegisterId = register.Id,
            CashierId = otherId,
            CashierName = "Demo",
            StartedAt = DateTime.UtcNow,
            Status = "Completed",
            DailyClosingId = closing.Id,
        };
        db.CashierShifts.Add(otherShift);
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.DeleteLoadTestUsers(
            new DevLoadTestUserCleanupRequest { Confirmation = DevLoadTestUserCleanup.ConfirmPhrase },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestUserCleanupResult>(ok.Value);
        Assert.Equal(1, body.Deleted);
        Assert.Equal(0, body.SkippedRestrict);
        Assert.DoesNotContain(
            await db.Users.Select(user => user.UserName).ToListAsync(),
            name => name == "lt-cashier-010");
        Assert.Empty(await db.DailyClosings.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.CashierShifts.IgnoreQueryFilters().Where(shift => shift.CashierId == userId).ToListAsync());
        var kept = await db.CashierShifts.IgnoreQueryFilters().SingleAsync(shift => shift.CashierId == otherId);
        Assert.Null(kept.DailyClosingId);
    }

    [Fact]
    public async Task DeleteLoadTestUsers_CartWithSplitSession_DeletesWithoutRestrict()
    {
        await using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid().ToString();
        db.Users.Add(LoadTestUser(userId, "lt-cashier-012", Roles.Cashier));
        var cart = new Cart
        {
            Id = Guid.NewGuid(),
            CartId = "cart-lt-1",
            UserId = userId,
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            Status = CartStatus.Active,
        };
        db.Carts.Add(cart);
        db.SplitSessions.Add(new SplitSession
        {
            TenantId = tenantId,
            OriginalCartId = cart.Id,
            CashierId = userId,
            IsCompleted = false,
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.DeleteLoadTestUsers(
            new DevLoadTestUserCleanupRequest { Confirmation = DevLoadTestUserCleanup.ConfirmPhrase },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestUserCleanupResult>(ok.Value);
        Assert.Equal(1, body.Deleted);
        Assert.DoesNotContain(
            await db.Users.Select(user => user.UserName).ToListAsync(),
            name => name == "lt-cashier-012");
        Assert.Empty(await db.Carts.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.SplitSessions.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task DeleteLoadTestUsers_PaymentReference_DetachesCashierAndDeletesUser()
    {
        await using var db = CreateDb();
        var userId = Guid.NewGuid().ToString();
        db.Users.Add(LoadTestUser(userId, "lt-cashier-011", Roles.Cashier));
        db.PaymentDetails.Add(new PaymentDetails
        {
            CashierId = userId,
            CustomerName = "Walk-in",
        });
        db.Receipts.Add(new Receipt
        {
            CashierId = userId,
            ReceiptNumber = "R-LT-011",
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.DeleteLoadTestUsers(
            new DevLoadTestUserCleanupRequest { Confirmation = DevLoadTestUserCleanup.ConfirmPhrase },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestUserCleanupResult>(ok.Value);
        Assert.Equal(1, body.Deleted);
        Assert.Equal(0, body.SkippedRestrict);
        Assert.DoesNotContain("lt-cashier-011", await db.Users.Select(user => user.UserName).ToListAsync());
        var payment = Assert.Single(await db.PaymentDetails.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(string.Empty, payment.CashierId);
        var receipt = Assert.Single(await db.Receipts.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(string.Empty, receipt.CashierId);
    }

    [Fact]
    public async Task DeleteLoadTestUsers_K6Cashier_DeletesOrphanAndSkipsFiscalTrace()
    {
        await using var db = CreateDb();
        var k6Id = Guid.NewGuid().ToString();
        var fiscalId = Guid.NewGuid().ToString();
        db.Users.Add(LoadTestUser(k6Id, "k6cashier12", Roles.Cashier));
        db.Users.Add(LoadTestUser(fiscalId, "k6cashier13", Roles.Cashier));
        db.Users.Add(LoadTestUser(Guid.NewGuid().ToString(), "k6cashier", Roles.Cashier));
        db.Users.Add(LoadTestUser(Guid.NewGuid().ToString(), "cashier1", Roles.Cashier));
        db.Carts.Add(new Cart
        {
            CartId = "k6-open",
            UserId = k6Id,
            Status = CartStatus.Active,
        });
        db.AuthSessions.Add(new AuthSession
        {
            UserId = k6Id,
            ClientApp = "pos",
        });
        db.CashRegisterTransactions.Add(new CashRegisterTransaction
        {
            CashRegisterId = Guid.NewGuid(),
            TransactionType = TransactionType.Sale,
            Amount = 1m,
            Description = "k6 load test",
            UserId = fiscalId,
            TransactionDate = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.DeleteLoadTestUsers(
            new DevLoadTestUserCleanupRequest { Confirmation = DevLoadTestUserCleanup.ConfirmPhrase },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestUserCleanupResult>(ok.Value);
        Assert.Equal(1, body.Deleted);
        Assert.Equal(1, body.SkippedFiscal);
        var names = await db.Users.Select(user => user.UserName).ToListAsync();
        Assert.DoesNotContain("k6cashier12", names);
        Assert.Contains("k6cashier13", names);
        Assert.Contains("k6cashier", names);
        Assert.Contains("cashier1", names);
        Assert.Empty(await db.Carts.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.AuthSessions.IgnoreQueryFilters().ToListAsync());
        var transaction = Assert.Single(await db.CashRegisterTransactions.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(fiscalId, transaction.UserId);
    }

    [Fact]
    public async Task DeleteLoadTestUsers_QaManager_DeletesOrphanAndSkipsFiscalTrace()
    {
        await using var db = CreateDb();
        var cleanId = Guid.NewGuid().ToString();
        var fiscalId = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        db.Users.Add(LoadTestUser(cleanId, "qa_mgr_20ae5493", Roles.Cashier));
        db.Users.Add(LoadTestUser(fiscalId, "qa_mgr_4adeca71", Roles.Cashier));
        db.Users.Add(LoadTestUser(Guid.NewGuid().ToString(), "qa_mgr_nothex", Roles.Cashier));
        db.Users.Add(LoadTestUser(Guid.NewGuid().ToString(), "cashier1", Roles.Cashier));
        db.UserTenantMemberships.Add(new UserTenantMembership
        {
            UserId = cleanId,
            TenantId = tenantId,
            IsActive = true,
        });
        db.CashRegisterTransactions.Add(new CashRegisterTransaction
        {
            CashRegisterId = Guid.NewGuid(),
            TransactionType = TransactionType.Sale,
            Amount = 1m,
            Description = "qa manager",
            UserId = fiscalId,
            TransactionDate = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.DeleteLoadTestUsers(
            new DevLoadTestUserCleanupRequest { Confirmation = DevLoadTestUserCleanup.ConfirmPhrase },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestUserCleanupResult>(ok.Value);
        Assert.Equal(1, body.Deleted);
        Assert.Equal(1, body.SkippedFiscal);
        var names = await db.Users.Select(user => user.UserName).ToListAsync();
        Assert.DoesNotContain("qa_mgr_20ae5493", names);
        Assert.Contains("qa_mgr_4adeca71", names);
        Assert.Contains("qa_mgr_nothex", names);
        Assert.Contains("cashier1", names);
        Assert.Empty(await db.UserTenantMemberships.IgnoreQueryFilters().ToListAsync());
        var kept = Assert.Single(await db.CashRegisterTransactions.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(fiscalId, kept.UserId);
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

    [Fact]
    public async Task PreviewLoadTestCashRegisters_CountsOnlyDevLoadTestRegisters()
    {
        await using var db = CreateDb();
        var devId = await SeedTenantAsync(db, "dev");
        var otherId = await SeedTenantAsync(db, "other");
        var lt = Register(devId, "LT-001");
        var k6 = Register(devId, "K6-01");
        var demo = Register(devId, "KASSE-002");
        var foreign = Register(otherId, "LT-009");
        db.CashRegisters.AddRange(lt, k6, demo, foreign);

        var ltPayment = Payment(lt.Id);
        var k6Payment = Payment(k6.Id);
        var demoPayment = Payment(demo.Id);
        db.PaymentDetails.AddRange(ltPayment, k6Payment, demoPayment);
        var receipt = ReceiptRow(devId, lt.Id, ltPayment.Id, "R-LT", "SIG-LT");
        db.Receipts.Add(receipt);
        db.ReceiptItems.Add(new Models.ReceiptItem
        {
            TenantId = devId,
            ReceiptId = receipt.ReceiptId,
            ProductName = "Load",
            Quantity = 1,
            UnitPrice = 1m,
            TotalPrice = 1m,
        });
        db.TseSignatures.Add(new TseSignature
        {
            TenantId = devId,
            CashRegisterId = lt.Id,
            Signature = "SIG-LT",
            InvoiceNumber = "R-LT",
            Amount = 1m,
            SignatureType = "Invoice",
        });
        db.CashierShifts.Add(new CashierShift
        {
            TenantId = devId,
            CashRegisterId = lt.Id,
            CashierId = "cashier1",
            CashierName = "Cashier",
            StartedAt = DateTime.UtcNow,
            Status = "Completed",
        });
        db.SignatureChainState.Add(new SignatureChainState
        {
            TenantId = devId,
            CashRegisterId = lt.Id,
            LastSignature = "SIG-LT",
            LastCounter = 1,
            UpdatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.PreviewLoadTestCashRegisters(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestCashRegisterCleanupPreview>(ok.Value);
        Assert.Equal(2, body.TotalRegisters);
        Assert.Equal(7, body.TotalDependentRows);
        Assert.Equal(["K6-01", "LT-001"], body.Sample.Select(row => row.RegisterNumber).ToArray());
        Assert.Equal(1, body.Sample[0].DependentRows);
        Assert.Equal(6, body.Sample[1].DependentRows);
    }

    [Fact]
    public async Task DeleteLoadTestCashRegisters_WithoutConfirmation_ReturnsBadRequest()
    {
        await using var db = CreateDb();
        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());

        var missing = await controller.DeleteLoadTestCashRegisters(null, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(missing.Result);

        var wrong = await controller.DeleteLoadTestCashRegisters(
            new DevLoadTestCashRegisterCleanupRequest { Confirmation = "nope" },
            CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(wrong.Result);
    }

    [Fact]
    public async Task DeleteLoadTestCashRegisters_Confirmed_DeletesDependentsAndKeepsDemoRegisters()
    {
        await using var db = CreateDb();
        var devId = await SeedTenantAsync(db, "dev");
        var otherId = await SeedTenantAsync(db, "other");
        var lt = Register(devId, "lt-002");
        var k6 = Register(devId, "K6-02");
        var demo = Register(devId, "kasse-03-dev");
        var named = Register(devId, "KASSE-001");
        var foreign = Register(otherId, "LT-100");
        db.CashRegisters.AddRange(lt, k6, demo, named, foreign);
        var ltPayment = Payment(lt.Id);
        var demoPayment = Payment(demo.Id);
        db.PaymentDetails.AddRange(ltPayment, demoPayment);
        db.Receipts.Add(ReceiptRow(devId, lt.Id, ltPayment.Id, "R-2", "SIG-2"));
        db.TseSignatures.Add(new TseSignature
        {
            TenantId = devId,
            CashRegisterId = k6.Id,
            Signature = "SIG-K6",
            InvoiceNumber = "R-K6",
            Amount = 2m,
            SignatureType = "Invoice",
        });
        db.SignatureChainState.Add(new SignatureChainState
        {
            TenantId = devId,
            CashRegisterId = lt.Id,
            LastSignature = "SIG-2",
            UpdatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var audit = AuditMock();
        var controller = CreateController(db, isDevelopment: true, SuperAdminUser(), audit.Object);
        var result = await controller.DeleteLoadTestCashRegisters(
            new DevLoadTestCashRegisterCleanupRequest
            {
                Confirmation = DevLoadTestCashRegisterCleanup.ConfirmPhrase,
            },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestCashRegisterCleanupResult>(ok.Value);
        Assert.Equal(2, body.DeletedRegisters);
        Assert.Equal(4, body.DeletedDependentRows);
        var remaining = await db.CashRegisters.IgnoreQueryFilters().Select(row => row.RegisterNumber).ToListAsync();
        Assert.Equal(
            new[] { "KASSE-001", "LT-100", "kasse-03-dev" },
            remaining.OrderBy(number => number, StringComparer.Ordinal).ToArray());
        Assert.Empty(await db.PaymentDetails.IgnoreQueryFilters().Where(row => row.CashRegisterId == lt.Id).ToListAsync());
        Assert.Empty(await db.Receipts.IgnoreQueryFilters().Where(row => row.CashRegisterId == lt.Id).ToListAsync());
        Assert.Empty(await db.TseSignatures.IgnoreQueryFilters().Where(row => row.CashRegisterId == k6.Id).ToListAsync());
        Assert.Empty(await db.SignatureChainState.IgnoreQueryFilters().Where(row => row.CashRegisterId == lt.Id).ToListAsync());
        Assert.Single(await db.PaymentDetails.IgnoreQueryFilters().Where(row => row.CashRegisterId == demo.Id).ToListAsync());
        audit.Verify(service => service.LogSystemOperationAsync(
            "LOAD_TEST_REGISTERS_DELETED",
            "CashRegister",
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
            null,
            null,
            null,
            null,
            It.Is<DevLoadTestCashRegisterCleanupResult>(value =>
                value.DeletedRegisters == 2 && value.DeletedDependentRows == 4),
            null), Times.Once);
    }

    [Fact]
    public async Task DeleteLoadTestCashRegisters_SharedChain_RollsBack()
    {
        await using var db = CreateDb();
        var devId = await SeedTenantAsync(db, "dev");
        var lt = Register(devId, "LT-003");
        var demo = Register(devId, "KASSE-002");
        db.CashRegisters.AddRange(lt, demo);
        db.Receipts.Add(ReceiptRow(devId, lt.Id, Guid.NewGuid(), "R-LT", "SIG-SHARED"));
        db.Receipts.Add(ReceiptRow(devId, demo.Id, Guid.NewGuid(), "R-DEMO", "SIG-DEMO", "SIG-SHARED"));
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.DeleteLoadTestCashRegisters(
            new DevLoadTestCashRegisterCleanupRequest
            {
                Confirmation = DevLoadTestCashRegisterCleanup.ConfirmPhrase,
            },
            CancellationToken.None);

        var conflict = Assert.IsType<ConflictObjectResult>(result.Result);
        Assert.Equal(409, conflict.StatusCode);
        Assert.Equal(2, await db.CashRegisters.IgnoreQueryFilters().CountAsync());
        Assert.Equal(2, await db.Receipts.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task LoadTestCashRegisters_OutsideDevelopment_ReturnsForbidden()
    {
        await using var db = CreateDb();
        var controller = CreateController(db, isDevelopment: false, SuperAdminUser());

        var preview = await controller.PreviewLoadTestCashRegisters(CancellationToken.None);
        var previewForbidden = Assert.IsType<ObjectResult>(preview.Result);
        Assert.Equal(403, previewForbidden.StatusCode);

        var delete = await controller.DeleteLoadTestCashRegisters(
            new DevLoadTestCashRegisterCleanupRequest
            {
                Confirmation = DevLoadTestCashRegisterCleanup.ConfirmPhrase,
            },
            CancellationToken.None);
        var deleteForbidden = Assert.IsType<ObjectResult>(delete.Result);
        Assert.Equal(403, deleteForbidden.StatusCode);
    }

    [Fact]
    public async Task PreviewOrphanedTseDevices_CountsOnlyUnlinkedDevicesWithoutFiscalTrace()
    {
        await using var db = CreateDb();
        var tenantId = await SeedTenantAsync(db, "dev");
        var live = Register(tenantId, "kasse-03-dev");
        db.CashRegisters.Add(live);
        var orphan = Tse("orphan-a", registerId: null);
        var second = Tse("orphan-b", registerId: null);
        var active = Tse("active-kasse", live.Id);
        var signed = Tse("signed-orphan", registerId: null);
        var paid = Tse("paid-kassen", registerId: null, kassenId: live.Id);
        db.TseDevices.AddRange(orphan, second, active, signed, paid);
        db.TseDeviceHealthSamples.AddRange(
            Sample(orphan.Id),
            Sample(orphan.Id),
            Sample(active.Id),
            Sample(signed.Id),
            Sample(paid.Id));
        db.PaymentDetails.Add(Payment(live.Id));
        db.TseSignatures.Add(new TseSignature
        {
            TenantId = tenantId,
            CashRegisterId = live.Id,
            TseDeviceId = signed.Id,
            Signature = "SIG",
            InvoiceNumber = "R-1",
            Amount = 1m,
            SignatureType = "Invoice",
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.PreviewOrphanedTseDevices(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<OrphanedTseDeviceCleanupPreview>(ok.Value);
        Assert.Equal(2, body.OrphanedDevices);
        Assert.Equal(2, body.OrphanedHealthSamples);
        Assert.Equal(new[] { "orphan-a", "orphan-b" }, body.Sample.Select(row => row.Name).ToArray());
    }

    [Fact]
    public async Task DeleteOrphanedTseDevices_WithoutConfirmation_ReturnsBadRequest()
    {
        await using var db = CreateDb();
        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());

        var missing = await controller.DeleteOrphanedTseDevices(null, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(missing.Result);

        var wrong = await controller.DeleteOrphanedTseDevices(
            new OrphanedTseDeviceCleanupRequest { Confirmation = "nope" },
            CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(wrong.Result);
    }

    [Fact]
    public async Task DeleteOrphanedTseDevices_Confirmed_DeletesOnlyOrphans()
    {
        await using var db = CreateDb();
        var tenantId = await SeedTenantAsync(db, "dev");
        var live = Register(tenantId, "kasse-03-dev");
        db.CashRegisters.Add(live);
        var orphan = Tse("orphan-a", registerId: null);
        var active = Tse("active-kasse", live.Id);
        var signed = Tse("signed-orphan", registerId: null);
        db.TseDevices.AddRange(orphan, active, signed);
        db.TseDeviceHealthSamples.AddRange(Sample(orphan.Id), Sample(orphan.Id), Sample(active.Id), Sample(signed.Id));
        db.TseSignatures.Add(new TseSignature
        {
            TenantId = tenantId,
            CashRegisterId = live.Id,
            TseDeviceId = signed.Id,
            Signature = "SIG",
            InvoiceNumber = "R-1",
            Amount = 1m,
            SignatureType = "Invoice",
        });
        await db.SaveChangesAsync();

        var audit = AuditMock();
        var controller = CreateController(db, isDevelopment: true, SuperAdminUser(), audit.Object);
        var result = await controller.DeleteOrphanedTseDevices(
            new OrphanedTseDeviceCleanupRequest { Confirmation = DevOrphanedTseDeviceCleanup.ConfirmPhrase },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<OrphanedTseDeviceCleanupResult>(ok.Value);
        Assert.Equal(1, body.DeletedDevices);
        Assert.Equal(2, body.DeletedHealthSamples);
        var remaining = await db.TseDevices.IgnoreQueryFilters().Select(row => row.SerialNumber).ToListAsync();
        Assert.Equal(new[] { "active-kasse", "signed-orphan" }, remaining.OrderBy(name => name).ToArray());
        Assert.Equal(2, await db.TseDeviceHealthSamples.IgnoreQueryFilters().CountAsync());
        Assert.Single(await db.TseSignatures.IgnoreQueryFilters().ToListAsync());
        audit.Verify(service => service.LogSystemOperationAsync(
            "ORPHANED_TSE_DEVICES_DELETED",
            "TseDevice",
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
            null,
            null,
            null,
            null,
            It.Is<OrphanedTseDeviceCleanupResult>(value =>
                value.DeletedDevices == 1 && value.DeletedHealthSamples == 2),
            null), Times.Once);
    }

    [Fact]
    public async Task OrphanedTseDevices_OutsideDevelopment_ReturnsForbidden()
    {
        await using var db = CreateDb();
        db.TseDevices.Add(Tse("orphan-a", registerId: null));
        await db.SaveChangesAsync();
        var controller = CreateController(db, isDevelopment: false, SuperAdminUser());

        var preview = await controller.PreviewOrphanedTseDevices(CancellationToken.None);
        var previewForbidden = Assert.IsType<ObjectResult>(preview.Result);
        Assert.Equal(403, previewForbidden.StatusCode);

        var delete = await controller.DeleteOrphanedTseDevices(
            new OrphanedTseDeviceCleanupRequest { Confirmation = DevOrphanedTseDeviceCleanup.ConfirmPhrase },
            CancellationToken.None);
        var deleteForbidden = Assert.IsType<ObjectResult>(delete.Result);
        Assert.Equal(403, deleteForbidden.StatusCode);
        Assert.Single(await db.TseDevices.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task PreviewLoadTestTenants_CountsOnlyLtTenants()
    {
        await using var db = CreateDb();
        await SeedTenantAsync(db, "dev");
        await SeedTenantAsync(db, "platform");
        await SeedTenantAsync(db, "bar");
        await SeedTenantAsync(db, "dev-cafe");
        await SeedTenantAsync(db, "lt-t01");
        var target = await SeedTenantAsync(db, "lt-t001");
        await SeedTenantAsync(db, "lt-t002");
        db.CashRegisters.Add(Register(target, "LT-01"));
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.PreviewLoadTestTenants(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestTenantCleanupPreview>(ok.Value);
        Assert.Equal(2, body.TotalTenants);
        Assert.Equal(1, body.Registers);
        Assert.Equal(0, body.Users);
        Assert.Contains(body.Sample, row => row.Slug == "lt-t001");
        Assert.DoesNotContain(body.Sample, row => row.Slug is "dev" or "platform" or "bar" or "dev-cafe");
    }

    [Fact]
    public async Task DeleteLoadTestTenants_Confirmed_DeletesLoadTestTenantsAndKeepsDemo()
    {
        await using var db = CreateDb();
        var devId = await SeedTenantAsync(db, "dev");
        var target = await SeedTenantAsync(db, "lt-t001");
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "admin@lt-t001.regkasse.at",
            Email = "admin@lt-t001.regkasse.at",
            NormalizedEmail = "ADMIN@LT-T001.REGKASSE.AT",
            NormalizedUserName = "ADMIN@LT-T001.REGKASSE.AT",
            FirstName = "Load",
            LastName = "Tenant",
            EmployeeNumber = "EMP-LT-T001",
        };
        db.Users.Add(user);
        db.UserTenantMemberships.Add(new UserTenantMembership
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TenantId = target,
            IsActive = true,
        });
        db.CashRegisters.Add(Register(target, "LT-01"));
        var productId = Guid.NewGuid();
        db.Products.Add(new Product
        {
            Id = productId,
            TenantId = target,
            Name = "LT soda",
            Price = 2m,
            TaxType = 1,
            TaxGroupId = Guid.NewGuid(),
            CategoryId = Guid.NewGuid(),
        });
        db.Products.Add(new Product
        {
            Id = Guid.NewGuid(),
            TenantId = devId,
            Name = "Demo soda",
            Price = 3m,
            TaxType = 1,
            TaxGroupId = Guid.NewGuid(),
            CategoryId = Guid.NewGuid(),
        });
        var cartRowId = Guid.NewGuid();
        db.Carts.Add(new Cart
        {
            Id = cartRowId,
            CartId = "lt-open",
            UserId = user.Id,
            Status = CartStatus.Active,
        });
        db.CartItems.Add(new CartItem
        {
            CartId = "lt-open",
            ProductId = productId,
            Quantity = 1,
            UnitPrice = 2m,
        });
        db.SplitSessions.Add(new SplitSession
        {
            TenantId = target,
            OriginalCartId = cartRowId,
            CashierId = user.Id,
        });
        await db.SaveChangesAsync();

        var audit = AuditMock();
        var controller = CreateController(db, isDevelopment: true, SuperAdminUser(), audit.Object);
        var wrong = await controller.DeleteLoadTestTenants(
            new DevLoadTestTenantCleanupRequest { Confirmation = "delete" },
            CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(wrong.Result);
        Assert.Equal(2, await db.Tenants.CountAsync());

        var result = await controller.DeleteLoadTestTenants(
            new DevLoadTestTenantCleanupRequest { Confirmation = DevLoadTestTenantCleanup.ConfirmPhrase },
            CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestTenantCleanupResult>(ok.Value);
        Assert.Equal(1, body.DeletedTenants);
        Assert.Equal(1, body.DeletedUsers);
        Assert.Equal(1, body.DeletedRegisters);
        var remaining = await db.Tenants.Select(row => row.Id).ToListAsync();
        Assert.Equal(new[] { devId }, remaining);
        Assert.Empty(await db.Users.ToListAsync());
        Assert.Empty(await db.CashRegisters.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.CartItems.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.SplitSessions.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.Carts.IgnoreQueryFilters().ToListAsync());
        var products = await db.Products.IgnoreQueryFilters().ToListAsync();
        var kept = Assert.Single(products);
        Assert.Equal(devId, kept.TenantId);
        Assert.Equal("Demo soda", kept.Name);

        audit.Verify(service => service.LogSystemOperationAsync(
            "LOAD_TEST_TENANTS_DELETED",
            "Tenant",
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
            null,
            null,
            null,
            null,
            It.IsAny<object?>(),
            null), Times.Once);
    }

    [Fact]
    public async Task DeleteLoadTestTenants_CompanySettings_DeletesBeforeTenant()
    {
        await using var db = CreateDb();
        var devId = await SeedTenantAsync(db, "dev");
        var target = await SeedTenantAsync(db, "lt-t001");
        db.CompanySettings.Add(new CompanySettings
        {
            TenantId = target,
            CompanyName = "LT Cafe",
            CompanyAddress = "Testgasse 1",
            CompanyTaxNumber = "ATU12345678",
        });
        db.CompanySettings.Add(new CompanySettings
        {
            TenantId = devId,
            CompanyName = "Demo Cafe",
            CompanyAddress = "Demogasse 1",
            CompanyTaxNumber = "ATU00000000",
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, isDevelopment: true, SuperAdminUser());
        var result = await controller.DeleteLoadTestTenants(
            new DevLoadTestTenantCleanupRequest { Confirmation = DevLoadTestTenantCleanup.ConfirmPhrase },
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<DevLoadTestTenantCleanupResult>(ok.Value);
        Assert.Equal(1, body.DeletedTenants);
        var remainingTenants = await db.Tenants.Select(row => row.Id).ToListAsync();
        Assert.Equal(new[] { devId }, remainingTenants);
        var settings = Assert.Single(await db.CompanySettings.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(devId, settings.TenantId);
        Assert.Equal("Demo Cafe", settings.CompanyName);
    }

    [Fact]
    public async Task LoadTestTenants_OutsideDevelopment_ReturnsForbidden()
    {
        await using var db = CreateDb();
        await SeedTenantAsync(db, "lt-t001");
        var controller = CreateController(db, isDevelopment: false, SuperAdminUser());

        var preview = await controller.PreviewLoadTestTenants(CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(preview.Result).StatusCode);

        var delete = await controller.DeleteLoadTestTenants(
            new DevLoadTestTenantCleanupRequest { Confirmation = DevLoadTestTenantCleanup.ConfirmPhrase },
            CancellationToken.None);
        Assert.Equal(403, Assert.IsType<ObjectResult>(delete.Result).StatusCode);
        Assert.Single(await db.Tenants.ToListAsync());
    }

    private static TseDevice Tse(string serial, Guid? registerId, Guid? kassenId = null) =>
        new()
        {
            SerialNumber = serial,
            DeviceType = "fiskaly",
            VendorId = "VID",
            ProductId = "PID",
            LastConnectionTime = DateTime.UtcNow,
            LastSignatureTime = DateTime.UtcNow,
            CertificateStatus = "UNKNOWN",
            MemoryStatus = "UNKNOWN",
            KassenId = kassenId ?? registerId ?? Guid.Empty,
            FinanzOnlineUsername = "dev",
            LastFinanzOnlineSync = DateTime.UtcNow,
            CashRegisterId = registerId,
        };

    private static TseDeviceHealthSample Sample(Guid deviceId) =>
        new()
        {
            DeviceId = deviceId,
            CheckedAtUtc = DateTime.UtcNow,
            HealthScore = 100,
            HealthStatus = TseHealthStatus.Healthy,
        };

    private static async Task<Guid> SeedTenantAsync(AppDbContext db, string slug)
    {
        var id = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = id,
            Name = slug,
            Slug = slug,
            IsActive = true,
        });
        await db.SaveChangesAsync();
        return id;
    }

    private static CashRegister Register(Guid tenantId, string registerNumber) =>
        new()
        {
            TenantId = tenantId,
            RegisterNumber = registerNumber,
            Location = "Load test",
            StartingBalance = 0m,
            CurrentBalance = 0m,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Closed,
        };

    private static PaymentDetails Payment(Guid registerId) =>
        new()
        {
            CashRegisterId = registerId,
            CustomerId = Guid.NewGuid(),
            CustomerName = "Walk-in",
            CashierId = "cashier1",
            TableNumber = 1,
            TotalAmount = 1m,
            TaxAmount = 0.2m,
        };

    private static Receipt ReceiptRow(
        Guid tenantId,
        Guid registerId,
        Guid paymentId,
        string number,
        string signature,
        string? previous = null) =>
        new()
        {
            TenantId = tenantId,
            CashRegisterId = registerId,
            PaymentId = paymentId,
            ReceiptNumber = number,
            IssuedAt = DateTime.UtcNow,
            SubTotal = 1m,
            TaxTotal = 0.2m,
            GrandTotal = 1.2m,
            SignatureValue = signature,
            PrevSignatureValue = previous,
        };
}
