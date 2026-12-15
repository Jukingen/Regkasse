using KasseAPI_Final.Http;
using KasseAPI_Final.Services.Monitoring;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class ClientClosedRequestTests
{
    [Fact]
    public async Task SentryMiddleware_ClientAbort_DoesNotRethrow_AndSets499()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/admin/activities/stream";
        context.RequestAborted = cts.Token;
        var middleware = new SentryExceptionCaptureMiddleware(
            _ => throw new OperationCanceledException(cts.Token),
            NullLogger<SentryExceptionCaptureMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(ClientClosedRequest.StatusCode, context.Response.StatusCode);
    }

    [Fact]
    public async Task SentryMiddleware_OtherException_Rethrows()
    {
        var middleware = new SentryExceptionCaptureMiddleware(
            _ => throw new InvalidOperationException("boom"),
            NullLogger<SentryExceptionCaptureMiddleware>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => middleware.InvokeAsync(new DefaultHttpContext()));
        Assert.Equal("boom", ex.Message);
    }
}
