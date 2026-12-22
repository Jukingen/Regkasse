using KasseAPI_Final.Configuration;
using KasseAPI_Final.Services.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class EmailServiceCoverageTests
{
    [Fact]
    public void IsConfigured_RequiresHostAndFrom()
    {
        Assert.False(Create(new EmailSmtpOptions()).IsConfigured);
        Assert.False(Create(new EmailSmtpOptions { Host = "smtp.test" }).IsConfigured);
        Assert.False(Create(new EmailSmtpOptions { From = "noreply@regkasse.at" }).IsConfigured);
        Assert.True(Create(Configured("127.0.0.1", 25)).IsConfigured);
    }

    [Fact]
    public async Task TrySendHtmlAsync_WhenUnconfigured_ReturnsFalse()
    {
        var sut = Create(new EmailSmtpOptions());
        Assert.False(await sut.TrySendHtmlAsync("ada@test.at", "Hi", "<p>x</p>"));
    }

    [Theory]
    [InlineData("", "Subject")]
    [InlineData("  ", "Subject")]
    [InlineData("ada@test.at", "")]
    [InlineData("ada@test.at", "   ")]
    public async Task TrySendHtmlAsync_RejectsEmptyRecipientOrSubject(string to, string subject)
    {
        var sut = Create(Configured("127.0.0.1", 25));
        Assert.False(await sut.TrySendHtmlAsync(to, subject, "<p>body</p>"));
    }

    [Fact]
    public async Task TrySendHtmlAndPlainAsync_WhenUnconfiguredOrNoValidRecipients_ReturnsFalse()
    {
        var unconfigured = Create(new EmailSmtpOptions());
        Assert.False(await unconfigured.TrySendHtmlAndPlainAsync(["ada@test.at"], "S", "<p>h</p>", "p"));

        var sut = Create(Configured("127.0.0.1", 25));
        Assert.False(await sut.TrySendHtmlAndPlainAsync(["ada@test.at"], "  ", "<p>h</p>", "p"));
        Assert.False(await sut.TrySendHtmlAndPlainAsync(["not-an-email", ""], "S", "<p>h</p>", "p"));
    }

    [Fact]
    public async Task TrySendHtmlAsync_DeliversToLoopbackSmtp()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = Create(Configured("127.0.0.1", smtp.Port));

        var sent = await sut.TrySendHtmlAsync("ada@test.at", "Export ready", "<p>Download</p>");

        Assert.True(sent);
        var payload = LoopbackSmtpServer.DecodeMime(await smtp.WaitForPayloadAsync());
        Assert.Contains("ada@test.at", payload, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Export ready", payload, StringComparison.Ordinal);
        Assert.Contains("Download", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TrySendHtmlAndPlainAsync_DeduplicatesRecipientsAndIncludesBothBodies()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = Create(Configured("127.0.0.1", smtp.Port));

        var sent = await sut.TrySendHtmlAndPlainAsync(
            ["ada@test.at", "ADA@test.at", "bea@test.at"],
            "Digest",
            "<p>Html digest</p>",
            "Plain digest");

        Assert.True(sent);
        var payload = LoopbackSmtpServer.DecodeMime(await smtp.WaitForPayloadAsync());
        Assert.Contains("Html digest", payload, StringComparison.Ordinal);
        Assert.Contains("Plain digest", payload, StringComparison.Ordinal);
        Assert.Contains("ada@test.at", payload, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("bea@test.at", payload, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TrySendHtmlAsync_WhenSmtpUnreachable_ReturnsFalse()
    {
        var sut = Create(Configured("127.0.0.1", 1));
        Assert.False(await sut.TrySendHtmlAsync("ada@test.at", "Hi", "<p>x</p>"));
    }

    [Fact]
    public async Task TrySendHtmlAndPlainAsync_WhenSmtpUnreachable_ReturnsFalse()
    {
        var sut = Create(Configured("127.0.0.1", 1));
        Assert.False(await sut.TrySendHtmlAndPlainAsync(["ada@test.at"], "Hi", "<p>x</p>", "x"));
    }

    [Fact]
    public async Task ExportEmailSmtpService_ThrowsWhenNotConfigured()
    {
        var sut = new ExportEmailSmtpService(
            Options.Create(new EmailSmtpOptions()),
            NullLogger<ExportEmailSmtpService>.Instance);

        Assert.False(sut.IsConfigured);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.SendAsync(["ada@test.at"], "S", "body", null, null, null));
    }

    [Fact]
    public async Task ExportEmailSmtpService_SendsAttachmentToLoopback()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new ExportEmailSmtpService(
            Options.Create(Configured("127.0.0.1", smtp.Port)),
            NullLogger<ExportEmailSmtpService>.Instance);

        await sut.SendAsync(
            ["ops@regkasse.at"],
            "Nightly export",
            "See attachment",
            "export.csv",
            "a,b,c"u8.ToArray(),
            "text/csv");

        var payload = LoopbackSmtpServer.DecodeMime(await smtp.WaitForPayloadAsync());
        Assert.Contains("Nightly export", payload, StringComparison.Ordinal);
        Assert.Contains("See attachment", payload, StringComparison.Ordinal);
        Assert.Contains("export.csv", payload, StringComparison.OrdinalIgnoreCase);
    }

    private static EmailService Create(EmailSmtpOptions options) =>
        new(Options.Create(options), NullLogger<EmailService>.Instance);

    internal static EmailSmtpOptions Configured(string host, int port) =>
        new()
        {
            Host = host,
            Port = port,
            From = "noreply@regkasse.at",
            EnableSsl = false,
        };
}
