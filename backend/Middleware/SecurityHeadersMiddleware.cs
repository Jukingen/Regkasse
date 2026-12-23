namespace KasseAPI_Final.Middleware;

/// <summary>
/// Adds standard HTTP security response headers. Non-breaking infrastructure middleware.
/// HSTS is applied only outside Development and Staging.
/// </summary>
public sealed class SecurityHeadersMiddleware
{
    internal const string ApiContentSecurityPolicy =
        "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    internal const string SwaggerContentSecurityPolicy =
        "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; frame-ancestors 'none'; base-uri 'self'";

    internal const string HstsValue = "max-age=31536000; includeSubDomains";

    private readonly RequestDelegate _next;
    private readonly IHostEnvironment _environment;

    public SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment environment)
    {
        _next = next;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Indexer (not Add) so re-entry / prior middleware cannot throw on duplicate keys.
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["X-XSS-Protection"] = "1; mode=block";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        context.Response.Headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";
        context.Response.Headers["Content-Security-Policy"] = ResolveContentSecurityPolicy(context.Request.Path);

        if (!_environment.IsDevelopment() && !_environment.IsStaging())
        {
            context.Response.Headers["Strict-Transport-Security"] = HstsValue;
        }

        await _next(context);
    }

    internal static string ResolveContentSecurityPolicy(PathString path)
    {
        if (path.StartsWithSegments("/swagger"))
            return SwaggerContentSecurityPolicy;

        return ApiContentSecurityPolicy;
    }
}
