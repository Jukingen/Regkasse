using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KasseAPI_Final.Models;
using KasseAPI_Final.Tests.Integration;
using Xunit;

namespace KasseAPI_Final.Tests;

[Collection("OpenApiExportWebHost")]
public sealed class AccessTokenLifetimeHttpTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly HttpClient _client;

    public AccessTokenLifetimeHttpTests(TestWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public void AuthOptions_default_access_token_lifetime_is_30_minutes()
    {
        var options = new AuthOptions();
        Assert.Equal(30, options.AccessTokenLifetimeMinutes);
        Assert.Equal(14, options.RefreshTokenLifetimeDays);
    }

    [Fact]
    public async Task Login_issues_access_token_that_expires_after_configured_lifetime()
    {
        var before = DateTime.UtcNow;
        var login = await LoginAsync();
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(login.Token);
        var remaining = jwt.ValidTo - before;
        Assert.InRange(remaining.TotalMinutes, 29, 31);
    }

    [Fact]
    public async Task Refresh_renews_access_token_before_expiry()
    {
        var login = await LoginAsync();

        var refreshResponse = await _client.PostAsJsonAsync("/api/Auth/refresh", new
        {
            refreshToken = login.RefreshToken,
            clientApp = "admin",
        });
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);

        using var json = JsonDocument.Parse(await refreshResponse.Content.ReadAsStringAsync());
        var nextToken = json.RootElement.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(nextToken));
        Assert.NotEqual(login.Token, nextToken);

        var me = await GetMeAsync(nextToken!);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Refresh_renews_access_token_after_access_token_is_rejected()
    {
        var login = await LoginAsync();

        var expiredMe = await GetMeAsync("not-a-valid-access-token");
        Assert.Equal(HttpStatusCode.Unauthorized, expiredMe.StatusCode);

        var refreshResponse = await _client.PostAsJsonAsync("/api/Auth/refresh", new
        {
            refreshToken = login.RefreshToken,
            clientApp = "admin",
        });
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);

        using var json = JsonDocument.Parse(await refreshResponse.Content.ReadAsStringAsync());
        var nextToken = json.RootElement.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(nextToken));

        var me = await GetMeAsync(nextToken!);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    private async Task<(string Token, string RefreshToken)> LoginAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/Auth/login", new
        {
            loginIdentifier = TestWebApplicationFactory.AdminEmail,
            password = TestWebApplicationFactory.AdminPassword,
            clientApp = "admin",
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = json.RootElement.GetProperty("token").GetString();
        var refresh = json.RootElement.GetProperty("refreshToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.False(string.IsNullOrWhiteSpace(refresh));
        return (token!, refresh!);
    }

    private async Task<HttpResponseMessage> GetMeAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/Auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await _client.SendAsync(request);
    }
}
