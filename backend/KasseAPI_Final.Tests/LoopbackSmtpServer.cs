using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Minimal loopback SMTP sink for unit tests. Accepts EHLO/MAIL/RCPT/DATA/QUIT and stores DATA payloads.
/// Not a production mail server — EnableSsl must be false on the client.
/// </summary>
internal sealed class LoopbackSmtpServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;
    private readonly ConcurrentBag<string> _payloads = [];
    private int _accepted;

    public LoopbackSmtpServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    public int Port { get; }

    public IReadOnlyCollection<string> Payloads => _payloads;

    public int AcceptedConnections => Volatile.Read(ref _accepted);

    public async Task<string> WaitForPayloadAsync(TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(8));
        while (DateTime.UtcNow < deadline)
        {
            if (_payloads.TryPeek(out var payload))
                return payload;
            await Task.Delay(25).ConfigureAwait(false);
        }

        throw new TimeoutException("SMTP payload was not received.");
    }

    public static string DecodeMime(string payload)
    {
        var decoded = DecodeEntity(payload);
        return decoded + "\n" + DecodeEncodedWords(payload);
    }

    private static string DecodeEntity(string entity)
    {
        var split = SplitHeadersAndBody(entity);
        var headers = UnfoldHeaders(split.Headers);
        var body = split.Body;
        var builder = new StringBuilder();
        builder.AppendLine(DecodeEncodedWords(headers));

        var contentType = HeaderValue(headers, "Content-Type") ?? string.Empty;
        var transfer = HeaderValue(headers, "Content-Transfer-Encoding") ?? string.Empty;
        var boundary = BoundaryFromContentType(contentType);

        if (!string.IsNullOrEmpty(boundary))
        {
            foreach (var part in SplitMultipart(body, boundary))
                builder.AppendLine(DecodeEntity(part));
            return builder.ToString();
        }

        builder.AppendLine(DecodeBody(body, transfer));
        return builder.ToString();
    }

    private static (string Headers, string Body) SplitHeadersAndBody(string entity)
    {
        var normalized = entity.Replace("\r\n", "\n", StringComparison.Ordinal);
        var idx = normalized.IndexOf("\n\n", StringComparison.Ordinal);
        if (idx < 0)
            return (normalized, string.Empty);
        return (normalized[..idx], normalized[(idx + 2)..]);
    }

    private static string UnfoldHeaders(string headers) =>
        System.Text.RegularExpressions.Regex.Replace(headers, @"\n[ \t]+", " ");

    private static string? HeaderValue(string headers, string name)
    {
        foreach (var raw in headers.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
                return line[(name.Length + 1)..].Trim();
        }

        return null;
    }

    private static string? BoundaryFromContentType(string contentType)
    {
        const string marker = "boundary=";
        var idx = contentType.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
            return null;
        var value = contentType[(idx + marker.Length)..].Trim().Trim('"');
        var semi = value.IndexOf(';');
        return semi >= 0 ? value[..semi].Trim().Trim('"') : value;
    }

    private static IEnumerable<string> SplitMultipart(string body, string boundary)
    {
        var marker = "--" + boundary;
        var parts = body.Replace("\r\n", "\n", StringComparison.Ordinal).Split(marker, StringSplitOptions.None);
        foreach (var part in parts)
        {
            var trimmed = part.Trim();
            if (trimmed.Length == 0 || trimmed == "--" || trimmed.StartsWith("--", StringComparison.Ordinal))
                continue;
            yield return trimmed;
        }
    }

    private static string DecodeBody(string body, string transferEncoding)
    {
        if (transferEncoding.Contains("base64", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var compact = new string(body.Where(c => !char.IsWhiteSpace(c)).ToArray());
                return Encoding.UTF8.GetString(Convert.FromBase64String(compact));
            }
            catch (FormatException)
            {
                return body;
            }
        }

        if (transferEncoding.Contains("quoted-printable", StringComparison.OrdinalIgnoreCase))
            return DecodeQuotedPrintable(body);

        return body;
    }

    private static string DecodeQuotedPrintable(string input)
    {
        var unfolded = input.Replace("=\r\n", string.Empty, StringComparison.Ordinal)
            .Replace("=\n", string.Empty, StringComparison.Ordinal);
        var bytes = new List<byte>(unfolded.Length);
        for (var i = 0; i < unfolded.Length; i++)
        {
            if (unfolded[i] == '=' && i + 2 < unfolded.Length
                && IsHex(unfolded[i + 1]) && IsHex(unfolded[i + 2]))
            {
                bytes.Add(Convert.ToByte(unfolded.Substring(i + 1, 2), 16));
                i += 2;
                continue;
            }

            bytes.Add((byte)unfolded[i]);
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static string DecodeEncodedWords(string input)
    {
        return System.Text.RegularExpressions.Regex.Replace(
            input,
            @"=\?([^?]+)\?([bBqQ])\?([^?]*)\?=",
            match =>
            {
                try
                {
                    var charset = Encoding.GetEncoding(match.Groups[1].Value);
                    var kind = match.Groups[2].Value;
                    var data = match.Groups[3].Value;
                    if (kind.Equals("B", StringComparison.OrdinalIgnoreCase))
                        return charset.GetString(Convert.FromBase64String(data));
                    return charset.GetString(DecodeQuotedPrintable(data.Replace('_', ' ')).Select(c => (byte)c).ToArray());
                }
                catch
                {
                    return match.Value;
                }
            });
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try
        {
            _listener.Stop();
        }
        catch
        {
            // listener already stopped
        }

        try
        {
            await _acceptLoop.ConfigureAwait(false);
        }
        catch
        {
            // accept loop cancelled
        }

        _cts.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient? client = null;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
                Interlocked.Increment(ref _accepted);
                _ = Task.Run(() => HandleClientAsync(client), _cts.Token);
            }
            catch (OperationCanceledException)
            {
                client?.Dispose();
                break;
            }
            catch (ObjectDisposedException)
            {
                client?.Dispose();
                break;
            }
            catch
            {
                client?.Dispose();
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client)
    {
        using (client)
        {
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            await using var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true) { NewLine = "\r\n", AutoFlush = true };

            await writer.WriteLineAsync("220 localhost ESMTP").ConfigureAwait(false);

            while (!_cts.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line is null)
                    break;

                if (line.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("HELO", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("250-localhost").ConfigureAwait(false);
                    await writer.WriteLineAsync("250 OK").ConfigureAwait(false);
                    continue;
                }

                if (line.StartsWith("MAIL FROM", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("RCPT TO", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("RSET", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("NOOP", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("250 OK").ConfigureAwait(false);
                    continue;
                }

                if (line.StartsWith("DATA", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>").ConfigureAwait(false);
                    var data = new StringBuilder();
                    while (true)
                    {
                        var dataLine = await reader.ReadLineAsync().ConfigureAwait(false);
                        if (dataLine is null || dataLine == ".")
                            break;
                        if (dataLine.StartsWith("..", StringComparison.Ordinal))
                            dataLine = dataLine[1..];
                        data.AppendLine(dataLine);
                    }

                    _payloads.Add(data.ToString());
                    await writer.WriteLineAsync("250 OK").ConfigureAwait(false);
                    continue;
                }

                if (line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("221 Bye").ConfigureAwait(false);
                    break;
                }

                await writer.WriteLineAsync("250 OK").ConfigureAwait(false);
            }
        }
    }

    private static bool IsHex(char c) =>
        c is >= '0' and <= '9' or >= 'A' and <= 'F' or >= 'a' and <= 'f';
}
