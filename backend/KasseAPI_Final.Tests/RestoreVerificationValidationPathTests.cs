using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models.Backup;
using KasseAPI_Final.Models.RestoreVerification;
using KasseAPI_Final.Services.Backup;
using KasseAPI_Final.Services.RestoreVerification;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class RestoreVerificationValidationPathTests
{
    [Fact]
    public async Task ValidDump_WithListSuccess_MarksRunSucceeded()
    {
        var dbName = $"rv_ok_{Guid.NewGuid():N}";
        var temp = Directory.CreateTempSubdirectory($"rv_ok_{Guid.NewGuid():N}");
        try
        {
            await SeedQueuedRunWithDumpAsync(dbName, temp.FullName, "logical.dump", writeFile: true);
            var list = ListInspector(success: true);
            var orchestrator = CreateOrchestrator(dbName, temp.FullName, list.Object);

            await orchestrator.ProcessNextExclusiveBodyAsync(CancellationToken.None);

            await using var scope = CreateScopeFactory(dbName).CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var run = await db.RestoreVerificationRuns.AsNoTracking().SingleAsync();
            Assert.Equal(RestoreVerificationStatus.Succeeded, run.Status);
            Assert.Null(run.FailureCode);
            Assert.True(run.PgRestoreListPassed);
            Assert.Equal("ISOLATED_PG_RESTORE_DISABLED", run.RestoreAttemptSkipReason);
            list.Verify(x => x.InspectDumpFileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    [Fact]
    public async Task CorruptDump_ListFailure_MarksPgRestoreListFailed()
    {
        var dbName = $"rv_corrupt_{Guid.NewGuid():N}";
        var temp = Directory.CreateTempSubdirectory($"rv_corrupt_{Guid.NewGuid():N}");
        try
        {
            await SeedQueuedRunWithDumpAsync(dbName, temp.FullName, "logical.dump", writeFile: true, contents: "not-a-dump");
            var list = ListInspector(success: false, stderr: "pg_restore: error: did not find magic string");
            var orchestrator = CreateOrchestrator(dbName, temp.FullName, list.Object);

            await orchestrator.ProcessNextExclusiveBodyAsync(CancellationToken.None);

            await using var scope = CreateScopeFactory(dbName).CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var run = await db.RestoreVerificationRuns.AsNoTracking().SingleAsync();
            Assert.Equal(RestoreVerificationStatus.Failed, run.Status);
            Assert.Equal("PG_RESTORE_LIST_FAILED", run.FailureCode);
            Assert.Contains("did not find magic string", run.FailureDetail ?? "", StringComparison.Ordinal);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    [Fact]
    public async Task MissingBackupFile_MarksNoDumpAvailable()
    {
        var dbName = $"rv_missing_{Guid.NewGuid():N}";
        var temp = Directory.CreateTempSubdirectory($"rv_missing_{Guid.NewGuid():N}");
        try
        {
            await SeedQueuedRunWithDumpAsync(dbName, temp.FullName, "gone.dump", writeFile: false);
            var list = new Mock<IPgRestoreListInspector>(MockBehavior.Strict);
            var orchestrator = CreateOrchestrator(dbName, temp.FullName, list.Object);

            await orchestrator.ProcessNextExclusiveBodyAsync(CancellationToken.None);

            await using var scope = CreateScopeFactory(dbName).CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var run = await db.RestoreVerificationRuns.AsNoTracking().SingleAsync();
            Assert.Equal(RestoreVerificationStatus.Failed, run.Status);
            Assert.Equal("NO_DUMP_AVAILABLE", run.FailureCode);
            Assert.Null(run.SourceBackupArtifactId);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    [Fact]
    public async Task NoSuccessfulBackup_MarksNoDumpAvailable()
    {
        var dbName = $"rv_none_{Guid.NewGuid():N}";
        await using (var scope = CreateScopeFactory(dbName).CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.RestoreVerificationRuns.Add(new RestoreVerificationRun
            {
                Status = RestoreVerificationStatus.Queued,
                TriggerSource = RestoreVerificationTriggerSource.Manual,
                RequestedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var orchestrator = CreateOrchestrator(dbName, Path.GetTempPath(), Mock.Of<IPgRestoreListInspector>());
        await orchestrator.ProcessNextExclusiveBodyAsync(CancellationToken.None);

        await using var assertScope = CreateScopeFactory(dbName).CreateAsyncScope();
        var dbOut = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var run = await dbOut.RestoreVerificationRuns.AsNoTracking().SingleAsync();
        Assert.Equal(RestoreVerificationStatus.Failed, run.Status);
        Assert.Equal("NO_DUMP_AVAILABLE", run.FailureCode);
    }

    [Fact]
    public async Task IsolatedRestoreSuccess_MarksRunSucceeded()
    {
        var dbName = $"rv_iso_ok_{Guid.NewGuid():N}";
        var temp = Directory.CreateTempSubdirectory($"rv_iso_ok_{Guid.NewGuid():N}");
        const string adminCsName = "RvIsolatedAdminOk";
        try
        {
            await SeedQueuedRunWithDumpAsync(dbName, temp.FullName, "logical.dump", writeFile: true);
            var list = ListInspector(success: true);
            var isolated = new Mock<IPgRestoreIsolatedRestoreRunner>();
            isolated
                .Setup(x => x.RestoreCustomDumpToEphemeralDatabaseAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<TimeSpan>(),
                    It.IsAny<bool>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PgRestoreIsolatedRestoreOutcome
                {
                    Success = true,
                    ExitCode = 0,
                    DatabaseName = "rv_clone"
                });

            var orchestrator = CreateOrchestrator(
                dbName,
                temp.FullName,
                list.Object,
                isolated.Object,
                new RestoreVerificationOptions
                {
                    IncludeLiveIntegrityChecks = false,
                    IsolatedPgRestoreEnabled = true,
                    IsolatedRestoreAdminConnectionStringName = adminCsName,
                    PostRestoreSqlChecksEnabled = false,
                    AllowNonPgDumpBackupSource = true
                },
                ConfigWithConnection(adminCsName, "Host=127.0.0.1;Port=5432;Username=u;Password=p;Database=postgres"));

            await orchestrator.ProcessNextExclusiveBodyAsync(CancellationToken.None);

            await using var scope = CreateScopeFactory(dbName).CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var run = await db.RestoreVerificationRuns.AsNoTracking().SingleAsync();
            Assert.Equal(RestoreVerificationStatus.Succeeded, run.Status);
            Assert.True(run.RestoreAttemptExecuted);
            Assert.True(run.RestoreAttemptPassed);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private static async Task SeedQueuedRunWithDumpAsync(
        string dbName,
        string staging,
        string descriptor,
        bool writeFile,
        string contents = "PGDMP")
    {
        if (writeFile)
            await File.WriteAllTextAsync(Path.Combine(staging, descriptor), contents);

        await using var scope = CreateScopeFactory(dbName).CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var backupRunId = Guid.NewGuid();
        db.BackupRuns.Add(new BackupRun
        {
            Id = backupRunId,
            Status = BackupRunStatus.Succeeded,
            TriggerSource = BackupTriggerSource.Manual,
            AdapterKind = "Fake",
            RequestedAt = DateTime.UtcNow,
            CompletedAt = DateTime.UtcNow
        });
        db.BackupArtifacts.Add(new BackupArtifact
        {
            BackupRunId = backupRunId,
            ArtifactType = BackupArtifactType.LogicalDump,
            StorageDescriptor = descriptor,
            LifecycleState = BackupArtifactLifecycleState.ExternalCopyVerified,
            CreatedAt = DateTime.UtcNow
        });
        db.RestoreVerificationRuns.Add(new RestoreVerificationRun
        {
            Status = RestoreVerificationStatus.Queued,
            TriggerSource = RestoreVerificationTriggerSource.Manual,
            RequestedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private static Mock<IPgRestoreListInspector> ListInspector(bool success, string? stderr = null)
    {
        var list = new Mock<IPgRestoreListInspector>();
        list.Setup(x => x.InspectDumpFileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PgRestoreListInspectResult
            {
                Success = success,
                ExitCode = success ? 0 : 1,
                NonEmptyLineCount = success ? 4 : 0,
                StdErrSnippet = stderr
            });
        return list;
    }

    private static RestoreVerificationOrchestratorHostedService CreateOrchestrator(
        string dbName,
        string staging,
        IPgRestoreListInspector list,
        IPgRestoreIsolatedRestoreRunner? isolated = null,
        RestoreVerificationOptions? restoreOpts = null,
        IConfiguration? configuration = null)
    {
        var hostEnv = new Mock<IHostEnvironment>();
        hostEnv.Setup(h => h.EnvironmentName).Returns(Environments.Development);
        restoreOpts ??= new RestoreVerificationOptions
        {
            IncludeLiveIntegrityChecks = false,
            IsolatedPgRestoreEnabled = false,
            AllowNonPgDumpBackupSource = true
        };
        return new RestoreVerificationOrchestratorHostedService(
            CreateScopeFactory(dbName),
            OptionsMonitorOf(restoreOpts),
            OptionsMonitorOf(new BackupOptions { ArtifactStagingRoot = staging }),
            hostEnv.Object,
            configuration ?? new ConfigurationBuilder().Build(),
            Mock.Of<IRestoreVerificationOrchestratorDistributedLock>(),
            list,
            isolated ?? Mock.Of<IPgRestoreIsolatedRestoreRunner>(),
            Mock.Of<IPostRestoreDrillSqlChecker>(),
            Mock.Of<IRestoredDatabaseApplicationSmokeRunner>(),
            Mock.Of<IFiscalGoLiveValidationRunner>(),
            Mock.Of<IApplicationRecoverySmokeProbe>(),
            RestoreVerificationTestDoubles.ExternalDependencyEvidence(),
            new RestoreVerificationOperationalReadinessService(OptionsMonitorOf(restoreOpts), hostEnv.Object),
            Mock.Of<IRestoreVerificationOrchestratorMetrics>(),
            Mock.Of<IBackupAlertPublisher>(),
            NullLogger<RestoreVerificationOrchestratorHostedService>.Instance);
    }

    private static IServiceScopeFactory CreateScopeFactory(string inMemoryDbName)
    {
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(inMemoryDbName));
        services.AddScoped<IBackupRunQueryService, BackupRunQueryService>();
        var sp = services.BuildServiceProvider();
        return sp.GetRequiredService<IServiceScopeFactory>();
    }

    private static IOptionsMonitor<T> OptionsMonitorOf<T>(T value) where T : class, new()
    {
        var mock = new Mock<IOptionsMonitor<T>>();
        mock.Setup(m => m.CurrentValue).Returns(value);
        return mock.Object;
    }

    private static IConfiguration ConfigWithConnection(string name, string connectionString) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{name}"] = connectionString
            })
            .Build();

    private static void TryDelete(DirectoryInfo temp)
    {
        try { temp.Delete(recursive: true); } catch { }
    }
}
