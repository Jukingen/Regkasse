using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KasseAPI_Final.Tests;

[Collection("OpenApiExportWebHost")]
public sealed class RefreshTokenReuseHttpTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public RefreshTokenReuseHttpTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Current_refresh_token_rotates_normally()
    {
        var login = await LoginAsync();
        var refresh = await RefreshAsync(login.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        using var json = JsonDocument.Parse(await refresh.Content.ReadAsStringAsync());
        var nextRefresh = json.RootElement.GetProperty("refreshToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(nextRefresh));
        Assert.NotEqual(login.RefreshToken, nextRefresh);

        var me = await GetMeAsync(json.RootElement.GetProperty("token").GetString()!);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Reused_refresh_token_returns_401_revokes_family_and_writes_audit()
    {
        var login = await LoginAsync();
        var firstRefresh = await RefreshAsync(login.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, firstRefresh.StatusCode);

        using var firstJson = JsonDocument.Parse(await firstRefresh.Content.ReadAsStringAsync());
        var successorRefresh = firstJson.RootElement.GetProperty("refreshToken").GetString();
        var successorAccess = firstJson.RootElement.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(successorRefresh));
        Assert.False(string.IsNullOrWhiteSpace(successorAccess));

        var reuse = await RefreshAsync(login.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        using var reuseJson = JsonDocument.Parse(await reuse.Content.ReadAsStringAsync());
        Assert.Equal("refresh_token_reuse_detected", reuseJson.RootElement.GetProperty("code").GetString());

        var successorAttempt = await RefreshAsync(successorRefresh!);
        Assert.Equal(HttpStatusCode.Unauthorized, successorAttempt.StatusCode);

        var me = await GetMeAsync(successorAccess!);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var audit = await db.AuditLogs
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => a.ActionType == AuditEventType.RefreshTokenReuseDetected
                && a.Action == AuditLogActions.REFRESH_TOKEN_REUSE_DETECTED
                && a.UserId == "auth-integration-admin")
            .OrderByDescending(a => a.Timestamp)
            .FirstOrDefaultAsync();

        Assert.NotNull(audit);
        Assert.Equal(AuditLogStatus.Failed, audit!.Status);
        Assert.DoesNotContain(login.RefreshToken, audit.Description ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain(login.RefreshToken, audit.RequestData ?? string.Empty, StringComparison.Ordinal);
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

    private Task<HttpResponseMessage> RefreshAsync(string refreshToken) =>
        _client.PostAsJsonAsync("/api/Auth/refresh", new
        {
            refreshToken,
            clientApp = "admin",
        });

    private async Task<HttpResponseMessage> GetMeAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/Auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await _client.SendAsync(request);
    }
}
