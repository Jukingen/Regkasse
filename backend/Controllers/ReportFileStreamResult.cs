using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>Writes a download to the response body without buffering the whole file first.</summary>
public sealed class ReportFileStreamResult : IActionResult
{
    private readonly string _contentType;
    private readonly string _fileName;
    private readonly Func<Stream, CancellationToken, Task> _write;

    public ReportFileStreamResult(string contentType, string fileName, Func<Stream, CancellationToken, Task> write)
    {
        _contentType = contentType;
        _fileName = fileName;
        _write = write;
    }

    public async Task ExecuteResultAsync(ActionContext context)
    {
        var response = context.HttpContext.Response;
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = _contentType;
        var escaped = _fileName.Replace("\"", string.Empty, StringComparison.Ordinal);
        response.Headers.ContentDisposition = $"attachment; filename=\"{escaped}\"";
        await _write(response.Body, context.HttpContext.RequestAborted).ConfigureAwait(false);
    }
}
