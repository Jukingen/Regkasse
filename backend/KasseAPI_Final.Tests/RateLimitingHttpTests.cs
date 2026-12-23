using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace KasseAPI_Final.Tests;

[Collection("OpenApiExportWebHost")]
public sealed class RateLimitingHttpTests
{
    [Fact]
    public async Task Login_sixth_request_from_same_ip_returns_429_with_retry_after()
    {
        using var factory = CustomWebApplicationFactory.CreateWithRateLimiting();
        var client = factory.CreateTenantClient();

        HttpResponseMessage? last = null;
        for (var i = 0; i < 6; i++)
        {
            last = await PostLoginAsync(client);
        }

        Assert.NotNull(last);
        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
        Assert.True(last.Headers.Contains("Retry-After"));
        Assert.False(string.IsNullOrWhiteSpace(last.Headers.RetryAfter?.ToString()));

        using var doc = JsonDocument.Parse(await last.Content.ReadAsStringAsync());
        Assert.Equal(429, doc.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Too Many Requests", doc.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task PinVerify_sixth_request_returns_429()
    {
        using var factory = CustomWebApplicationFactory.CreateWithRateLimiting();
        var cashier = await LoginCashierAsync(factory);

        HttpResponseMessage? last = null;
        for (var i = 0; i < 6; i++)
        {
            last = await cashier.PostAsJsonAsync("/api/pos/pin/verify", new { pin = "1034", action = "storno" });
        }

        Assert.NotNull(last);
        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
        Assert.True(last.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task General_api_calls_within_limit_return_200()
    {
        using var factory = CustomWebApplicationFactory.CreateWithRateLimiting();
        var cashier = await LoginCashierAsync(factory);

        for (var i = 0; i < 5; i++)
        {
            var response = await cashier.GetAsync("/api/pos/pin/config");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task After_window_resets_login_is_allowed_again()
    {
        using var factory = CustomWebApplicationFactory.CreateWithRateLimiting(authWindowSeconds: 2);
        var client = factory.CreateTenantClient();

        for (var i = 0; i < 5; i++)
        {
            var allowed = await PostLoginAsync(client);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        var blocked = await PostLoginAsync(client);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);

        await Task.Delay(TimeSpan.FromSeconds(2.5));

        var afterReset = await PostLoginAsync(client);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, afterReset.StatusCode);
        Assert.Equal(HttpStatusCode.OK, afterReset.StatusCode);
    }

    private static Task<HttpResponseMessage> PostLoginAsync(HttpClient client) =>
        client.PostAsJsonAsync("/api/Auth/login", new
        {
            loginIdentifier = CustomWebApplicationFactory.CashierEmail,
            password = CustomWebApplicationFactory.Password,
            clientApp = "pos",
        });

    private static async Task<HttpClient> LoginCashierAsync(CustomWebApplicationFactory factory)
    {
        var client = factory.CreateTenantClient();
        var response = await PostLoginAsync(client);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"POS login failed ({(int)response.StatusCode}): {body}");
        }

        using var json = JsonDocument.Parse(body);
        var token = json.RootElement.GetProperty("token").GetString()
            ?? throw new InvalidOperationException("Login response missing token.");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
