using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KasseAPI_Final.Services.PosPin;
using KasseAPI_Final.Time;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Fiscal Monatsbeleg HTTP 200 checks for PIN override. Requires PostgreSQL (InMemory cannot sign receipts).
/// </summary>
[Collection("OpenApiExportWebHost")]
[Trait("Category", "PostgreSql")]
public sealed class PosPinPostgresHttpTests : IClassFixture<CriticalFlowsPostgresHttpFixture>
{
    private readonly CriticalFlowsPostgresHttpFixture _postgres;

    public PosPinPostgresHttpTests(CriticalFlowsPostgresHttpFixture postgres) =>
        _postgres = postgres;

    [SkippableFact]
    public async Task Cashier_with_valid_pin_token_creates_monatsbeleg()
    {
        Skip.IfNot(_postgres.HasDatabase, _postgres.SkipReason);
        var factory = _postgres.Factory;
        await SetRequiredActionsAsync(factory, ["startbeleg", "monatsbeleg"]);

        var cashier = await CriticalFlowsHttp.LoginAsync(factory, CustomWebApplicationFactory.CashierEmail);
        await AttachPinTokenAsync(cashier, "startbeleg");
        await EnsureStartbelegAsync(cashier);
        await AttachPinTokenAsync(cashier, "monatsbeleg");

        var created = await PostMonatsbelegAsync(cashier, monthsBack: 1);
        var body = await created.Content.ReadAsStringAsync();
        Assert.True(created.StatusCode == HttpStatusCode.OK, $"Expected 200, got {(int)created.StatusCode}: {body}");
        using var doc = JsonDocument.Parse(body);
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("receiptNumber").GetString()));
    }

    [SkippableFact]
    public async Task Manager_without_pin_creates_monatsbeleg()
    {
        Skip.IfNot(_postgres.HasDatabase, _postgres.SkipReason);
        var factory = _postgres.Factory;
        await SetRequiredActionsAsync(factory, []);

        var cashier = await CriticalFlowsHttp.LoginAsync(factory, CustomWebApplicationFactory.CashierEmail);
        await EnsureStartbelegAsync(cashier);

        var manager = await LoginAdminAsync(factory, CustomWebApplicationFactory.ManagerEmail);
        var created = await PostMonatsbelegAsync(manager, monthsBack: 2);
        var body = await created.Content.ReadAsStringAsync();
        Assert.True(created.StatusCode == HttpStatusCode.OK, $"Expected 200, got {(int)created.StatusCode}: {body}");
        using var doc = JsonDocument.Parse(body);
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("receiptNumber").GetString()));
    }

    private static async Task EnsureStartbelegAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/rksv/special-receipts/startbeleg",
            new { cashRegisterId = CustomWebApplicationFactory.CashRegisterId });
        if (response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict)
            return;

        var body = await response.Content.ReadAsStringAsync();
        if ((int)response.StatusCode is 400 or 409
            && body.Contains("Startbeleg", StringComparison.OrdinalIgnoreCase))
            return;

        throw new InvalidOperationException($"Startbeleg setup failed ({(int)response.StatusCode}): {body}");
    }

    private static Task<HttpResponseMessage> PostMonatsbelegAsync(HttpClient client, int monthsBack)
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
                reason = "PIN override postgres test",
            });
    }

    private static async Task AttachPinTokenAsync(HttpClient client, string action)
    {
        var verify = await client.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "1034", action });
        verify.EnsureSuccessStatusCode();
        using var verifyDoc = JsonDocument.Parse(await verify.Content.ReadAsStringAsync());
        var pinToken = verifyDoc.RootElement.GetProperty("token").GetString();
        client.DefaultRequestHeaders.Remove(PosPinService.OverrideHeaderName);
        client.DefaultRequestHeaders.Add(PosPinService.OverrideHeaderName, pinToken);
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

    private static async Task SetRequiredActionsAsync(CustomWebApplicationFactory factory, IReadOnlyList<string> actions)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KasseAPI_Final.Data.AppDbContext>();
        var json = JsonSerializer.Serialize(actions);
        var row = db.TenantSettings.FirstOrDefault(s =>
            s.TenantId == CustomWebApplicationFactory.TenantId && s.Key == PosPinService.RequiredActionsSettingsKey);
        if (row is null)
        {
            db.TenantSettings.Add(new KasseAPI_Final.Models.TenantSetting
            {
                TenantId = CustomWebApplicationFactory.TenantId,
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
