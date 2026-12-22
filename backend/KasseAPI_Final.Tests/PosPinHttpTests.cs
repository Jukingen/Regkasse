using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.PosPin;
using Microsoft.Extensions.Caching.Memory;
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

    private void ClearCashierPinAttempts()
    {
        var cache = _posFactory.Services.GetRequiredService<IMemoryCache>();
        var tenantId = CustomWebApplicationFactory.TenantId;
        var userId = CustomWebApplicationFactory.CashierUserId;
        cache.Remove($"pospin:fail:{tenantId:D}:{userId}");
        cache.Remove($"pospin:lock:{tenantId:D}:{userId}");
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
