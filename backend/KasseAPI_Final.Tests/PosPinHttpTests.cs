using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.PosPin;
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
        var bad = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "0000", action = "storno" });
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);

        var ok = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "1034", action = "storno" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using var doc = JsonDocument.Parse(await ok.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("token").GetString()));
        Assert.Equal(120, doc.RootElement.GetProperty("expiresInSeconds").GetInt32());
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
