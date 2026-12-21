using System.Security.Cryptography;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Billing;
using KasseAPI_Final.Services.Tenancy;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Upgrade / renew / transfer on <see cref="LicenseIssuanceService"/>.
/// Lookup by id avoids PostgreSQL-only <c>ILike</c>; transfer still resolves the display key.
/// </summary>
public sealed class LicenseIssuanceServiceLifecycleTests
{
    private const string OtherHash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    [Fact]
    public async Task UpgradeAsync_ValidLicense_IssuesReplacementAndMarksSuperseded()
    {
        await using var harness = await Harness.CreateAsync();
        var old = harness.Seed(expiry: DateTime.UtcNow.AddDays(30));

        var result = await harness.Sut.UpgradeAsync(
            new UpgradeLicenseCommand(null, old.Id, DateTime.UtcNow.AddDays(400), "plan change"),
            "admin-1");

        Assert.True(result.Success, result.Message);
        Assert.False(string.IsNullOrWhiteSpace(result.LicenseKey));
        Assert.NotEqual(old.LicenseKey, result.LicenseKey);
        Assert.False(string.IsNullOrWhiteSpace(result.SignedJwt));

        var previous = await harness.Db.IssuedLicenses.SingleAsync(x => x.Id == old.Id);
        var replacement = await harness.Db.IssuedLicenses.SingleAsync(x => x.LicenseKey == result.LicenseKey);
        Assert.Equal(replacement.Id, previous.SupersededByLicenseId);
        Assert.False(previous.IsRevoked);
        harness.Sync.Verify(
            s => s.SyncTenantsForLicenseKeyReplacementAsync(old.LicenseKey, result.LicenseKey!, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UpgradeAsync_ExpiredLicense_SucceedsWhenNewExpiryIsInTheFuture()
    {
        await using var harness = await Harness.CreateAsync();
        var old = harness.Seed(expiry: DateTime.UtcNow.AddDays(-10));

        var result = await harness.Sut.UpgradeAsync(
            new UpgradeLicenseCommand(null, old.Id, DateTime.UtcNow.AddDays(30), null),
            "admin-1");

        Assert.True(result.Success, result.Message);
        Assert.True(result.ExpiryAtUtc > DateTime.UtcNow);
    }

    [Fact]
    public async Task UpgradeAsync_InvalidId_ReturnsNoMatch()
    {
        await using var harness = await Harness.CreateAsync();

        var result = await harness.Sut.UpgradeAsync(
            new UpgradeLicenseCommand(null, Guid.NewGuid(), DateTime.UtcNow.AddDays(30), null),
            "admin-1");

        Assert.False(result.Success);
        Assert.Equal("No issued license matches this key or id.", result.Message);
        Assert.Equal(0, await harness.Db.IssuedLicenses.CountAsync());
    }

    [Fact]
    public async Task UpgradeAsync_ExpiryBeforeCurrentExpiry_IsRejected()
    {
        await using var harness = await Harness.CreateAsync();
        var old = harness.Seed(expiry: DateTime.UtcNow.AddDays(90));

        var result = await harness.Sut.UpgradeAsync(
            new UpgradeLicenseCommand(null, old.Id, DateTime.UtcNow.AddDays(10), null),
            "admin-1");

        Assert.False(result.Success);
        Assert.Equal("newExpiryDate must be on or after the current license expiry.", result.Message);
        Assert.Null((await harness.Db.IssuedLicenses.SingleAsync()).SupersededByLicenseId);
    }

    [Fact]
    public async Task RenewAsync_ValidLicense_RevokesPreviousRowAndIssuesNewKey()
    {
        await using var harness = await Harness.CreateAsync();
        var old = harness.Seed(expiry: DateTime.UtcNow.AddDays(20));

        var result = await harness.Sut.RenewAsync(
            new RenewLicenseCommand(null, old.Id, DateTime.UtcNow.AddDays(365)),
            "admin-1");

        Assert.True(result.Success, result.Message);
        var previous = await harness.Db.IssuedLicenses.SingleAsync(x => x.Id == old.Id);
        Assert.True(previous.IsRevoked);
        Assert.Equal("Superseded by renewal.", previous.RevocationReason);
        Assert.Equal(2, await harness.Db.IssuedLicenses.CountAsync());
    }

    [Fact]
    public async Task RenewAsync_ExpiredLicenseInGraceWindow_Succeeds()
    {
        await using var harness = await Harness.CreateAsync();
        var old = harness.Seed(expiry: DateTime.UtcNow.AddDays(-3));

        var result = await harness.Sut.RenewAsync(
            new RenewLicenseCommand(null, old.Id, DateTime.UtcNow.AddDays(365)),
            "admin-1");

        Assert.True(result.Success, result.Message);
        Assert.True((await harness.Db.IssuedLicenses.SingleAsync(x => x.Id == old.Id)).IsRevoked);
    }

    [Fact]
    public async Task RenewAsync_RevokedLicense_IsRejected()
    {
        await using var harness = await Harness.CreateAsync();
        var old = harness.Seed(expiry: DateTime.UtcNow.AddDays(20), revoked: true);

        var result = await harness.Sut.RenewAsync(
            new RenewLicenseCommand(null, old.Id, DateTime.UtcNow.AddDays(365)),
            "admin-1");

        Assert.False(result.Success);
        Assert.Equal("Cannot renew a revoked license.", result.Message);
        Assert.Equal(1, await harness.Db.IssuedLicenses.CountAsync());
    }

    [Fact]
    public async Task RenewAsync_CancelledLicense_IsRejected()
    {
        await using var harness = await Harness.CreateAsync();
        var old = harness.Seed(expiry: DateTime.UtcNow.AddDays(20), cancelled: true);

        var result = await harness.Sut.RenewAsync(
            new RenewLicenseCommand(null, old.Id, DateTime.UtcNow.AddDays(365)),
            "admin-1");

        Assert.False(result.Success);
        Assert.Equal("Cannot renew a deleted or cancelled license.", result.Message);
    }

    [Fact]
    public async Task TransferAsync_InvalidTargetHash_IsRejectedBeforeLookup()
    {
        await using var harness = await Harness.CreateAsync();
        var old = harness.Seed(
            expiry: DateTime.UtcNow.AddDays(40),
            requireFingerprint: true,
            machineHash: "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

        var result = await harness.Sut.TransferAsync(
            new TransferLicenseCommand(old.LicenseKey, "not-a-hash", null),
            "admin-1");

        Assert.False(result.Success);
        Assert.Equal("newMachineHashHex must be a 64-character SHA-256 hex digest.", result.Message);
        Assert.Null((await harness.Db.IssuedLicenses.SingleAsync()).TransferredToLicenseId);
    }

    [Fact]
    public async Task TransferAsync_UnknownKey_ReturnsNoMatch()
    {
        await using var harness = await Harness.CreateAsync();

        var result = await harness.Sut.TransferAsync(
            new TransferLicenseCommand("REGK-20991231-system-MISSING1", OtherHash, null),
            "admin-1");

        Assert.False(result.Success);
        Assert.Equal("No issued license matches this license key.", result.Message);
    }

    [Fact]
    public async Task UpgradeAsync_MissingSigningKey_ThrowsUnavailable()
    {
        await using var harness = await Harness.CreateAsync(signingPem: null);
        var old = harness.Seed(expiry: DateTime.UtcNow.AddDays(10));

        await Assert.ThrowsAsync<LicenseIssuanceUnavailableException>(() =>
            harness.Sut.UpgradeAsync(
                new UpgradeLicenseCommand(null, old.Id, DateTime.UtcNow.AddDays(40), null),
                "admin-1"));
    }

    private sealed class Harness : IAsyncDisposable
    {
        public required AppDbContext Db { get; init; }
        public required LicenseIssuanceService Sut { get; init; }
        public required Mock<ILicenseSyncService> Sync { get; init; }

        public static async Task<Harness> CreateAsync(string? signingPem = "generate")
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase($"lic_issue_{Guid.NewGuid():N}")
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
            await db.Database.EnsureCreatedAsync();

            string? pem = signingPem;
            if (signingPem == "generate")
            {
                using var rsa = RSA.Create(2048);
                pem = rsa.ExportRSAPrivateKeyPem();
            }

            var licenseOptions = new Mock<IOptions<LicenseOptions>>();
            licenseOptions.Setup(o => o.Value).Returns(new LicenseOptions { SigningPrivateKeyPem = pem });
            var sync = new Mock<ILicenseSyncService>();
            sync.Setup(s => s.SyncTenantsForLicenseKeyReplacementAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var sut = new LicenseIssuanceService(
                licenseOptions.Object,
                db,
                sync.Object,
                new LicenseKeyGenerator(),
                NullLogger<LicenseIssuanceService>.Instance);

            return new Harness { Db = db, Sut = sut, Sync = sync };
        }

        public IssuedLicense Seed(
            DateTime expiry,
            bool revoked = false,
            bool cancelled = false,
            bool requireFingerprint = false,
            string? machineHash = null,
            Guid? transferredTo = null)
        {
            var row = new IssuedLicense
            {
                Id = Guid.NewGuid(),
                LicenseKey = "REGK-20991231-system-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
                CustomerName = "Cafe Adler",
                ExpiryAtUtc = DateTime.SpecifyKind(expiry, DateTimeKind.Utc),
                RequireFingerprint = requireFingerprint,
                MachineHashHex = machineHash,
                SignedJwt = "seed-jwt",
                IssuedAtUtc = DateTime.UtcNow.AddDays(-1),
                IsRevoked = revoked,
                IsCancelled = cancelled,
                TransferredToLicenseId = transferredTo
            };
            Db.IssuedLicenses.Add(row);
            Db.SaveChanges();
            return row;
        }

        public async ValueTask DisposeAsync() => await Db.DisposeAsync();
    }
}
