using System.IO.Compression;
using System.Text;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.DataAccess;
using KasseAPI_Final.Services.DataExport;
using KasseAPI_Final.Services.DataRetention;
using KasseAPI_Final.Services.DataRights;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class DataExportServiceFlowTests
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task ExportAllDataAsync_WritesZipWithJsonAndManifest_ScopedToTenant()
    {
        await using var harness = await Harness.CreateAsync();
        await harness.SeedCatalogAsync();

        var result = await harness.Sut.ExportAllDataAsync(TenantA);

        Assert.True(result.Succeeded);
        Assert.Equal(TenantA, result.TenantId);
        Assert.NotNull(result.Data);
        Assert.True(result.FileSize > 0);
        Assert.Equal(1, result.TableRowCounts!["products"]);
        Assert.Equal(1, result.TableRowCounts["customers"]);

        using var zip = new ZipArchive(new MemoryStream(result.Data!), ZipArchiveMode.Read);
        Assert.NotNull(zip.GetEntry(TenantDataExportDocument.ZipEntryName));
        Assert.NotNull(zip.GetEntry(DataExportFileNames.ManifestZipEntryName));

        var json = await ReadEntryAsync(zip, TenantDataExportDocument.ZipEntryName);
        Assert.Contains("Alpha Soup", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Other Soup", json, StringComparison.Ordinal);
        Assert.Contains("ada@a.test", json, StringComparison.Ordinal);
        Assert.Contains(TenantDataExportDocument.FormatVersion, json, StringComparison.Ordinal);

        var manifest = await ReadEntryAsync(zip, DataExportFileNames.ManifestZipEntryName);
        Assert.Contains("cafe-a", manifest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildExportDocumentAsync_MissingTenant_Throws()
    {
        await using var harness = await Harness.CreateAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.BuildExportDocumentAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task RequestDataExportAsync_UnknownTenant_ReturnsNotFound()
    {
        await using var harness = await Harness.CreateAsync();
        var result = await harness.Sut.RequestDataExportAsync(Guid.NewGuid(), "user-1");
        Assert.False(result.Succeeded);
        Assert.Equal(DataExportErrorCodes.NotFound, result.ErrorCode);
    }

    [Fact]
    public async Task RequestStatusDownloadAndToken_CompleteHappyPath()
    {
        await using var harness = await Harness.CreateAsync();
        await harness.SeedCatalogAsync();

        var requested = await harness.Sut.RequestDataExportAsync(TenantA, "user-1");
        Assert.True(requested.Succeeded);
        Assert.Equal(TenantDataRightsRequestStatuses.Ready, requested.Status);
        Assert.False(string.IsNullOrWhiteSpace(requested.DownloadToken));
        Assert.Contains("/data/download/", requested.Link, StringComparison.Ordinal);
        harness.Notify.Verify(
            n => n.NotifyUserAsync(
                "user-1",
                TenantA,
                requested.RequestId.GetValueOrDefault(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Once);

        var status = await harness.Sut.GetExportStatusAsync(requested.RequestId.Value);
        Assert.True(status.Succeeded);
        Assert.Equal(TenantDataRightsRequestStatuses.Ready, status.Status);

        var download = await harness.Sut.DownloadExportAsync(requested.RequestId.Value);
        Assert.True(download.Succeeded);
        Assert.Equal(TenantDataRightsRequestStatuses.Completed, download.Status);
        Assert.NotNull(download.Data);

        var byToken = await harness.Sut.GetExportByDownloadTokenAsync(requested.DownloadToken!);
        Assert.NotNull(byToken);
        Assert.Equal(download.Data, byToken!.Data);
    }

    [Fact]
    public async Task GetExportStatusAndDownload_HandleMissingWrongTypeAndNotReady()
    {
        await using var harness = await Harness.CreateAsync();
        var missing = await harness.Sut.GetExportStatusAsync(Guid.NewGuid());
        Assert.Equal(DataExportErrorCodes.NotFound, missing.ErrorCode);

        var viewId = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = viewId,
            TenantId = TenantA,
            RequestType = TenantDataRightsRequestTypes.View,
            Status = TenantDataRightsRequestStatuses.Completed,
        });
        Assert.Equal(DataExportErrorCodes.InvalidType, (await harness.Sut.GetExportStatusAsync(viewId)).ErrorCode);
        Assert.Equal(DataExportErrorCodes.InvalidType, (await harness.Sut.DownloadExportAsync(viewId)).ErrorCode);

        var processingId = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = processingId,
            TenantId = TenantA,
            RequestType = TenantDataRightsRequestTypes.Export,
            Status = TenantDataRightsRequestStatuses.Processing,
        });
        Assert.Equal(DataExportErrorCodes.NotReady, (await harness.Sut.DownloadExportAsync(processingId)).ErrorCode);
    }

    [Fact]
    public async Task DownloadExport_WhenArtifactMissing_ReturnsArtifactMissing()
    {
        await using var harness = await Harness.CreateAsync();
        var id = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = id,
            TenantId = TenantA,
            RequestType = TenantDataRightsRequestTypes.Export,
            Status = TenantDataRightsRequestStatuses.Ready,
            ArtifactRelativePath = "gone/missing.zip",
        });

        var result = await harness.Sut.DownloadExportAsync(id);
        Assert.False(result.Succeeded);
        Assert.Equal(DataExportErrorCodes.ArtifactMissing, result.ErrorCode);
    }

    [Fact]
    public async Task GetExportByDownloadToken_RejectsBlankExpiredAndUnknown()
    {
        await using var harness = await Harness.CreateAsync();
        Assert.Null(await harness.Sut.GetExportByDownloadTokenAsync("  "));
        Assert.Null(await harness.Sut.GetExportByDownloadTokenAsync("unknown"));

        var id = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = id,
            TenantId = TenantA,
            RequestType = TenantDataRightsRequestTypes.Export,
            Status = TenantDataRightsRequestStatuses.Ready,
            ArtifactRelativePath = "x.zip",
            DownloadToken = "expired-tok",
            DownloadExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1),
        });
        Assert.Null(await harness.Sut.GetExportByDownloadTokenAsync("expired-tok"));
    }

    [Fact]
    public async Task RequestDataExportAsync_WhenPackagingFails_KeepsProcessingForRetry()
    {
        await using var harness = await Harness.CreateAsync(failingStore: true);
        await harness.SeedCatalogAsync();

        var result = await harness.Sut.RequestDataExportAsync(TenantA, "user-1");

        Assert.True(result.Succeeded);
        Assert.Equal(TenantDataRightsRequestStatuses.Processing, result.Status);
        Assert.Contains("store failed", result.Error, StringComparison.OrdinalIgnoreCase);

        var status = await harness.Sut.GetExportStatusAsync(result.RequestId!.Value);
        Assert.Equal(TenantDataRightsRequestStatuses.Processing, status.Status);
        Assert.Contains("store failed", status.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateExportAsync_RejectsMissingAndNonExportRequests()
    {
        await using var harness = await Harness.CreateAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.CreateExportAsync(Guid.NewGuid()));

        var viewId = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = viewId,
            TenantId = TenantA,
            RequestType = TenantDataRightsRequestTypes.View,
            Status = TenantDataRightsRequestStatuses.Completed,
        });
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.CreateExportAsync(viewId));
        Assert.Contains("export", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetSummaryAsync_CountsRowsAndExposesLifecycleFlags()
    {
        await using var harness = await Harness.CreateAsync();
        await harness.SeedCatalogAsync();

        var summary = await harness.Sut.GetSummaryAsync(TenantA);

        Assert.Equal("cafe-a", summary.TenantSlug);
        Assert.True(summary.CanExport);
        Assert.Contains(summary.DataTypes, d => d.Key == "products" && d.RowCount == 1);
        Assert.Contains(summary.DataTypes, d => d.Key == "customers" && d.RowCount == 1);
        Assert.NotNull(summary.Retention);
    }

    private static async Task<string> ReadEntryAsync(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name)!;
        await using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private sealed class Harness : IAsyncDisposable
    {
        private readonly string _artifactRoot;
        public required DataExportService Sut { get; init; }
        public required IDbContextFactory<AppDbContext> Factory { get; init; }
        public required Mock<IDataAccessNotificationService> Notify { get; init; }

        private Harness(string artifactRoot) => _artifactRoot = artifactRoot;

        public static async Task<Harness> CreateAsync(bool failingStore = false)
        {
            var dbName = "Export_" + Guid.NewGuid().ToString("N");
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var factory = TenantTestDoubles.DbContextFactoryForTests(
                options,
                TenantTestDoubles.TenantAccessorReturning(null));

            await using (var db = factory.CreateDbContext())
            {
                db.Tenants.AddRange(
                    new Tenant { Id = TenantA, Name = "Cafe A", Slug = "cafe-a", IsActive = true, LicenseValidUntilUtc = DateTime.UtcNow.AddYears(1) },
                    new Tenant { Id = TenantB, Name = "Cafe B", Slug = "cafe-b", IsActive = true, LicenseValidUntilUtc = DateTime.UtcNow.AddYears(1) });
                await db.SaveChangesAsync();
            }

            var artifactRoot = Path.Combine(Path.GetTempPath(), "regkasse-export-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(artifactRoot);
            IDataRightsArtifactStore store;
            if (failingStore)
            {
                var mock = new Mock<IDataRightsArtifactStore>();
                mock.Setup(s => s.SaveExportAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                    .ThrowsAsync(new IOException("store failed"));
                store = mock.Object;
            }
            else
            {
                var env = new Mock<IHostEnvironment>();
                env.SetupGet(e => e.ContentRootPath).Returns(artifactRoot);
                store = new DataRightsArtifactStore(env.Object);
            }

            var notify = new Mock<IDataAccessNotificationService>();
            notify.Setup(n => n.NotifyUserAsync(
                    It.IsAny<string?>(),
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var retention = new Mock<IRksvDataRetentionService>();
            retention.Setup(r => r.GetRetentionStatusAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid id, CancellationToken _) => new RetentionReport
                {
                    TenantId = id,
                    AsOfUtc = DateTime.UtcNow,
                    RetentionCutoffUtc = DateTime.UtcNow.AddYears(-7),
                    RksvData = new RksvDataStatus(),
                    NonRksvData = new NonRksvDataStatus(),
                });

            var sut = new DataExportService(
                factory,
                new LicenseLifecycleResolver(),
                retention.Object,
                store,
                notify.Object,
                Options.Create(new DataExportOptions
                {
                    PublicApiBaseUrl = "https://api.regkasse.at",
                    DownloadPathTemplate = "/data/download/{token}",
                    DownloadLinkValidDays = 7,
                }),
                new FileNamingService(NullCurrentTenantAccessor.Instance),
                NullLogger<DataExportService>.Instance);

            return new Harness(artifactRoot)
            {
                Sut = sut,
                Factory = factory,
                Notify = notify,
            };
        }

        public async Task SeedCatalogAsync()
        {
            await using var db = Factory.CreateDbContext();
            db.Products.AddRange(
                new Product { TenantId = TenantA, Name = "Alpha Soup", Price = 4.5m, TaxType = 1, IsActive = true },
                new Product { TenantId = TenantB, Name = "Other Soup", Price = 5.5m, TaxType = 1, IsActive = true });
            db.Customers.Add(new Customer
            {
                TenantId = TenantA,
                Name = "Ada",
                Email = "ada@a.test",
                IsActive = true,
            });
            await db.SaveChangesAsync();
        }

        public async Task SeedRequestAsync(TenantDataRightsRequest row)
        {
            await using var db = Factory.CreateDbContext();
            db.TenantDataRightsRequests.Add(row);
            await db.SaveChangesAsync();
        }

        public ValueTask DisposeAsync()
        {
            try
            {
                if (Directory.Exists(_artifactRoot))
                    Directory.Delete(_artifactRoot, recursive: true);
            }
            catch
            {
                // temp cleanup best-effort
            }

            return ValueTask.CompletedTask;
        }
    }
}
