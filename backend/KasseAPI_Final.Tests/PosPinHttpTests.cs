using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.PosPin;
using KasseAPI_Final.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KasseAPI_Final.Tests;

[Collection("OpenApiExportWebHost")]
public sealed class PosPinHttpTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _posFactory;

    public PosPinHttpTests(CustomWebApplicationFactory posFactory)
    {
        _posFactory = posFactory;
    }

    [Fact]
    public async Task Verify_wrong_pin_returns_401_and_correct_pin_returns_token()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);
        ClearCashierPinAttempts();
        var bad = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "0000", action = "storno" });
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        using var badDoc = JsonDocument.Parse(await bad.Content.ReadAsStringAsync());
        Assert.Equal("POS_PIN_WRONG", badDoc.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(4, badDoc.RootElement.GetProperty("remainingAttempts").GetInt32());
        Assert.False(badDoc.RootElement.GetProperty("isLocked").GetBoolean());
        Assert.Equal(0, badDoc.RootElement.GetProperty("lockoutRemainingSeconds").GetInt32());

        var ok = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "1034", action = "storno" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using var doc = JsonDocument.Parse(await ok.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("token").GetString()));
        Assert.Equal(120, doc.RootElement.GetProperty("expiresInSeconds").GetInt32());
    }

    [Fact]
    public async Task Status_returns_remaining_attempts_and_lockout_after_failures()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);
        ClearCashierPinAttempts();

        var fresh = await cashier.GetAsync("/api/pos/pin/status");
        Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
        using var freshDoc = JsonDocument.Parse(await fresh.Content.ReadAsStringAsync());
        Assert.False(freshDoc.RootElement.GetProperty("isLocked").GetBoolean());
        Assert.Equal(5, freshDoc.RootElement.GetProperty("remainingAttempts").GetInt32());
        Assert.Equal(0, freshDoc.RootElement.GetProperty("lockoutRemainingSeconds").GetInt32());
        Assert.Equal(300, freshDoc.RootElement.GetProperty("lockoutDurationSeconds").GetInt32());

        var firstFail = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "0000", action = "storno" });
        Assert.Equal(HttpStatusCode.Unauthorized, firstFail.StatusCode);

        var afterFail = await cashier.GetAsync("/api/pos/pin/status");
        using var afterFailDoc = JsonDocument.Parse(await afterFail.Content.ReadAsStringAsync());
        Assert.False(afterFailDoc.RootElement.GetProperty("isLocked").GetBoolean());
        Assert.Equal(4, afterFailDoc.RootElement.GetProperty("remainingAttempts").GetInt32());

        for (var i = 0; i < 4; i++)
        {
            var fail = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "0000", action = "storno" });
            Assert.Equal(HttpStatusCode.Unauthorized, fail.StatusCode);
        }

        var lockedStatus = await cashier.GetAsync("/api/pos/pin/status");
        using var lockedDoc = JsonDocument.Parse(await lockedStatus.Content.ReadAsStringAsync());
        Assert.True(lockedDoc.RootElement.GetProperty("isLocked").GetBoolean());
        Assert.Equal(0, lockedDoc.RootElement.GetProperty("remainingAttempts").GetInt32());
        Assert.InRange(lockedDoc.RootElement.GetProperty("lockoutRemainingSeconds").GetInt32(), 1, 300);

        var lockedVerify = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "1034", action = "storno" });
        Assert.Equal(HttpStatusCode.TooManyRequests, lockedVerify.StatusCode);
        using var lockedVerifyDoc = JsonDocument.Parse(await lockedVerify.Content.ReadAsStringAsync());
        Assert.Equal("POS_PIN_LOCKED", lockedVerifyDoc.RootElement.GetProperty("errorCode").GetString());
        Assert.True(lockedVerifyDoc.RootElement.GetProperty("isLocked").GetBoolean());
        Assert.Equal(0, lockedVerifyDoc.RootElement.GetProperty("remainingAttempts").GetInt32());
        Assert.InRange(lockedVerifyDoc.RootElement.GetProperty("lockoutRemainingSeconds").GetInt32(), 1, 300);

        ClearCashierPinAttempts();
        var unlocked = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "1034", action = "storno" });
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
    }

    [Fact]
    public async Task Failed_pin_verify_writes_audit_with_cashier_user_id_and_action()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);
        ClearCashierPinAttempts();

        var bad = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "0000", action = "nullbeleg" });
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);

        var row = LatestPinAuditRow("nullbeleg");
        Assert.Equal(CustomWebApplicationFactory.CashierUserId, row.UserId);
        Assert.Equal(AuditEventType.PosPinFailed, row.ActionType);
        Assert.Equal("POS_PIN_FAILED", row.Action);
        Assert.Equal("nullbeleg", row.EntityName);
        Assert.Contains("\"action\":\"nullbeleg\"", row.RequestData ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(AuditLogStatus.Failed, row.Status);
    }

    [Fact]
    public async Task Successful_pin_verify_writes_audit_with_cashier_user_id_and_action()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);
        ClearCashierPinAttempts();

        var ok = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "1034", action = "monatsbeleg" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        var row = LatestPinAuditRow("monatsbeleg");
        Assert.Equal(CustomWebApplicationFactory.CashierUserId, row.UserId);
        Assert.Equal(AuditEventType.PosPinVerified, row.ActionType);
        Assert.Equal("POS_PIN_VERIFIED", row.Action);
        Assert.Equal("monatsbeleg", row.EntityName);
        Assert.Contains("\"action\":\"monatsbeleg\"", row.RequestData ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(AuditLogStatus.Success, row.Status);
    }

    [Fact]
    public async Task Admin_audit_query_returns_user_id_and_action_from_verify()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);
        ClearCashierPinAttempts();

        var bad = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "0000", action = "cashDrawerOpen" });
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        var ok = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "1034", action = "cashDrawerOpen" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        var admin = await LoginAdminAsync(_posFactory, CustomWebApplicationFactory.ManagerEmail);
        var audit = await admin.GetAsync("/api/admin/pos-pin/audit?userId=pos-http-cashier&action=cashDrawerOpen&page=1&pageSize=50");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        using var doc = JsonDocument.Parse(await audit.Content.ReadAsStringAsync());
        var items = doc.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.True(items.Length >= 2);
        Assert.Contains(items, item =>
            item.GetProperty("userId").GetString() == CustomWebApplicationFactory.CashierUserId
            && item.GetProperty("action").GetString() == "cashDrawerOpen"
            && item.GetProperty("success").GetBoolean() == false);
        Assert.Contains(items, item =>
            item.GetProperty("userId").GetString() == CustomWebApplicationFactory.CashierUserId
            && item.GetProperty("action").GetString() == "cashDrawerOpen"
            && item.GetProperty("success").GetBoolean() == true);
        Assert.All(items, item =>
        {
            Assert.True(item.TryGetProperty("userName", out _));
            Assert.True(item.TryGetProperty("ip", out _));
        });
    }

    [Fact]
    public async Task Gated_storno_requires_override_token()
    {
        await SetRequiredActionsAsync(_posFactory, CustomWebApplicationFactory.TenantId, ["storno"]);
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);

        var blocked = await cashier.PostAsJsonAsync("/api/pos/storno", new { paymentId = Guid.NewGuid(), reason = "test" });
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        using var blockedDoc = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync());
        Assert.Equal("POS_PIN_REQUIRED", blockedDoc.RootElement.GetProperty("code").GetString());

        var verify = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "1034", action = "storno" });
        verify.EnsureSuccessStatusCode();
        using var verifyDoc = JsonDocument.Parse(await verify.Content.ReadAsStringAsync());
        var pinToken = verifyDoc.RootElement.GetProperty("token").GetString();
        cashier.DefaultRequestHeaders.Remove(PosPinService.OverrideHeaderName);
        cashier.DefaultRequestHeaders.Add(PosPinService.OverrideHeaderName, pinToken);

        var allowed = await cashier.PostAsJsonAsync("/api/pos/storno", new { paymentId = Guid.NewGuid(), reason = "test" });
        Assert.NotEqual(HttpStatusCode.Forbidden, allowed.StatusCode);
    }

    [Fact]
    public async Task Cashier_without_pin_on_monatsbeleg_returns_403()
    {
        await SetRequiredActionsAsync(_posFactory, CustomWebApplicationFactory.TenantId, ["monatsbeleg"]);
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);

        var blocked = await PostMonatsbelegAsync(cashier);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        using var doc = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync());
        Assert.Equal("POS_PIN_REQUIRED", doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Cashier_with_valid_pin_token_is_not_forbidden_on_monatsbeleg()
    {
        await SetRequiredActionsAsync(_posFactory, CustomWebApplicationFactory.TenantId, ["monatsbeleg"]);
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);
        await AttachPinTokenAsync(cashier, "monatsbeleg");

        var created = await PostMonatsbelegAsync(cashier, monthsBack: 1);
        Assert.NotEqual(HttpStatusCode.Forbidden, created.StatusCode);
    }

    [Fact]
    public async Task Cashier_with_expired_pin_token_on_monatsbeleg_returns_403()
    {
        await SetRequiredActionsAsync(_posFactory, CustomWebApplicationFactory.TenantId, ["monatsbeleg"]);
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);
        var expired = IssueOverrideToken(
            CustomWebApplicationFactory.CashierUserId,
            CustomWebApplicationFactory.TenantId,
            DateTime.UtcNow.AddMinutes(-1));
        cashier.DefaultRequestHeaders.Remove(PosPinService.OverrideHeaderName);
        cashier.DefaultRequestHeaders.Add(PosPinService.OverrideHeaderName, expired);

        var blocked = await PostMonatsbelegAsync(cashier);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        using var doc = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync());
        Assert.Equal("POS_PIN_REQUIRED", doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Cashier_with_wrong_tenant_pin_token_on_monatsbeleg_returns_403()
    {
        await SetRequiredActionsAsync(_posFactory, CustomWebApplicationFactory.TenantId, ["monatsbeleg"]);
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);
        var foreign = IssueOverrideToken(
            CustomWebApplicationFactory.CashierUserId,
            Guid.Parse("bbbbbbbb-cccc-dddd-eeee-ffffffffffff"),
            DateTime.UtcNow.AddMinutes(2));
        cashier.DefaultRequestHeaders.Remove(PosPinService.OverrideHeaderName);
        cashier.DefaultRequestHeaders.Add(PosPinService.OverrideHeaderName, foreign);

        var blocked = await PostMonatsbelegAsync(cashier);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        using var doc = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync());
        Assert.Equal("POS_PIN_REQUIRED", doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Manager_without_pin_is_not_forbidden_on_monatsbeleg()
    {
        await SetRequiredActionsAsync(_posFactory, CustomWebApplicationFactory.TenantId, []);
        var manager = await LoginAdminAsync(_posFactory, CustomWebApplicationFactory.ManagerEmail);

        var created = await PostMonatsbelegAsync(manager, monthsBack: 2);
        Assert.NotEqual(HttpStatusCode.Forbidden, created.StatusCode);
    }

    [Fact]
    public async Task Cashier_without_pin_on_non_gated_endpoint_returns_403()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_posFactory, CustomWebApplicationFactory.CashierEmail);
        var denied = await cashier.GetAsync("/api/company/settings");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var body = await denied.Content.ReadAsStringAsync();
        Assert.DoesNotContain("POS_PIN_REQUIRED", body, StringComparison.Ordinal);
    }

    private static Task<HttpResponseMessage> PostMonatsbelegAsync(HttpClient client, int monthsBack = 1)
    {
        var vienna = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, PostgreSqlUtcDateTime.AustriaTimeZone);
        var target = vienna.AddMonths(-monthsBack);
        return client.PostAsJsonAsync(
            "/api/rksv/special-receipts/monatsbeleg?force=true",
            new
            {
                cashRegisterId = CustomWebApplicationFactory.CashRegisterId,
                year = target.Year,
                month = target.Month,
                reason = "PIN override test",
            });
    }

    private async Task AttachPinTokenAsync(HttpClient client, string action)
    {
        ClearCashierPinAttempts();
        var verify = await client.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "1034", action });
        verify.EnsureSuccessStatusCode();
        using var verifyDoc = JsonDocument.Parse(await verify.Content.ReadAsStringAsync());
        var pinToken = verifyDoc.RootElement.GetProperty("token").GetString();
        client.DefaultRequestHeaders.Remove(PosPinService.OverrideHeaderName);
        client.DefaultRequestHeaders.Add(PosPinService.OverrideHeaderName, pinToken);
    }

    private string IssueOverrideToken(string userId, Guid tenantId, DateTime expiresAtUtc)
    {
        using var scope = _posFactory.Services.CreateScope();
        var issuer = scope.ServiceProvider.GetRequiredService<IJwtAccessTokenIssuer>();
        return issuer.IssueToken(
            [
                new Claim("userId", userId),
                new Claim(JwtRegisteredClaimNames.Sub, userId),
                new Claim("tenant_id", tenantId.ToString("D")),
                new Claim("scope", PosPinService.OverrideScope),
            ],
            Guid.NewGuid().ToString("N"),
            Guid.NewGuid(),
            expiresAtUtc);
    }

    private static async Task<HttpClient> LoginAdminAsync(CustomWebApplicationFactory factory, string email)
    {
        var client = factory.CreateTenantClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            loginIdentifier = email,
            password = CustomWebApplicationFactory.Password,
            clientApp = "admin",
        });
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Admin login failed ({(int)response.StatusCode}): {body}");

        using var json = JsonDocument.Parse(body);
        var token = json.RootElement.GetProperty("token").GetString()
            ?? throw new InvalidOperationException("Login response missing token.");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private AuditLog LatestPinAuditRow(string action)
    {
        using var scope = _posFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var needle = $"\"action\":\"{action}\"";
        return db.AuditLogs
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => a.TenantId == CustomWebApplicationFactory.TenantId
                && (a.ActionType == AuditEventType.PosPinVerified || a.ActionType == AuditEventType.PosPinFailed)
                && a.UserId == CustomWebApplicationFactory.CashierUserId
                && a.RequestData != null
                && a.RequestData.Contains(needle))
            .OrderByDescending(a => a.Timestamp)
            .First();
    }

    private void ClearCashierPinAttempts()
    {
        using var scope = _posFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenantId = CustomWebApplicationFactory.TenantId;
        var userId = CustomWebApplicationFactory.CashierUserId;
        var rows = db.PosPinAttempts
            .IgnoreQueryFilters()
            .Where(a => a.TenantId == tenantId && a.UserId == userId)
            .ToList();
        if (rows.Count == 0)
            return;
        db.PosPinAttempts.RemoveRange(rows);
        db.SaveChanges();
    }

    private static async Task SetRequiredActionsAsync(
        CustomWebApplicationFactory factory,
        Guid tenantId,
        IReadOnlyList<string> actions)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var json = JsonSerializer.Serialize(actions);
        var row = db.TenantSettings.FirstOrDefault(s => s.TenantId == tenantId && s.Key == PosPinService.RequiredActionsSettingsKey);
        if (row is null)
        {
            db.TenantSettings.Add(new TenantSetting
            {
                TenantId = tenantId,
                Key = PosPinService.RequiredActionsSettingsKey,
                Value = json,
            });
        }
        else
        {
            row.Value = json;
        }

        await db.SaveChangesAsync();
    }
}
