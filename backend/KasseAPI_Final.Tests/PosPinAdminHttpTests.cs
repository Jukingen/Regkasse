using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.PosPin;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KasseAPI_Final.Tests;

[Collection("OpenApiExportWebHost")]
public sealed class PosPinAdminHttpTests : IClassFixture<ManagerOversightWebApplicationFactory>
{
    private readonly ManagerOversightWebApplicationFactory _factory;

    public PosPinAdminHttpTests(ManagerOversightWebApplicationFactory factory) =>
        _factory = factory;

    [Fact]
    public async Task Admin_get_does_not_return_pin_and_change_reset_work()
    {
        await SeedTenantPinAsync(ManagerOversightWebApplicationFactory.TenantAId, PosPinService.DefaultPin);
        var admin = await CreateManagerClientAsync();
        var get = await admin.GetAsync("/api/admin/pos-pin");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var statusJson = await get.Content.ReadAsStringAsync();
        Assert.DoesNotContain("1034", statusJson, StringComparison.Ordinal);
        using var statusDoc = JsonDocument.Parse(statusJson);
        Assert.True(statusDoc.RootElement.GetProperty("isSet").GetBoolean());
        Assert.True(statusDoc.RootElement.GetProperty("isDefault").GetBoolean());

        var put = await admin.PutAsJsonAsync("/api/admin/pos-pin", new { newPin = "2468" });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        using var putDoc = JsonDocument.Parse(await put.Content.ReadAsStringAsync());
        Assert.False(putDoc.RootElement.GetProperty("isDefault").GetBoolean());

        var reset = await admin.PostAsync("/api/admin/pos-pin/reset", null);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        var resetJson = await reset.Content.ReadAsStringAsync();
        Assert.DoesNotContain("1034", resetJson, StringComparison.Ordinal);
        using var resetDoc = JsonDocument.Parse(resetJson);
        Assert.True(resetDoc.RootElement.GetProperty("isDefault").GetBoolean());

        var audit = await admin.GetAsync("/api/admin/pos-pin/audit");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        using var auditDoc = JsonDocument.Parse(await audit.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Array, auditDoc.RootElement.GetProperty("items").ValueKind);
        Assert.True(auditDoc.RootElement.TryGetProperty("totalCount", out _));
        Assert.Equal(1, auditDoc.RootElement.GetProperty("page").GetInt32());
    }

    [Fact]
    public async Task Manager_reset_restores_own_tenant_pin_only()
    {
        await SeedTenantPinAsync(ManagerOversightWebApplicationFactory.TenantBId, "2468");
        var admin = await CreateManagerClientAsync();

        var put = await admin.PutAsJsonAsync("/api/admin/pos-pin", new { newPin = "9876" });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var reset = await admin.PostAsync("/api/admin/pos-pin/reset", null);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        using var resetDoc = JsonDocument.Parse(await reset.Content.ReadAsStringAsync());
        Assert.True(resetDoc.RootElement.GetProperty("isDefault").GetBoolean());

        Assert.True(await TenantPinIsDefaultAsync(ManagerOversightWebApplicationFactory.TenantAId));
        Assert.False(await TenantPinIsDefaultAsync(ManagerOversightWebApplicationFactory.TenantBId));
        Assert.True(await TenantPinMatchesAsync(ManagerOversightWebApplicationFactory.TenantBId, "2468"));
    }

    [Fact]
    public async Task Manager_cannot_reset_another_tenant_pin()
    {
        await SeedTenantPinAsync(ManagerOversightWebApplicationFactory.TenantAId, "1357");
        await SeedTenantPinAsync(ManagerOversightWebApplicationFactory.TenantBId, "2468");
        var manager = await CreateManagerClientAsync();
        manager.DefaultRequestHeaders.Remove("X-Tenant-Id");
        manager.DefaultRequestHeaders.Add("X-Tenant-Id", ManagerOversightWebApplicationFactory.TenantBSlug);

        var reset = await manager.PostAsync("/api/admin/pos-pin/reset", null);
        Assert.Equal(HttpStatusCode.NotFound, reset.StatusCode);
        Assert.True(await TenantPinMatchesAsync(ManagerOversightWebApplicationFactory.TenantAId, "1357"));
        Assert.True(await TenantPinMatchesAsync(ManagerOversightWebApplicationFactory.TenantBId, "2468"));
        await SeedTenantPinAsync(ManagerOversightWebApplicationFactory.TenantAId, PosPinService.DefaultPin);
    }

    [Fact]
    public async Task SuperAdmin_can_reset_any_tenant_pin()
    {
        await EnsureSuperAdminAsync();
        await SeedTenantPinAsync(ManagerOversightWebApplicationFactory.TenantAId, "1357");
        await SeedTenantPinAsync(ManagerOversightWebApplicationFactory.TenantBId, "2468");

        var resetA = await ResetAsSuperAdminAsync(ManagerOversightWebApplicationFactory.TenantASlug);
        Assert.Equal(HttpStatusCode.OK, resetA.StatusCode);
        var resetB = await ResetAsSuperAdminAsync(ManagerOversightWebApplicationFactory.TenantBSlug);
        Assert.Equal(HttpStatusCode.OK, resetB.StatusCode);

        Assert.True(await TenantPinIsDefaultAsync(ManagerOversightWebApplicationFactory.TenantAId));
        Assert.True(await TenantPinIsDefaultAsync(ManagerOversightWebApplicationFactory.TenantBId));
    }

    [Fact]
    public async Task Cashier_cannot_reset_pin()
    {
        await EnsureCashierAsync();
        var cashier = await CreateCashierClientAsync();
        var reset = await cashier.PostAsync("/api/admin/pos-pin/reset", null);
        Assert.Equal(HttpStatusCode.Forbidden, reset.StatusCode);
    }

    [Fact]
    public async Task Admin_audit_returns_filtered_paged_pin_rows()
    {
        await SeedPinAuditRowsAsync();
        var admin = await CreateManagerClientAsync();

        var all = await admin.GetAsync("/api/admin/pos-pin/audit?page=1&pageSize=50");
        Assert.Equal(HttpStatusCode.OK, all.StatusCode);
        using var allDoc = JsonDocument.Parse(await all.Content.ReadAsStringAsync());
        Assert.True(allDoc.RootElement.GetProperty("totalCount").GetInt32() >= 3);
        Assert.Equal(1, allDoc.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(50, allDoc.RootElement.GetProperty("pageSize").GetInt32());

        var failed = await admin.GetAsync("/api/admin/pos-pin/audit?success=false&page=1&pageSize=50");
        using var failedDoc = JsonDocument.Parse(await failed.Content.ReadAsStringAsync());
        Assert.True(failedDoc.RootElement.GetProperty("totalCount").GetInt32() >= 1);
        foreach (var item in failedDoc.RootElement.GetProperty("items").EnumerateArray())
            Assert.False(item.GetProperty("success").GetBoolean());

        var refunds = await admin.GetAsync("/api/admin/pos-pin/audit?action=refund&page=1&pageSize=50");
        using var refundDoc = JsonDocument.Parse(await refunds.Content.ReadAsStringAsync());
        Assert.True(refundDoc.RootElement.GetProperty("totalCount").GetInt32() >= 1);
        foreach (var item in refundDoc.RootElement.GetProperty("items").EnumerateArray())
            Assert.Equal("refund", item.GetProperty("action").GetString());

        var byUser = await admin.GetAsync("/api/admin/pos-pin/audit?userId=pin-audit-user-b&page=1&pageSize=50");
        using var userDoc = JsonDocument.Parse(await byUser.Content.ReadAsStringAsync());
        Assert.Equal(1, userDoc.RootElement.GetProperty("totalCount").GetInt32());
        var row = userDoc.RootElement.GetProperty("items")[0];
        Assert.Equal("pin-audit-user-b", row.GetProperty("userId").GetString());
        Assert.Equal("Ben Cashier", row.GetProperty("userName").GetString());
        Assert.Equal("refund", row.GetProperty("action").GetString());
        Assert.False(row.GetProperty("success").GetBoolean());
        Assert.Equal("10.0.0.2", row.GetProperty("ip").GetString());
        Assert.Equal(ManagerOversightWebApplicationFactory.TenantAId, row.GetProperty("tenantId").GetGuid());

        var paged = await admin.GetAsync("/api/admin/pos-pin/audit?userId=pin-audit-user-a&page=1&pageSize=1");
        using var pagedDoc = JsonDocument.Parse(await paged.Content.ReadAsStringAsync());
        Assert.True(pagedDoc.RootElement.GetProperty("totalCount").GetInt32() >= 2);
        Assert.Equal(1, pagedDoc.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(1, pagedDoc.RootElement.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task Admin_config_get_defaults_put_roundtrip_and_rejects_invalid()
    {
        var admin = await CreateManagerClientAsync();

        var get = await admin.GetAsync("/api/admin/pos-pin/config");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        using var getDoc = JsonDocument.Parse(await get.Content.ReadAsStringAsync());
        Assert.Equal(5, getDoc.RootElement.GetProperty("maxAttempts").GetInt32());
        Assert.Equal(5, getDoc.RootElement.GetProperty("lockoutMinutes").GetInt32());

        var invalidAttempts = await admin.PutAsJsonAsync("/api/admin/pos-pin/config", new { maxAttempts = 2, lockoutMinutes = 5 });
        Assert.Equal(HttpStatusCode.BadRequest, invalidAttempts.StatusCode);

        var invalidLock = await admin.PutAsJsonAsync("/api/admin/pos-pin/config", new { maxAttempts = 5, lockoutMinutes = 31 });
        Assert.Equal(HttpStatusCode.BadRequest, invalidLock.StatusCode);

        var put = await admin.PutAsJsonAsync("/api/admin/pos-pin/config", new { maxAttempts = 7, lockoutMinutes = 12 });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        using var putDoc = JsonDocument.Parse(await put.Content.ReadAsStringAsync());
        Assert.Equal(7, putDoc.RootElement.GetProperty("maxAttempts").GetInt32());
        Assert.Equal(12, putDoc.RootElement.GetProperty("lockoutMinutes").GetInt32());

        var getAfter = await admin.GetAsync("/api/admin/pos-pin/config");
        Assert.Equal(HttpStatusCode.OK, getAfter.StatusCode);
        using var afterDoc = JsonDocument.Parse(await getAfter.Content.ReadAsStringAsync());
        Assert.Equal(7, afterDoc.RootElement.GetProperty("maxAttempts").GetInt32());
        Assert.Equal(12, afterDoc.RootElement.GetProperty("lockoutMinutes").GetInt32());

        var restore = await admin.PutAsJsonAsync("/api/admin/pos-pin/config", new { maxAttempts = 5, lockoutMinutes = 5 });
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
    }

    private async Task SeedPinAuditRowsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (db.AuditLogs.Any(a => a.UserId == "pin-audit-user-a"))
            return;

        var tenantA = ManagerOversightWebApplicationFactory.TenantAId;
        var tenantB = ManagerOversightWebApplicationFactory.TenantBId;
        db.AuditLogs.AddRange(
            PinAuditRow(tenantA, "pin-audit-user-a", "Ada Cashier", "storno", success: true, "10.0.0.1"),
            PinAuditRow(tenantA, "pin-audit-user-a", "Ada Cashier", "storno", success: false, "10.0.0.1"),
            PinAuditRow(tenantA, "pin-audit-user-b", "Ben Cashier", "refund", success: false, "10.0.0.2"),
            PinAuditRow(tenantB, "pin-audit-user-a", "Other Tenant", "storno", success: true, "10.0.0.9"));
        await db.SaveChangesAsync();
    }

    private static AuditLog PinAuditRow(
        Guid tenantId,
        string userId,
        string userName,
        string action,
        bool success,
        string ip) =>
        new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            SessionId = "pin-audit-http",
            UserId = userId,
            UserEmail = $"{userId}@example.com",
            UserRole = "Cashier",
            ActorDisplayName = userName,
            Action = success ? "POS_PIN_VERIFIED" : "POS_PIN_FAILED",
            ActionType = success ? AuditEventType.PosPinVerified : AuditEventType.PosPinFailed,
            EntityType = "PosPin",
            Status = success ? AuditLogStatus.Success : AuditLogStatus.Failed,
            Timestamp = DateTime.UtcNow,
            IpAddress = ip,
            RequestData = $"{{\"action\":\"{action}\",\"ipAddress\":\"{ip}\"}}",
            Description = success ? "POS PIN verified" : "POS PIN verification failed",
        };

    private const string SuperAdminEmail = "super-pin@test.com";
    private const string CashierEmail = "cashier-pin@test.com";
    private const string ExtraUserPassword = "TestPass123!";

    private async Task SeedTenantPinAsync(Guid tenantId, string pin)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hash = PosPinService.HashPin(pin);
        var row = await db.TenantSettings
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Key == PosPinService.HashSettingsKey);
        if (row is null)
        {
            db.TenantSettings.Add(new TenantSetting
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Key = PosPinService.HashSettingsKey,
                Value = hash,
                UpdatedAtUtc = DateTime.UtcNow,
            });
        }
        else
        {
            row.Value = hash;
            row.UpdatedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
    }

    private async Task<bool> TenantPinIsDefaultAsync(Guid tenantId) =>
        await TenantPinMatchesAsync(tenantId, PosPinService.DefaultPin);

    private async Task<bool> TenantPinMatchesAsync(Guid tenantId, string pin)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hash = await db.TenantSettings
            .Where(s => s.TenantId == tenantId && s.Key == PosPinService.HashSettingsKey)
            .Select(s => s.Value)
            .FirstOrDefaultAsync();
        return !string.IsNullOrEmpty(hash) && PosPinService.VerifyHash(hash, pin);
    }

    private async Task EnsureCashierAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (await userManager.FindByEmailAsync(CashierEmail) is not null)
            return;

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(Roles.Cashier))
            await roleManager.CreateAsync(new IdentityRole(Roles.Cashier));

        var cashier = new ApplicationUser
        {
            Id = "cashier-pin-a",
            UserName = CashierEmail,
            Email = CashierEmail,
            FirstName = "Cashier",
            LastName = "Tenant A",
            Role = Roles.Cashier,
            EmployeeNumber = "CASH-PIN-A",
            IsActive = true,
            EmailConfirmed = true,
            CreatedAt = DateTime.UtcNow,
        };
        var created = await userManager.CreateAsync(cashier, ExtraUserPassword);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(cashier, Roles.Cashier);

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.UserTenantMemberships.Add(new UserTenantMembership
        {
            UserId = cashier.Id,
            TenantId = ManagerOversightWebApplicationFactory.TenantAId,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    private async Task EnsureSuperAdminAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (await userManager.FindByEmailAsync(SuperAdminEmail) is not null)
            return;

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(Roles.SuperAdmin))
            await roleManager.CreateAsync(new IdentityRole(Roles.SuperAdmin));

        var admin = new ApplicationUser
        {
            Id = "super-pin",
            UserName = SuperAdminEmail,
            Email = SuperAdminEmail,
            FirstName = "Super",
            LastName = "Admin",
            Role = Roles.SuperAdmin,
            EmployeeNumber = "SA-PIN",
            IsActive = true,
            EmailConfirmed = true,
            CreatedAt = DateTime.UtcNow,
            MustChangePasswordOnNextLogin = false,
        };
        var created = await userManager.CreateAsync(admin, ExtraUserPassword);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(admin, Roles.SuperAdmin);

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.UserTenantMemberships.AddRange(
            new UserTenantMembership
            {
                UserId = admin.Id,
                TenantId = ManagerOversightWebApplicationFactory.TenantAId,
                IsActive = true,
                IsOwner = true,
                CreatedAtUtc = DateTime.UtcNow,
            },
            new UserTenantMembership
            {
                UserId = admin.Id,
                TenantId = ManagerOversightWebApplicationFactory.TenantBId,
                IsActive = true,
                IsOwner = true,
                CreatedAtUtc = DateTime.UtcNow,
            });
        await db.SaveChangesAsync();
    }

    private async Task<HttpClient> CreateManagerClientAsync(string tenantSlug = ManagerOversightWebApplicationFactory.TenantASlug)
    {
        var client = _factory.CreateTenantClient(tenantSlug);
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            loginIdentifier = ManagerOversightWebApplicationFactory.ManagerEmail,
            password = ManagerOversightWebApplicationFactory.ManagerPassword,
            clientApp = "admin",
        });
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = json.RootElement.GetProperty("token").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<HttpClient> CreateCashierClientAsync()
    {
        var client = _factory.CreateTenantClient(ManagerOversightWebApplicationFactory.TenantASlug);
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            loginIdentifier = CashierEmail,
            password = ExtraUserPassword,
            clientApp = "admin",
        });
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = json.RootElement.GetProperty("token").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<HttpResponseMessage> ResetAsSuperAdminAsync(string tenantSlug)
    {
        var client = _factory.CreateTenantClient(tenantSlug);
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            loginIdentifier = SuperAdminEmail,
            password = ExtraUserPassword,
            clientApp = "admin",
        });
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = json.RootElement.GetProperty("token").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client.DefaultRequestHeaders.Remove("X-Tenant-Id");
        client.DefaultRequestHeaders.Add("X-Tenant-Id", tenantSlug);
        return await client.PostAsync("/api/admin/pos-pin/reset", null);
    }
}
