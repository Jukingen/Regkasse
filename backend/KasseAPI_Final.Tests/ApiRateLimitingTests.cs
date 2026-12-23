using System.Net;
using System.Security.Claims;
using KasseAPI_Final.Security;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class ApiRateLimitingTests
{
    [Fact]
    public void Partition_key_uses_user_id_when_authenticated()
    {
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("userId", "cashier-1")],
            authenticationType: "Bearer"));
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.10");

        Assert.Equal("user:cashier-1", ApiRateLimiting.GetUserOrIpPartitionKey(context));
    }

    [Fact]
    public void Partition_key_uses_ip_when_anonymous()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.10");

        Assert.Equal("ip:203.0.113.10", ApiRateLimiting.GetUserOrIpPartitionKey(context));
    }
}
