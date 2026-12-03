using System.IO.Compression;
using System.Text;
using Xunit;

namespace KasseAPI_Final.Tests;

internal static class ExportFileProbe
{
    public static string ReadSheet(Stream xlsx)
    {
        xlsx.Position = 0;
        using var zip = new ZipArchive(xlsx, ZipArchiveMode.Read, leaveOpen: true);
        var entry = zip.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
