using System.Net;
using KasseAPI_Final.Middleware;
using KasseAPI_Final.Tests.Integration;
using Xunit;

namespace KasseAPI_Final.Tests;

[Collection("OpenApiExportWebHost")]
public sealed class SecurityHeadersHttpTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly HttpClient _client;

    public SecurityHeadersHttpTests(TestWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Api_response_includes_security_headers()
    {
        var response = await _client.GetAsync("/api/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", GetHeader(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", GetHeader(response, "X-Frame-Options"));
        Assert.Equal("strict-origin-when-cross-origin", GetHeader(response, "Referrer-Policy"));
        Assert.Equal(SecurityHeadersMiddleware.ApiContentSecurityPolicy, GetHeader(response, "Content-Security-Policy"));
    }

    [Fact]
    public async Task Development_response_does_not_include_hsts()
    {
        var response = await _client.GetAsync("/api/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
        Assert.False(response.Content.Headers.Contains("Strict-Transport-Security"));
    }

    private static string GetHeader(HttpResponseMessage response, string name)
    {
        if (response.Headers.TryGetValues(name, out var values))
            return string.Join(",", values);
        if (response.Content.Headers.TryGetValues(name, out var contentValues))
            return string.Join(",", contentValues);
        return string.Empty;
    }
}
