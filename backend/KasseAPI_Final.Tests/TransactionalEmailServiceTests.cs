using KasseAPI_Final.Configuration;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Billing;
using KasseAPI_Final.Services.Email;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class TransactionalEmailServiceTests
{
    [Fact]
    public void ForgotPassword_BuildBody_ContainsTokenAndGermanCopy()
    {
        var body = ForgotPasswordEmailService.BuildBody(new ForgotPasswordEmailRequest("ada@test.at", "tok-123"));

        Assert.Contains("Passwort", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("tok-123", body, StringComparison.Ordinal);
        Assert.Contains("ignorieren", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ForgotUsername_BuildBody_ContainsUsernameOnly()
    {
        var body = ForgotUsernameEmailService.BuildBody(
            new ForgotUsernameEmailRequest("ada@test.at", ["ada.admin"]));

        Assert.Contains("ada.admin", body, StringComparison.Ordinal);
        Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WelcomeEmail_RendersTemplateAndSends()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new WelcomeEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port)),
            NullLogger<WelcomeEmailService>.Instance);

        var sent = await sut.TrySendWelcomeAsync(new WelcomeEmailRequest(
            "admin@cafe.test",
            "Cafe Wien",
            "cafe-wien",
            "https://admin.regkasse.at",
            "admin@cafe.test",
            "Temp#123",
            ForcePasswordChangeOnNextLogin: true));

        Assert.True(sent);
        var payload = LoopbackSmtpServer.DecodeMime(await smtp.WaitForPayloadAsync());
        Assert.Contains("Cafe Wien", payload, StringComparison.Ordinal);
        Assert.Contains("Temp#123", payload, StringComparison.Ordinal);
        Assert.Contains("Passwort", payload, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WelcomeEmail_WhenUnconfiguredOrEmptyRecipient_ReturnsFalse()
    {
        var sut = new WelcomeEmailService(
            Options.Create(new EmailSmtpOptions()),
            NullLogger<WelcomeEmailService>.Instance);
        Assert.False(sut.IsConfigured);
        Assert.False(await sut.TrySendWelcomeAsync(new WelcomeEmailRequest(
            "admin@cafe.test", "Cafe", "cafe", "https://x", "a@b.c", "pw", false)));

        var configured = new WelcomeEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", 1)),
            NullLogger<WelcomeEmailService>.Instance);
        Assert.False(await configured.TrySendWelcomeAsync(new WelcomeEmailRequest(
            "  ", "Cafe", "cafe", "https://x", "a@b.c", "pw", false)));
    }

    [Fact]
    public async Task ForgotPasswordEmail_SendsTokenOverSmtp()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new ForgotPasswordEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port)),
            NullLogger<ForgotPasswordEmailService>.Instance);

        Assert.True(await sut.TrySendForgotPasswordAsync(new ForgotPasswordEmailRequest("ada@test.at", "reset-9")));
        var payload = LoopbackSmtpServer.DecodeMime(await smtp.WaitForPayloadAsync());
        Assert.Contains("reset-9", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ForgotPasswordEmail_RejectsMissingTokenOrUnreachableSmtp()
    {
        var unconfigured = new ForgotPasswordEmailService(
            Options.Create(new EmailSmtpOptions()),
            NullLogger<ForgotPasswordEmailService>.Instance);
        Assert.False(await unconfigured.TrySendForgotPasswordAsync(new ForgotPasswordEmailRequest("ada@test.at", "t")));

        var sut = new ForgotPasswordEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", 1)),
            NullLogger<ForgotPasswordEmailService>.Instance);
        Assert.False(await sut.TrySendForgotPasswordAsync(new ForgotPasswordEmailRequest("ada@test.at", "")));
        Assert.False(await sut.TrySendForgotPasswordAsync(new ForgotPasswordEmailRequest("ada@test.at", "tok")));
    }

    [Fact]
    public async Task ForgotUsernameEmail_SendsAndRejectsEmptyList()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new ForgotUsernameEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port)),
            NullLogger<ForgotUsernameEmailService>.Instance);

        Assert.False(await sut.TrySendForgotUsernameAsync(new ForgotUsernameEmailRequest("ada@test.at", [])));
        Assert.True(await sut.TrySendForgotUsernameAsync(new ForgotUsernameEmailRequest("ada@test.at", ["cashier1"])));
        var payload = LoopbackSmtpServer.DecodeMime(await smtp.WaitForPayloadAsync());
        Assert.Contains("cashier1", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsernameChangeEmail_SendsOldAndNewUsernames()
    {
        await using var smtp = new LoopbackSmtpServer();
        var options = EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port);
        options.SupportContact = "support@regkasse.at";
        var sut = new UsernameChangeEmailService(
            Options.Create(options),
            NullLogger<UsernameChangeEmailService>.Instance);

        var sent = await sut.TrySendUsernameChangedAsync(new UsernameChangedEmailRequest(
            "ada@test.at",
            "old.ada",
            "new.ada",
            "admin@regkasse.at",
            new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc)));

        Assert.True(sent);
        var payload = LoopbackSmtpServer.DecodeMime(await smtp.WaitForPayloadAsync());
        Assert.Contains("old.ada", payload, StringComparison.Ordinal);
        Assert.Contains("new.ada", payload, StringComparison.Ordinal);
        Assert.Contains("support@regkasse.at", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvoiceEmail_RendersGermanHtmlAndAttachesPdf()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new InvoiceEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port)),
            new FileNamingService(NullCurrentTenantAccessor.Instance),
            NullLogger<InvoiceEmailService>.Instance);

        var invoice = new Invoice
        {
            InvoiceNumber = "RE-1001",
            InvoiceDate = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            TotalAmount = 42.50m,
        };

        Assert.True(await sut.TrySendInvoiceAsync(invoice, "%PDF-test"u8.ToArray(), "kunde@test.at"));
        var payload = LoopbackSmtpServer.DecodeMime(await smtp.WaitForPayloadAsync());
        Assert.Contains("RE-1001", payload, StringComparison.Ordinal);
        Assert.Contains("Rechnungsbetrag", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvoiceEmail_WhenUnconfigured_ReturnsFalse()
    {
        var sut = new InvoiceEmailService(
            Options.Create(new EmailSmtpOptions()),
            new FileNamingService(NullCurrentTenantAccessor.Instance),
            NullLogger<InvoiceEmailService>.Instance);
        Assert.False(await sut.TrySendInvoiceAsync(new Invoice { InvoiceNumber = "X" }, [1], "a@b.c"));
    }

    [Fact]
    public async Task SubscriptionInvoiceEmail_SendsIssuedPaidAndReminder()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new SubscriptionInvoiceEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port)),
            NullLogger<SubscriptionInvoiceEmailService>.Instance);
        var invoice = SampleSubscription();

        Assert.True(await sut.TrySendIssuedAsync(invoice, "%PDF"u8.ToArray(), "bill@cafe.test"));
        Assert.True(await sut.TrySendPaidConfirmationAsync(invoice, "%PDF"u8.ToArray(), "bill@cafe.test"));
        Assert.True(await sut.TrySendReminderAsync(invoice, "%PDF"u8.ToArray(), "bill@cafe.test", 4));

        Assert.Equal(3, smtp.Payloads.Count);
        var joined = string.Join("\n", smtp.Payloads.Select(LoopbackSmtpServer.DecodeMime));
        Assert.Contains("SUB-9", joined, StringComparison.Ordinal);
        Assert.Contains("Zahlungserinnerung", joined, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SubscriptionInvoiceEmail_SkipsWhenNoTenantEmail()
    {
        var sut = new SubscriptionInvoiceEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", 1)),
            NullLogger<SubscriptionInvoiceEmailService>.Instance);
        Assert.False(await sut.TrySendIssuedAsync(SampleSubscription(), [1], "  "));
    }

    [Fact]
    public async Task OnlineOrderCustomerEmail_RendersConfirmationAndStatus()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new OnlineOrderCustomerEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port)),
            NullLogger<OnlineOrderCustomerEmailService>.Instance);
        var request = new OnlineOrderCustomerEmailRequest(
            "guest@test.at", "Ada", "ORD-7", 18.5m, "EUR", "pickup", 12);

        Assert.True(await sut.TrySendOrderConfirmationAsync(request));
        Assert.True(await sut.TrySendOrderStatusAsync(request, "Bereit", "Ihre Bestellung ist abholbereit."));

        var joined = string.Join("\n", smtp.Payloads.Select(LoopbackSmtpServer.DecodeMime));
        Assert.Contains("ORD-7", joined, StringComparison.Ordinal);
        Assert.Contains("Ada", joined, StringComparison.Ordinal);
        Assert.Contains("abholbereit", joined, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ManualRestoreApprovalEmail_SendsCodeToEachApprover()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new ManualRestoreApprovalEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port)),
            NullLogger<ManualRestoreApprovalEmailService>.Instance);

        var sent = await sut.TrySendApprovalRequestsAsync(new ManualRestoreApprovalEmailRequest(
            ["a@regkasse.at", "a@regkasse.at", "b@regkasse.at"],
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "sa@regkasse.at",
            "restore_scratch",
            Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            "123456",
            DateTime.UtcNow.AddHours(1),
            "drill"));

        Assert.Equal(2, sent);
        var joined = string.Join("\n", smtp.Payloads.Select(LoopbackSmtpServer.DecodeMime));
        Assert.Contains("123456", joined, StringComparison.Ordinal);
        Assert.Contains("restore_scratch", joined, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PaymentReversalApprovalEmail_IncludesTokenAndAmount()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new PaymentReversalApprovalEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port)),
            NullLogger<PaymentReversalApprovalEmailService>.Instance);

        var sent = await sut.TrySendApprovalTokenAsync(
            ["mgr@test.at"],
            "tok-rev",
            new PaymentDetails
            {
                Id = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
                ReceiptNumber = "R-88",
                TotalAmount = 15m,
            },
            PaymentReversalOperation.Refund,
            5m,
            DateTime.UtcNow.AddMinutes(15));

        Assert.Equal(1, sent);
        var payload = LoopbackSmtpServer.DecodeMime(await smtp.WaitForPayloadAsync());
        Assert.Contains("tok-rev", payload, StringComparison.Ordinal);
        Assert.Contains("R-88", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuditReportEmail_SendsAttachment_AndThrowsWhenSmtpFails()
    {
        await using var smtp = new LoopbackSmtpServer();
        var sut = new AuditReportEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port)),
            NullLogger<AuditReportEmailService>.Instance);

        await sut.SendReportAsync(
            ["audit@regkasse.at"],
            "Audit digest",
            "plain",
            "audit.csv",
            "h1,h2"u8.ToArray(),
            "text/csv");
        var payload = LoopbackSmtpServer.DecodeMime(await smtp.WaitForPayloadAsync());
        Assert.Contains("Audit digest", payload, StringComparison.Ordinal);

        var failing = new AuditReportEmailService(
            Options.Create(EmailServiceCoverageTests.Configured("127.0.0.1", 1)),
            NullLogger<AuditReportEmailService>.Instance);
        await Assert.ThrowsAnyAsync<Exception>(() =>
            failing.SendReportAsync(["audit@regkasse.at"], "S", "b", "a.csv", [1], "text/csv"));
    }

    [Fact]
    public async Task AuditReportEmail_SkipsWhenUnconfigured()
    {
        var sut = new AuditReportEmailService(
            Options.Create(new EmailSmtpOptions()),
            NullLogger<AuditReportEmailService>.Instance);
        await sut.SendReportAsync(["a@b.c"], "S", "b", "a.csv", [1], "text/csv");
    }

    [Fact]
    public async Task LicenseReminderEmailSender_SendsTenantReminder()
    {
        await using var smtp = new LoopbackSmtpServer();
        var options = EmailServiceCoverageTests.Configured("127.0.0.1", smtp.Port);
        options.LicenseReminderRecipients = "ops@regkasse.at";
        var sut = new LicenseReminderEmailSender(
            Options.Create(options),
            NullLogger<LicenseReminderEmailSender>.Instance);

        Assert.True(sut.IsSmtpConfigured);
        Assert.True(sut.IsSmtpHostReadyForReports());
        await sut.SendLicenseUrgencyEmailAsync("License urgent", "Please renew");
        Assert.True(await sut.TrySendTenantLicenseReminderAsync("owner@cafe.test", "Reminder", "<p>Renew</p>"));

        var joined = string.Join("\n", smtp.Payloads.Select(LoopbackSmtpServer.DecodeMime));
        Assert.Contains("License urgent", joined, StringComparison.Ordinal);
        Assert.Contains("Renew", joined, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DevCapture_WritesForgotPasswordMailInDevelopment()
    {
        var root = Path.Combine(Path.GetTempPath(), "regkasse-dev-mail-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var env = new FakeWebHostEnvironment(root, Environments.Development);
            var writer = new DevEmailOutboxWriter(
                Options.Create(new EmailDevCaptureOptions { Enabled = true, Directory = "mail" }),
                env,
                NullLogger<DevEmailOutboxWriter>.Instance);
            var smtp = new ForgotPasswordEmailService(
                Options.Create(new EmailSmtpOptions()),
                NullLogger<ForgotPasswordEmailService>.Instance);
            var sut = new DevCapturingForgotPasswordEmailService(
                smtp,
                writer,
                Options.Create(new EmailDevCaptureOptions { Enabled = true }),
                env);

            Assert.True(sut.IsConfigured);
            Assert.True(await sut.TrySendForgotPasswordAsync(new ForgotPasswordEmailRequest("ada@test.at", "dev-tok")));
            var files = Directory.GetFiles(Path.Combine(root, "mail"));
            Assert.Single(files);
            var text = await File.ReadAllTextAsync(files[0]);
            Assert.Contains("dev-tok", text, StringComparison.Ordinal);
            Assert.Contains("ada@test.at", text, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static SubscriptionInvoiceDto SampleSubscription() =>
        new()
        {
            InvoiceNumber = "SUB-9",
            PeriodStartUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            PeriodEndUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            AmountGross = 99m,
            Currency = "EUR",
        };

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
