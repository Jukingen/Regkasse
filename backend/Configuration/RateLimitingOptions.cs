namespace KasseAPI_Final.Configuration;

/// <summary>
/// Global HTTP rate limiting. Disabled by default; enable in Production.
/// Built-in ASP.NET Core limiter uses <see cref="AuthPermitLimit"/> / <see cref="Limit"/>.
/// Legacy <c>RateLimitingMiddleware</c> still uses IP + path with <see cref="Limit"/>.
/// Does not alter API contracts — excess traffic receives HTTP 429.
/// </summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>When false, middleware and the built-in limiter are no-ops (legacy middleware also skips Development).</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Integration-test host sets OpenAPI export mode. Keep the built-in limiter off unless a test opts in.
    /// </summary>
    public bool EnableInTests { get; set; }

    /// <summary>Max general API requests per user (or IP) within <see cref="WindowSeconds"/>.</summary>
    public int Limit { get; set; } = 100;

    /// <summary>Fixed window length in seconds for the general API limiter.</summary>
    public int WindowSeconds { get; set; } = 60;

    /// <summary>Max login / PIN / password-reset requests per client IP and path within <see cref="AuthWindowSeconds"/>.</summary>
    public int AuthPermitLimit { get; set; } = 5;

    /// <summary>Fixed window length in seconds for the auth limiter.</summary>
    public int AuthWindowSeconds { get; set; } = 60;
}
