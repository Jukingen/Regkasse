using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace KasseAPI_Final.Tests;

/// <summary>
/// QuestPDF embeds subset fonts with Identity-H glyph ids. This reads ToUnicode CMaps
/// and the page content streams so tests can assert the visible report text.
/// </summary>
internal static class PdfGlyphText
{
    public static string Extract(byte[] pdf)
    {
        var objects = ReadObjects(pdf);
        var cmapByObject = new Dictionary<int, Dictionary<int, string>>();
        var fontObjectToCmap = new Dictionary<int, int>();
        var resourceToFontObject = new Dictionary<int, int>();

        foreach (var obj in objects)
        {
            var toUnicode = Regex.Match(obj.Header, @"/ToUnicode\s+(\d+)\s+0\s+R");
            if (toUnicode.Success)
                fontObjectToCmap[obj.Id] = int.Parse(toUnicode.Groups[1].Value);

            if (obj.Header.Contains("/Font", StringComparison.Ordinal))
            {
                foreach (Match font in Regex.Matches(obj.Header, @"/F(\d+)\s+(\d+)\s+0\s+R"))
                    resourceToFontObject[int.Parse(font.Groups[1].Value)] = int.Parse(font.Groups[2].Value);
            }

            if (obj.Data is { Length: > 0 })
            {
                var body = Encoding.Latin1.GetString(obj.Data);
                if (body.Contains("beginbfchar", StringComparison.Ordinal)
                    || body.Contains("beginbfrange", StringComparison.Ordinal))
                {
                    cmapByObject[obj.Id] = ParseCMap(body);
                }
            }
        }

        var text = new StringBuilder();
        foreach (var obj in objects)
        {
            if (obj.Data is not { Length: > 0 })
                continue;
            var body = Encoding.Latin1.GetString(obj.Data);
            if (!body.Contains("BT", StringComparison.Ordinal))
                continue;
            AppendContent(body, text, resourceToFontObject, fontObjectToCmap, cmapByObject);
        }

        return text.ToString();
    }

    private static void AppendContent(
        string body,
        StringBuilder text,
        Dictionary<int, int> resourceToFontObject,
        Dictionary<int, int> fontObjectToCmap,
        Dictionary<int, Dictionary<int, string>> cmapByObject)
    {
        Dictionary<int, string>? current = null;
        foreach (Match token in Regex.Matches(
                     body,
                     @"/F(\d+)\s+[0-9.]+\s+Tf|\[(.*?)\]\s*TJ|<([0-9A-Fa-f]+)>\s*Tj|\(((?:\\.|[^\\)])*)\)\s*Tj",
                     RegexOptions.Singleline))
        {
            if (token.Groups[1].Success)
            {
                var resource = int.Parse(token.Groups[1].Value);
                current = null;
                if (resourceToFontObject.TryGetValue(resource, out var fontObject)
                    && fontObjectToCmap.TryGetValue(fontObject, out var cmapId)
                    && cmapByObject.TryGetValue(cmapId, out var map))
                {
                    current = map;
                }

                continue;
            }

            if (token.Groups[2].Success)
            {
                AppendShow(token.Groups[2].Value, current, text);
                text.Append('\n');
                continue;
            }

            if (token.Groups[3].Success)
            {
                AppendHex(token.Groups[3].Value, current, text);
                text.Append('\n');
                continue;
            }

            if (token.Groups[4].Success)
            {
                text.Append(Unescape(token.Groups[4].Value));
                text.Append('\n');
            }
        }
    }

    private static void AppendShow(string arrayBody, Dictionary<int, string>? map, StringBuilder text)
    {
        foreach (Match piece in Regex.Matches(arrayBody, @"<([0-9A-Fa-f]+)>|\(((?:\\.|[^\\)])*)\)"))
        {
            if (piece.Groups[1].Success)
                AppendHex(piece.Groups[1].Value, map, text);
            else
                text.Append(Unescape(piece.Groups[2].Value));
        }
    }

    private static void AppendHex(string hex, Dictionary<int, string>? map, StringBuilder text)
    {
        if (map is null || hex.Length < 4)
            return;

        for (var i = 0; i + 4 <= hex.Length; i += 4)
        {
            var cid = Convert.ToInt32(hex.Substring(i, 4), 16);
            if (map.TryGetValue(cid, out var glyph))
                text.Append(glyph);
        }
    }

    private static string Unescape(string value)
    {
        var builder = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i + 1 >= value.Length)
            {
                builder.Append(value[i]);
                continue;
            }

            builder.Append(value[++i] switch
            {
                'n' => '\n',
                'r' => '\r',
                't' => '\t',
                var other => other,
            });
        }

        return builder.ToString();
    }

    private static Dictionary<int, string> ParseCMap(string cmap)
    {
        var map = new Dictionary<int, string>();
        foreach (Match section in Regex.Matches(cmap, @"beginbfchar\s*(.*?)\s*endbfchar", RegexOptions.Singleline))
        {
            foreach (Match pair in Regex.Matches(section.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
                map[Convert.ToInt32(pair.Groups[1].Value, 16)] = DecodeUtf16(pair.Groups[2].Value);
        }

        foreach (Match section in Regex.Matches(cmap, @"beginbfrange\s*(.*?)\s*endbfrange", RegexOptions.Singleline))
        {
            var body = section.Groups[1].Value;
            foreach (Match range in Regex.Matches(
                         body,
                         @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
            {
                var start = Convert.ToInt32(range.Groups[1].Value, 16);
                var end = Convert.ToInt32(range.Groups[2].Value, 16);
                var dest = DecodeUtf16(range.Groups[3].Value);
                for (var cid = start; cid <= end; cid++)
                    map[cid] = Offset(dest, cid - start);
            }

            foreach (Match arrayRange in Regex.Matches(
                         body,
                         @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*\[(.*?)\]",
                         RegexOptions.Singleline))
            {
                var start = Convert.ToInt32(arrayRange.Groups[1].Value, 16);
                var values = Regex.Matches(arrayRange.Groups[3].Value, @"<([0-9A-Fa-f]+)>");
                for (var i = 0; i < values.Count; i++)
                    map[start + i] = DecodeUtf16(values[i].Groups[1].Value);
            }
        }

        return map;
    }

    private static string Offset(string dest, int delta)
    {
        if (delta == 0 || dest.Length == 0)
            return dest;
        var chars = dest.ToCharArray();
        chars[^1] = (char)(chars[^1] + delta);
        return new string(chars);
    }

    private static string DecodeUtf16(string hex)
    {
        if (hex.Length % 4 != 0)
            return string.Empty;
        var bytes = new byte[hex.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return Encoding.BigEndianUnicode.GetString(bytes);
    }

    private readonly record struct PdfObject(int Id, string Header, byte[]? Data);

    private static List<PdfObject> ReadObjects(byte[] pdf)
    {
        var objects = new List<PdfObject>();
        var i = 0;
        while (i < pdf.Length - 8)
        {
            var at = IndexOfAscii(pdf, " 0 obj", i);
            if (at < 0)
                break;

            var numberEnd = at;
            var numberStart = at - 1;
            while (numberStart >= 0 && pdf[numberStart] is >= (byte)'0' and <= (byte)'9')
                numberStart--;
            if (numberStart == numberEnd - 1
                || (numberStart >= 0 && pdf[numberStart] is not (byte)'\n' and not (byte)'\r'))
            {
                i = at + 6;
                continue;
            }

            var id = int.Parse(Encoding.ASCII.GetString(pdf[(numberStart + 1)..numberEnd]));
            var headerStart = at + " 0 obj".Length;
            var windowEnd = Math.Min(pdf.Length, headerStart + 8192);
            var window = Encoding.Latin1.GetString(pdf[headerStart..windowEnd]);
            var streamRel = window.IndexOf("stream", StringComparison.Ordinal);
            var endRel = window.IndexOf("endobj", StringComparison.Ordinal);
            if (streamRel >= 0 && (endRel < 0 || streamRel < endRel))
            {
                var header = window[..streamRel];
                var lengthMatch = Regex.Match(header, @"/Length\s+(\d+)");
                if (!lengthMatch.Success)
                {
                    i = headerStart + streamRel + 6;
                    continue;
                }

                var dataStart = headerStart + streamRel + "stream".Length;
                if (dataStart < pdf.Length && pdf[dataStart] == (byte)'\r')
                    dataStart++;
                if (dataStart < pdf.Length && pdf[dataStart] == (byte)'\n')
                    dataStart++;
                var length = int.Parse(lengthMatch.Groups[1].Value);
                if (dataStart + length > pdf.Length)
                    break;

                var raw = pdf[dataStart..(dataStart + length)];
                var data = header.Contains("/FlateDecode", StringComparison.Ordinal) ? Inflate(raw) : raw;
                objects.Add(new PdfObject(id, header, data));
                i = dataStart + length;
                continue;
            }

            if (endRel >= 0)
            {
                objects.Add(new PdfObject(id, window[..endRel], null));
                i = headerStart + endRel + "endobj".Length;
                continue;
            }

            i = at + 6;
        }

        return objects;
    }

    private static byte[] Inflate(byte[] raw)
    {
        if (raw.Length >= 2 && raw[0] == 0x78)
        {
            try
            {
                using var input = new MemoryStream(raw, 2, raw.Length - 2, writable: false);
                using var deflate = new DeflateStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                deflate.CopyTo(output);
                return output.ToArray();
            }
            catch (InvalidDataException)
            {
                // Fall through to the zlib wrapper.
            }
        }

        using var zlibInput = new MemoryStream(raw, writable: false);
        using var zlib = new ZLibStream(zlibInput, CompressionMode.Decompress);
        using var zlibOutput = new MemoryStream();
        zlib.CopyTo(zlibOutput);
        return zlibOutput.ToArray();
    }

    private static int IndexOfAscii(byte[] pdf, string value, int start)
    {
        var pattern = Encoding.ASCII.GetBytes(value);
        for (var i = start; i <= pdf.Length - pattern.Length; i++)
        {
            var match = true;
            for (var j = 0; j < pattern.Length; j++)
            {
                if (pdf[i + j] != pattern[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
                return i;
        }

        return -1;
    }
}
