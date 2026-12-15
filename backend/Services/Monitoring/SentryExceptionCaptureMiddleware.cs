
using KasseAPI_Final.Http;
using Sentry;

namespace KasseAPI_Final.Services.Monitoring;

/// <summary>
/// Global unhandled-exception capture for Sentry. Rethrows so API error bodies stay unchanged.
/// Health probes and <c>/metrics</c> are not reported.
/// Client disconnect (<see cref="ClientClosedRequest"/>) is not an error and is not sent to Sentry.
/// </summary>
internal sealed class SentryExceptionCaptureMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<SentryExceptionCaptureMiddleware> _logger;

    public SentryExceptionCaptureMiddleware(
        RequestDelegate next,
        ILogger<SentryExceptionCaptureMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception) when (ClientClosedRequest.IsAbort(context, exception))
        {
            ClientClosedRequest.TrySetStatus(context);
            _logger.LogInformation(
                "API client closed request: {Method} {Path} - {StatusCode}",
                context.Request.Method,
                context.Request.Path.Value,
                context.Response.HasStarted
                    ? context.Response.StatusCode
                    : ClientClosedRequest.StatusCode);
        }
        catch (Exception exception)
        {
            if (!SentryPiiScrubber.IsIgnoredPath(context.Request.Path.Value))
                SentrySdk.CaptureException(exception);
            throw;
        }
    }
}
