using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.DataDeletion;
using KasseAPI_Final.Services.DataExport;
using KasseAPI_Final.Services.DataRights;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class CustomerDataRightsServiceFlowTests
{
    private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OtherTenantId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task CreateView_PersistsSummaryAndWritesAudit()
    {
        await using var harness = await Harness.CreateAsync();
        harness.Export
            .Setup(e => e.GetSummaryAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDataManagementSummaryDto
            {
                TenantId = TenantId,
                TenantName = "Cafe",
                TenantSlug = "cafe",
            });

        var dto = await harness.Sut.CreateAsync(TenantId, "view", "  need copy  ", "user-1");

        Assert.Equal(TenantDataRightsRequestTypes.View, dto.RequestType);
        Assert.Equal(TenantDataRightsRequestStatuses.Completed, dto.Status);
        Assert.Equal("need copy", dto.Reason);
        Assert.Equal("Cafe", dto.ViewSummary!.TenantName);
        harness.Audit.Verify(
            a => a.LogSystemOperationAsync(
                "TENANT_DATA_RIGHTS_VIEW",
                It.IsAny<string>(),
                "user-1",
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                TenantId,
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateExport_PackagesImmediately_AndAudits()
    {
        await using var harness = await Harness.CreateAsync();
        harness.Export
            .Setup(e => e.CreateExportAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns<Guid, CancellationToken>(async (id, ct) =>
            {
                await harness.MarkExportReadyAsync(id, ct);
                return new ExportResult { Succeeded = true, RequestId = id };
            });

        var dto = await harness.Sut.CreateAsync(TenantId, "EXPORT", null, "user-2");

        Assert.Equal(TenantDataRightsRequestStatuses.Ready, dto.Status);
        Assert.True(dto.CanDownload);
        Assert.Equal("https://api.regkasse.at/data/download/tok-ready", dto.DownloadLink);
        harness.Audit.Verify(
            a => a.LogSystemOperationAsync(
                "TENANT_DATA_RIGHTS_EXPORT",
                It.IsAny<string>(),
                "user-2",
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                TenantId,
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateExport_WhenPackagingFails_StaysProcessingForRetry()
    {
        await using var harness = await Harness.CreateAsync();
        harness.Export
            .Setup(e => e.CreateExportAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("zip failed"));

        var dto = await harness.Sut.CreateAsync(TenantId, "export", null, "user-2");

        Assert.Equal(TenantDataRightsRequestStatuses.Processing, dto.Status);
        Assert.Contains("zip failed", dto.ErrorMessage, StringComparison.Ordinal);
        Assert.False(dto.CanDownload);
    }

    [Fact]
    public async Task ProcessPendingExports_RetriesFailedRowsWithinDeadline()
    {
        await using var harness = await Harness.CreateAsync();
        var requestId = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = requestId,
            TenantId = TenantId,
            RequestType = TenantDataRightsRequestTypes.Export,
            Status = TenantDataRightsRequestStatuses.Failed,
            ProcessingDeadlineUtc = DateTime.UtcNow.AddHours(2),
        });
        harness.Export
            .Setup(e => e.CreateExportAsync(requestId, It.IsAny<CancellationToken>()))
            .Returns<Guid, CancellationToken>(async (id, ct) =>
            {
                await harness.MarkExportReadyAsync(id, ct);
                return new ExportResult { Succeeded = true, RequestId = id };
            });

        var processed = await harness.Sut.ProcessPendingExportsAsync();

        Assert.Equal(1, processed);
        var row = await harness.Sut.GetAsync(TenantId, requestId);
        Assert.Equal(TenantDataRightsRequestStatuses.Ready, row!.Status);
    }

    [Fact]
    public async Task ProcessPendingExports_MarksFailedWhenRetryThrows()
    {
        await using var harness = await Harness.CreateAsync();
        var requestId = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = requestId,
            TenantId = TenantId,
            RequestType = TenantDataRightsRequestTypes.Export,
            Status = TenantDataRightsRequestStatuses.Processing,
            ProcessingDeadlineUtc = DateTime.UtcNow.AddHours(1),
        });
        harness.Export
            .Setup(e => e.CreateExportAsync(requestId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("still failing"));

        var processed = await harness.Sut.ProcessPendingExportsAsync();

        Assert.Equal(0, processed);
        var row = await harness.Sut.GetAsync(TenantId, requestId);
        Assert.Equal(TenantDataRightsRequestStatuses.Failed, row!.Status);
        Assert.Contains("still failing", row.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DownloadExport_ReturnsBytesAndCompletesReadyRequest()
    {
        await using var harness = await Harness.CreateAsync();
        var requestId = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = requestId,
            TenantId = TenantId,
            RequestType = TenantDataRightsRequestTypes.Export,
            Status = TenantDataRightsRequestStatuses.Ready,
            ArtifactRelativePath = "cafe/export.zip",
            ArtifactFileName = "data-export.zip",
            DownloadToken = "tok",
            DownloadExpiresAtUtc = DateTime.UtcNow.AddDays(2),
        });
        harness.Artifacts
            .Setup(a => a.ReadAsync("cafe/export.zip", It.IsAny<CancellationToken>()))
            .ReturnsAsync("zip-bytes"u8.ToArray());

        var download = await harness.Sut.DownloadExportAsync(TenantId, requestId);

        Assert.Equal("data-export.zip", download.FileName);
        Assert.Equal("zip-bytes"u8.ToArray(), download.Data);
        var row = await harness.Sut.GetAsync(TenantId, requestId);
        Assert.Equal(TenantDataRightsRequestStatuses.Completed, row!.Status);
    }

    [Fact]
    public async Task DownloadExport_RejectsWrongTypeMissingArtifactAndCrossTenant()
    {
        await using var harness = await Harness.CreateAsync();
        var viewId = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = viewId,
            TenantId = TenantId,
            RequestType = TenantDataRightsRequestTypes.View,
            Status = TenantDataRightsRequestStatuses.Completed,
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.DownloadExportAsync(TenantId, viewId));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.DownloadExportAsync(OtherTenantId, viewId));

        var exportId = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = exportId,
            TenantId = TenantId,
            RequestType = TenantDataRightsRequestTypes.Export,
            Status = TenantDataRightsRequestStatuses.Processing,
        });
        var notReady = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.DownloadExportAsync(TenantId, exportId));
        Assert.Contains("not ready", notReady.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateDelete_LinksDeletionWorkflowAndAudits()
    {
        await using var harness = await Harness.CreateAsync();
        var deletionId = Guid.NewGuid();
        harness.Deletion
            .Setup(d => d.RequestDeletionAsync(TenantId, "mgr", "close shop", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDataDeletionRequestDto
            {
                Id = deletionId,
                Status = TenantDataDeletionRequestStatuses.Pending,
                PurgeEligibleAtUtc = DateTime.UtcNow.AddDays(7),
            });

        var dto = await harness.Sut.CreateAsync(TenantId, "delete", "close shop", "mgr");

        Assert.Equal(TenantDataRightsRequestStatuses.PendingApproval, dto.Status);
        Assert.Equal(deletionId, dto.LinkedDeletionRequestId);
        Assert.True(dto.CanConfirm);
        Assert.False(dto.CanExecute);
        harness.Audit.Verify(
            a => a.LogSystemOperationAsync(
                "TENANT_DATA_RIGHTS_DELETE",
                It.IsAny<string>(),
                "mgr",
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                TenantId,
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateDelete_IsIdempotentForOpenLinkedRequest()
    {
        await using var harness = await Harness.CreateAsync();
        var deletionId = Guid.NewGuid();
        harness.Deletion
            .Setup(d => d.RequestDeletionAsync(TenantId, It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDataDeletionRequestDto
            {
                Id = deletionId,
                Status = TenantDataDeletionRequestStatuses.Pending,
            });

        var first = await harness.Sut.CreateAsync(TenantId, "delete", null, "mgr");
        var second = await harness.Sut.CreateAsync(TenantId, "delete", null, "mgr");

        Assert.Equal(first.Id, second.Id);
        Assert.Single(await harness.Sut.ListAsync(TenantId));
    }

    [Fact]
    public async Task ConfirmAndExecuteDelete_AdvanceStatus()
    {
        await using var harness = await Harness.CreateAsync();
        var deletionId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = requestId,
            TenantId = TenantId,
            RequestType = TenantDataRightsRequestTypes.Delete,
            Status = TenantDataRightsRequestStatuses.PendingApproval,
            LinkedDeletionRequestId = deletionId,
        });
        await harness.SeedDeletionAsync(new TenantDataDeletionRequest
        {
            Id = deletionId,
            TenantId = TenantId,
            Status = TenantDataDeletionRequestStatuses.Pending,
        });

        harness.Deletion
            .Setup(d => d.ConfirmDeletionAsync(TenantId, deletionId, "sa", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantDataDeletionRequestDto
            {
                Id = deletionId,
                Status = TenantDataDeletionRequestStatuses.Confirmed,
                PurgeEligibleAtUtc = DateTime.UtcNow.AddDays(7),
            });

        var confirmed = await harness.Sut.ConfirmDeleteAsync(TenantId, requestId, "sa");
        Assert.Equal(TenantDataRightsRequestStatuses.Confirmed, confirmed.Status);

        harness.Deletion
            .Setup(d => d.ExecutePurgeAsync(deletionId, "sa", TenantDataDeletionExecutedVia.Manual, It.IsAny<CancellationToken>()))
            .ReturnsAsync(DeletionResult.Success(deletionId, TenantId, new Dictionary<string, int> { ["customers"] = 2 }));

        var executed = await harness.Sut.ExecuteDeleteAsync(TenantId, requestId, "sa");
        Assert.True(executed.Succeeded);
        var row = await harness.Sut.GetAsync(TenantId, requestId);
        Assert.Equal(TenantDataRightsRequestStatuses.Completed, row!.Status);
    }

    [Fact]
    public async Task ExecuteDelete_ReturnsTypedFailures()
    {
        await using var harness = await Harness.CreateAsync();
        var missing = await harness.Sut.ExecuteDeleteAsync(TenantId, Guid.NewGuid(), "sa");
        Assert.False(missing.Succeeded);
        Assert.Equal(DataDeletionErrorCodes.NotFound, missing.ErrorCode);

        var viewId = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = viewId,
            TenantId = TenantId,
            RequestType = TenantDataRightsRequestTypes.View,
            Status = TenantDataRightsRequestStatuses.Completed,
        });
        var wrongType = await harness.Sut.ExecuteDeleteAsync(TenantId, viewId, "sa");
        Assert.Equal(DataDeletionErrorCodes.InvalidStatus, wrongType.ErrorCode);
    }

    [Fact]
    public async Task Create_RejectsUnknownTypeAndMissingTenant()
    {
        await using var harness = await Harness.CreateAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.CreateAsync(TenantId, "archive", null, "u"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.CreateAsync(Guid.NewGuid(), "view", null, "u"));
    }

    [Fact]
    public async Task GetAndList_AreTenantScoped()
    {
        await using var harness = await Harness.CreateAsync();
        var id = Guid.NewGuid();
        await harness.SeedRequestAsync(new TenantDataRightsRequest
        {
            Id = id,
            TenantId = TenantId,
            RequestType = TenantDataRightsRequestTypes.View,
            Status = TenantDataRightsRequestStatuses.Completed,
            ViewPayloadJson = """{"tenantId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","tenantName":"Cafe","tenantSlug":"cafe"}""",
        });

        Assert.Null(await harness.Sut.GetAsync(OtherTenantId, id));
        Assert.Empty(await harness.Sut.ListAsync(OtherTenantId));
        var got = await harness.Sut.GetAsync(TenantId, id);
        Assert.Equal("Cafe", got!.ViewSummary!.TenantName);
        Assert.Single(await harness.Sut.ListAsync(TenantId));
    }

    private sealed class Harness : IAsyncDisposable
    {
        private readonly string _dbName;
        public required IDbContextFactory<AppDbContext> Factory { get; init; }
        public required CustomerDataRightsService Sut { get; init; }
        public required Mock<IDataExportService> Export { get; init; }
        public required Mock<IDataDeletionService> Deletion { get; init; }
        public required Mock<IDataRightsArtifactStore> Artifacts { get; init; }
        public required Mock<IAuditLogService> Audit { get; init; }

        private Harness(string dbName) => _dbName = dbName;

        public static async Task<Harness> CreateAsync()
        {
            var dbName = "Rights_" + Guid.NewGuid().ToString("N");
            var options = CreateDbOptions(dbName);
            var factory = TenantTestDoubles.DbContextFactoryForTests(options, TenantTestDoubles.TenantAccessorReturning(null));
            await using (var db = factory.CreateDbContext())
            {
                db.Tenants.AddRange(
                    new Tenant { Id = TenantId, Name = "Cafe", Slug = "cafe", IsActive = true },
                    new Tenant { Id = OtherTenantId, Name = "Other", Slug = "other", IsActive = true });
                await db.SaveChangesAsync();
            }

            var export = new Mock<IDataExportService>();
            var deletion = new Mock<IDataDeletionService>();
            var artifacts = new Mock<IDataRightsArtifactStore>();
            var audit = new Mock<IAuditLogService>();
            audit.Setup(a => a.LogSystemOperationAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<AuditLogStatus>(), It.IsAny<string?>(),
                    It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>(),
                    It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                    It.IsAny<AuditEventType?>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(),
                    It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()))
                .ReturnsAsync(new AuditLog());

            var sut = new CustomerDataRightsService(
                factory,
                export.Object,
                deletion.Object,
                artifacts.Object,
                Options.Create(new DataExportOptions
                {
                    PublicApiBaseUrl = "https://api.regkasse.at",
                    DownloadPathTemplate = "/data/download/{token}",
                }),
                audit.Object,
                new FileNamingService(NullCurrentTenantAccessor.Instance),
                NullLogger<CustomerDataRightsService>.Instance);

            return new Harness(dbName)
            {
                Factory = factory,
                Sut = sut,
                Export = export,
                Deletion = deletion,
                Artifacts = artifacts,
                Audit = audit,
            };
        }

        public async Task SeedRequestAsync(TenantDataRightsRequest row)
        {
            await using var db = Factory.CreateDbContext();
            db.TenantDataRightsRequests.Add(row);
            await db.SaveChangesAsync();
        }

        public async Task SeedDeletionAsync(TenantDataDeletionRequest row)
        {
            await using var db = Factory.CreateDbContext();
            db.TenantDataDeletionRequests.Add(row);
            await db.SaveChangesAsync();
        }

        public async Task MarkExportReadyAsync(Guid id, CancellationToken ct)
        {
            await using var db = Factory.CreateDbContext();
            var row = await db.TenantDataRightsRequests.IgnoreQueryFilters().SingleAsync(r => r.Id == id, ct);
            row.Status = TenantDataRightsRequestStatuses.Ready;
            row.ArtifactRelativePath = "cafe/export.zip";
            row.ArtifactFileName = "data-export.zip";
            row.DownloadToken = "tok-ready";
            row.DownloadExpiresAtUtc = DateTime.UtcNow.AddDays(7);
            row.ReadyAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        public ValueTask DisposeAsync()
        {
            _ = _dbName;
            return ValueTask.CompletedTask;
        }

        private static DbContextOptions<AppDbContext> CreateDbOptions(string dbName) =>
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
    }
}
