namespace KasseAPI_Final.Http;

/// <summary>
/// Client disconnect (nginx-style 499). Not an API failure and not an error metric.
/// </summary>
internal static class ClientClosedRequest
{
    public const int StatusCode = 499;

    public static bool IsStatus(int statusCode) => statusCode == StatusCode;

    /// <summary>
    /// True when the client aborted the HTTP request and the failure is that cancellation.
    /// Other <see cref="OperationCanceledException"/> values stay real errors.
    /// </summary>
    public static bool IsAbort(HttpContext context, Exception exception) =>
        exception is OperationCanceledException
        && context.RequestAborted.IsCancellationRequested;

    public static void TrySetStatus(HttpContext context)
    {
        if (!context.Response.HasStarted)
            context.Response.StatusCode = StatusCode;
    }
}
