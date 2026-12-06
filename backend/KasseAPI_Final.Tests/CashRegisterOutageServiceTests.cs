using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Tse;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class CashRegisterOutageServiceTests
{
    [Fact]
    public async Task GetStatus_OpensReceiptOutage_WhenHealthOfflinePastGrace()
    {
        var tenantId = Guid.NewGuid();
        var registerId = Guid.NewGuid();
        await using var db = CreateDb(tenantId);
        var health = new StubHealth(new TseHealthSnapshot
        {
            Status = TseOperationalHealth.Offline,
            LastSuccessfulPingUtc = DateTime.UtcNow.AddMinutes(-45),
            LastCheckUtc = DateTime.UtcNow
        });
        var sut = new CashRegisterOutageService(
            db,
            health,
            Options.Create(new AusfallOptions { AusfallGraceMinutes = 30 }).ToMonitor(),
            NullLogger<CashRegisterOutageService>.Instance);

        var status = await sut.GetStatusAsync(tenantId, registerId);

        Assert.True(status.Active);
        Assert.Equal(registerId, status.CashRegisterId);
        var episode = await db.RksvAusfallEpisodes.SingleAsync();
        Assert.True(episode.IsActiveOutage);
        Assert.Equal(RksvAusfallOperationKinds.Ausfall, episode.OperationKind);
        Assert.Equal(registerId, episode.CashRegisterId);
        Assert.Equal(CashRegisterOutageService.HealthActor, episode.CreatedBy);
    }

    [Fact]
    public async Task GetStatus_DoesNotOpen_WhenOfflineIsInsideGrace()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateDb(tenantId);
        var health = new StubHealth(new TseHealthSnapshot
        {
            Status = TseOperationalHealth.Offline,
            LastSuccessfulPingUtc = DateTime.UtcNow.AddMinutes(-5),
            LastCheckUtc = DateTime.UtcNow
        });
        var sut = new CashRegisterOutageService(
            db,
            health,
            Options.Create(new AusfallOptions { AusfallGraceMinutes = 30 }).ToMonitor(),
            NullLogger<CashRegisterOutageService>.Instance);

        var status = await sut.GetStatusAsync(tenantId, Guid.NewGuid());

        Assert.False(status.Active);
        Assert.Empty(db.RksvAusfallEpisodes);
    }

    private static AppDbContext CreateDb(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"Outage_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(tenantId));
    }

    private sealed class StubHealth : ITseHealthMonitor
    {
        public StubHealth(TseHealthSnapshot snapshot) => Snapshot = snapshot;

        public TseHealthSnapshot Snapshot { get; }

        public event EventHandler<TseHealthChangedEventArgs>? StatusChanged
        {
            add { }
            remove { }
        }
    }
}
