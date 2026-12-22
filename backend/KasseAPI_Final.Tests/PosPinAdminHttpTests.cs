using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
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
        using var resetDoc = JsonDocument.Parse(await reset.Content.ReadAsStringAsync());
        Assert.True(resetDoc.RootElement.GetProperty("isDefault").GetBoolean());

        var audit = await admin.GetAsync("/api/admin/pos-pin/audit");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
    }

    private async Task<HttpClient> CreateManagerClientAsync()
    {
        var client = _factory.CreateTenantClient(ManagerOversightWebApplicationFactory.TenantASlug);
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
}
