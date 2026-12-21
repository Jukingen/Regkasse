using System.Security.Cryptography;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Billing;
using KasseAPI_Final.Services.Tenancy;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Transfer lookup uses PostgreSQL <c>ILike</c>, which InMemory cannot evaluate once a row exists.
/// </summary>
[Collection("PostgreSqlReplay")]
[Trait("Category", "PostgreSql")]
public sealed class LicenseIssuanceServiceTransferPostgreSqlTests
{
    private const string BoundHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string OtherHash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private readonly PostgreSqlReplayFixture _fixture;

    public LicenseIssuanceServiceTransferPostgreSqlTests(PostgreSqlReplayFixture fixture) => _fixture = fixture;

    [SkippableFact]
    public async Task TransferAsync_ValidTarget_BindsNewMachineHash()
    {
        Skip.IfNot(_fixture.HasDatabase, _fixture.SkipReason);
        await using var harness = Harness.Create(_fixture.ConnectionString);
        var old = await harness.SeedAsync(DateTime.UtcNow.AddDays(40), BoundHash);

        var result = await harness.Sut.TransferAsync(
            new TransferLicenseCommand(old.LicenseKey, OtherHash, "server move"),
            "admin-1");

        Assert.True(result.Success, result.Message);
        var previous = await harness.Db.IssuedLicenses.SingleAsync(x => x.Id == old.Id);
        var replacement = await harness.Db.IssuedLicenses.SingleAsync(x => x.LicenseKey == result.LicenseKey);
        Assert.Equal(replacement.Id, previous.TransferredToLicenseId);
        Assert.Equal(OtherHash, replacement.MachineHashHex);
        Assert.True(replacement.RequireFingerprint);
    }

    [SkippableFact]
    public async Task TransferAsync_SameMachineHash_IsRejected()
    {
        Skip.IfNot(_fixture.HasDatabase, _fixture.SkipReason);
        await using var harness = Harness.Create(_fixture.ConnectionString);
        var old = await harness.SeedAsync(DateTime.UtcNow.AddDays(40), BoundHash);

        var result = await harness.Sut.TransferAsync(
            new TransferLicenseCommand(old.LicenseKey, BoundHash.ToUpperInvariant(), null),
            "admin-1");

        Assert.False(result.Success);
        Assert.Equal("newMachineHashHex must differ from the current binding.", result.Message);
        Assert.Null((await harness.Db.IssuedLicenses.SingleAsync(x => x.Id == old.Id)).TransferredToLicenseId);
    }

    [SkippableFact]
    public async Task TransferAsync_AlreadyTransferred_IsRejected()
    {
        Skip.IfNot(_fixture.HasDatabase, _fixture.SkipReason);
        await using var harness = Harness.Create(_fixture.ConnectionString);
        var replacement = await harness.SeedAsync(DateTime.UtcNow.AddDays(40), OtherHash);
        var old = await harness.SeedAsync(DateTime.UtcNow.AddDays(40), BoundHash, transferredTo: replacement.Id);

        var result = await harness.Sut.TransferAsync(
            new TransferLicenseCommand(old.LicenseKey, OtherHash, null),
            "admin-1");

        Assert.False(result.Success);
        Assert.Equal("This license was already transferred.", result.Message);
    }

    private sealed class Harness : IAsyncDisposable
    {
        public required AppDbContext Db { get; init; }
        public required LicenseIssuanceService Sut { get; init; }

        public static Harness Create(string connectionString)
        {
            var db = new AppDbContext(
                new DbContextOptionsBuilder<AppDbContext>().UseAppNpgsql(connectionString).Options,
                TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
            using var rsa = RSA.Create(2048);
            var pem = rsa.ExportRSAPrivateKeyPem();
            var options = new Mock<IOptions<LicenseOptions>>();
            options.Setup(o => o.Value).Returns(new LicenseOptions { SigningPrivateKeyPem = pem });
            var sync = new Mock<ILicenseSyncService>();
            sync.Setup(s => s.SyncTenantsForLicenseKeyReplacementAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            var sut = new LicenseIssuanceService(
                options.Object,
                db,
                sync.Object,
                new LicenseKeyGenerator(),
                NullLogger<LicenseIssuanceService>.Instance);
            return new Harness { Db = db, Sut = sut };
        }

        public async Task<IssuedLicense> SeedAsync(DateTime expiry, string machineHash, Guid? transferredTo = null)
        {
            var row = new IssuedLicense
            {
                Id = Guid.NewGuid(),
                LicenseKey = "REGK-20991231-system-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
                CustomerName = "Cafe Adler",
                ExpiryAtUtc = DateTime.SpecifyKind(expiry, DateTimeKind.Utc),
                RequireFingerprint = true,
                MachineHashHex = machineHash,
                SignedJwt = "seed-jwt",
                IssuedAtUtc = DateTime.UtcNow.AddDays(-1),
                TransferredToLicenseId = transferredTo
            };
            Db.IssuedLicenses.Add(row);
            await Db.SaveChangesAsync();
            return row;
        }

        public async ValueTask DisposeAsync() => await Db.DisposeAsync();
    }
}
