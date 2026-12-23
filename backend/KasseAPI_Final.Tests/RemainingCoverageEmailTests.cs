using KasseAPI_Final.Configuration;
using KasseAPI_Final.Services.DataDeletion;
using KasseAPI_Final.Services.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class RemainingCoverageEmailTests
{
    [Fact]
    public async Task DataDeletionNotificationSender_SkipsWhenSmtpUnsetOrNoRecipients()
    {
        var unconfigured = new DataDeletionNotificationSender(
            Options.Create(new EmailSmtpOptions()),
            NullLogger<DataDeletionNotificationSender>.Instance);

        await unconfigured.SendAsync(["ada@test.at"], [], "Subject", "plain");

        var configured = new DataDeletionNotificationSender(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", 1)),
            NullLogger<DataDeletionNotificationSender>.Instance);
        await configured.SendAsync([], [], "Subject", "plain");
    }

    [Fact]
    public async Task DataDeletionNotificationSender_SendsPlainAndHtmlWithCcPromotion()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new DataDeletionNotificationSender(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port)),
            NullLogger<DataDeletionNotificationSender>.Instance);

        await sut.SendAsync(["ada@test.at", "ADA@test.at"], ["ops@regkasse.at"], "Deletion requested", "Plain body");
        await sut.SendAsync(
            [],
            ["cc-only@regkasse.at"],
            "Deletion confirmed",
            plainBody: "",
            htmlBody: "<p>Confirm <b>now</b></p>");

        Assert.Equal(2, smtp.Payloads.Count);
        var joined = string.Join("\n", smtp.Payloads.Select(LoopbackSmtpServer.DecodeMime));
        Assert.Contains("Deletion requested", joined, StringComparison.Ordinal);
        Assert.Contains("Plain body", joined, StringComparison.Ordinal);
        Assert.Contains("ada@test.at", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ops@regkasse.at", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Deletion confirmed", joined, StringComparison.Ordinal);
        Assert.Contains("Confirm", joined, StringComparison.Ordinal);
        Assert.Contains("cc-only@regkasse.at", joined, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DataDeletionNotificationSender_WhenSmtpUnreachable_Throws()
    {
        var sut = new DataDeletionNotificationSender(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", 1)),
            NullLogger<DataDeletionNotificationSender>.Instance);

        await Assert.ThrowsAnyAsync<Exception>(() =>
            sut.SendAsync(["ada@test.at"], [], "Subject", "plain"));
    }

    [Fact]
    public async Task ExportEmailSmtpService_WhenSmtpUnreachable_Throws()
    {
        var sut = new ExportEmailSmtpService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", 1)),
            NullLogger<ExportEmailSmtpService>.Instance);

        await Assert.ThrowsAnyAsync<Exception>(() =>
            sut.SendAsync(["ops@regkasse.at"], "Nightly export", "body", null, null, null));
    }

    [Fact]
    public async Task DevCaptureForgotUsername_WritesMailAndAppendsDevSummary()
    {
        var root = Path.Combine(Path.GetTempPath(), "regkasse-dev-user-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var env = new FakeWebHostEnvironment(root, Environments.Development);
            var writer = new DevEmailOutboxWriter(
                Options.Create(new EmailDevCaptureOptions { Enabled = true, Directory = "mail" }),
                env,
                NullLogger<DevEmailOutboxWriter>.Instance);
            var smtp = new ForgotUsernameEmailService(
                Options.Create(new EmailSmtpOptions()),
                NullLogger<ForgotUsernameEmailService>.Instance);
            var sut = new DevCapturingForgotUsernameEmailService(
                smtp,
                writer,
                Options.Create(new EmailDevCaptureOptions { Enabled = true }),
                env);

            Assert.True(sut.IsConfigured);
            Assert.False(await sut.TrySendForgotUsernameAsync(new ForgotUsernameEmailRequest("ada@test.at", [])));
            Assert.False(await sut.TrySendForgotUsernameAsync(new ForgotUsernameEmailRequest("  ", ["ada.admin"])));
            Assert.True(await sut.TrySendForgotUsernameAsync(new ForgotUsernameEmailRequest(
                "ada@test.at",
                ["ada.admin"],
                DevAccountSummary: "matched 1 account")));

            var files = Directory.GetFiles(Path.Combine(root, "mail"));
            Assert.Single(files);
            var text = await File.ReadAllTextAsync(files[0]);
            Assert.Contains("ada.admin", text, StringComparison.Ordinal);
            Assert.Contains("matched 1 account", text, StringComparison.Ordinal);
            Assert.Contains("--- Dev debug ---", text, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task DevCaptureForgotUsername_OutsideDevelopment_RequiresSmtp()
    {
        var env = new FakeWebHostEnvironment(Path.GetTempPath(), Environments.Production);
        var writer = new DevEmailOutboxWriter(
            Options.Create(new EmailDevCaptureOptions { Enabled = true, Directory = "mail" }),
            env,
            NullLogger<DevEmailOutboxWriter>.Instance);
        var smtp = new ForgotUsernameEmailService(
            Options.Create(new EmailSmtpOptions()),
            NullLogger<ForgotUsernameEmailService>.Instance);
        var sut = new DevCapturingForgotUsernameEmailService(
            smtp,
            writer,
            Options.Create(new EmailDevCaptureOptions { Enabled = true }),
            env);

        Assert.False(sut.IsConfigured);
        Assert.False(await sut.TrySendForgotUsernameAsync(
            new ForgotUsernameEmailRequest("ada@test.at", ["ada.admin"])));
    }

    private sealed class FakeWebHostEnvironment(string contentRoot, string environmentName) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = contentRoot;
        public string EnvironmentName { get; set; } = environmentName;
        public string ContentRootPath { get; set; } = contentRoot;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
