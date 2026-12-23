using System.Globalization;
using System.Threading.RateLimiting;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Middleware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace KasseAPI_Final.Security;

/// <summary>
/// ASP.NET Core built-in rate limiting: strict <c>auth</c> policy for credential endpoints
/// and a per-user/IP <c>api</c> global limiter for the rest of the HTTP surface.
/// </summary>
public static class ApiRateLimiting
{
    public const string AuthPolicy = "auth";
    public const string ApiPolicy = "api";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectedResponseAsync;

            options.AddPolicy(AuthPolicy, httpContext =>
            {
                var settings = ReadSettings(httpContext);
                if (!settings.Active)
                    return RateLimitPartition.GetNoLimiter("auth-disabled");

                // Per IP and path so login and PIN verify each keep the strict 5/min budget.
                var partitionKey = $"auth:{GetClientIp(httpContext)}:{NormalizePath(httpContext)}";
                return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = settings.AuthPermitLimit,
                    Window = settings.AuthWindow,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                });
            });

            options.AddPolicy(ApiPolicy, httpContext => CreateApiPartition(httpContext));

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
            {
                var path = httpContext.Request.Path.Value ?? string.Empty;
                if (RateLimitingMiddleware.IsExemptPath(path))
                    return RateLimitPartition.GetNoLimiter("exempt");

                return CreateApiPartition(httpContext);
            });
        });

        return services;
    }

    /// <summary>
    /// Authenticated caller → user id partition; otherwise client IP (after forwarded headers).
    /// </summary>
    public static string GetUserOrIpPartitionKey(HttpContext httpContext)
    {
        if (httpContext.User?.Identity?.IsAuthenticated == true)
        {
            var userId = httpContext.User.GetActorUserId();
            if (!string.IsNullOrEmpty(userId))
                return $"user:{userId}";
        }

        return $"ip:{GetClientIp(httpContext)}";
    }

    public static string GetClientIp(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static RateLimitPartition<string> CreateApiPartition(HttpContext httpContext)
    {
        var settings = ReadSettings(httpContext);
        if (!settings.Active)
            return RateLimitPartition.GetNoLimiter("api-disabled");

        return RateLimitPartition.GetFixedWindowLimiter(
            GetUserOrIpPartitionKey(httpContext),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = settings.ApiPermitLimit,
                Window = settings.ApiWindow,
                QueueLimit = 0,
                AutoReplenishment = true,
            });
    }

    private static async ValueTask WriteRejectedResponseAsync(
        OnRejectedContext context,
        CancellationToken cancellationToken)
    {
        var response = context.HttpContext.Response;
        response.StatusCode = StatusCodes.Status429TooManyRequests;

        var retryAfterSeconds = 60;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        }

        response.ContentType = "application/problem+json";
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too Many Requests",
            Detail = "Too many requests. Please try again later.",
            Type = "https://tools.ietf.org/html/rfc6585#section-4",
        };
        problem.Extensions["retryAfter"] = retryAfterSeconds;
        await response.WriteAsJsonAsync(problem, cancellationToken).ConfigureAwait(false);
    }

    private static RateLimitRuntimeSettings ReadSettings(HttpContext httpContext)
    {
        var options = httpContext.RequestServices
            .GetRequiredService<IOptionsMonitor<RateLimitingOptions>>()
            .CurrentValue;

        var active = options.Enabled;
        if (active && OpenApiExportMode.IsEnabled && !options.EnableInTests)
            active = false;

        var apiPermitLimit = options.Limit > 0 ? options.Limit : 100;
        var apiWindowSeconds = options.WindowSeconds > 0 ? options.WindowSeconds : 60;
        var authPermitLimit = options.AuthPermitLimit > 0 ? options.AuthPermitLimit : 5;
        var authWindowSeconds = options.AuthWindowSeconds > 0 ? options.AuthWindowSeconds : 60;

        return new RateLimitRuntimeSettings(
            active,
            authPermitLimit,
            TimeSpan.FromSeconds(authWindowSeconds),
            apiPermitLimit,
            TimeSpan.FromSeconds(apiWindowSeconds));
    }

    private static string NormalizePath(HttpContext httpContext) =>
        (httpContext.Request.Path.Value ?? string.Empty).TrimEnd('/').ToLowerInvariant();

    private readonly record struct RateLimitRuntimeSettings(
        bool Active,
        int AuthPermitLimit,
        TimeSpan AuthWindow,
        int ApiPermitLimit,
        TimeSpan ApiWindow);
}
