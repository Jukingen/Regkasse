using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using KasseAPI_Final.Tests.Integration;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace KasseAPI_Final.Tests;

[Collection("OpenApiExportWebHost")]
public sealed class JwtHardeningHttpTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public JwtHardeningHttpTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Me_without_authorization_header_returns_401()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/Auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_with_hs256_bearer_token_returns_200()
    {
        var client = _factory.CreateClient();
        var token = await LoginAsync(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/Auth/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Me_with_hs512_bearer_token_returns_401()
    {
        var client = _factory.CreateClient();
        var token = IssueToken(SecurityAlgorithms.HmacSha512);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/Auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_with_alg_none_bearer_token_returns_401()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateAlgNoneToken());

        var response = await client.GetAsync("/api/Auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_with_query_string_token_and_no_authorization_header_returns_401()
    {
        var loginClient = _factory.CreateClient();
        var token = await LoginAsync(loginClient);

        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/Auth/me?access_token=" + Uri.EscapeDataString(token));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<string> LoginAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/Auth/login", new
        {
            loginIdentifier = TestWebApplicationFactory.AdminEmail,
            password = TestWebApplicationFactory.AdminPassword,
            clientApp = "admin",
        });
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(body);
        var token = json.RootElement.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));
        return token!;
    }

    private static string IssueToken(string algorithm)
    {
        var key = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(TestWebApplicationFactory.JwtSecretKey));
        var token = new JwtSecurityToken(
            issuer: TestWebApplicationFactory.JwtIssuer,
            audience: TestWebApplicationFactory.JwtAudience,
            claims:
            [
                new Claim("sub", "auth-integration-admin"),
                new Claim("userId", "auth-integration-admin"),
                new Claim("role", "SuperAdmin"),
            ],
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, algorithm));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string CreateAlgNoneToken()
    {
        static string B64(string json) =>
            Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));

        var header = B64("""{"alg":"none","typ":"JWT"}""");
        var payload = B64(
            $$"""
            {"sub":"auth-integration-admin","userId":"auth-integration-admin","role":"SuperAdmin","iss":"{{TestWebApplicationFactory.JwtIssuer}}","aud":"{{TestWebApplicationFactory.JwtAudience}}","exp":{{DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds()}}}
            """);
        return $"{header}.{payload}.";
    }
}
