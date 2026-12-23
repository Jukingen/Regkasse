using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.DataExport;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class RemainingDataExportCoverageTests
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid InactiveTenant = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    [Fact]
    public async Task TenantDataDeletionRequest_RequestIsIdempotentAndMarksExportReady()
    {
        var factory = await SeedTenantsAsync();
        var sut = new TenantDataDeletionRequestService(
            factory,
            NullLogger<TenantDataDeletionRequestService>.Instance);

        Assert.False(await sut.HasPendingRequestAsync(TenantA));
        var first = await sut.RequestDeletionAsync(TenantA, "mgr", "  close  ");
        var second = await sut.RequestDeletionAsync(TenantA, "mgr", "again");
        Assert.Equal(first.Id, second.Id);
        Assert.Equal("close", first.Reason);
        Assert.True(await sut.HasPendingRequestAsync(TenantA));

        await sut.MarkExportCompletedAsync(TenantA);
        await using var db = factory.CreateDbContext();
        var row = await db.TenantDataDeletionRequests.IgnoreQueryFilters().SingleAsync(r => r.Id == first.Id);
        Assert.Equal(TenantDataDeletionRequestStatuses.ExportReady, row.Status);
        Assert.NotNull(row.ExportCompletedAtUtc);

        await sut.MarkExportCompletedAsync(TenantB);
        Assert.False(await sut.HasPendingRequestAsync(TenantB));
    }

    [Fact]
    public async Task TenantDataDeletionRequest_RejectsMissingAndPurgedTenant()
    {
        var factory = await SeedTenantsAsync();
        var sut = new TenantDataDeletionRequestService(
            factory,
            NullLogger<TenantDataDeletionRequestService>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.RequestDeletionAsync(Guid.NewGuid(), "mgr", null));

        await using (var db = factory.CreateDbContext())
        {
            var tenant = await db.Tenants.IgnoreQueryFilters().SingleAsync(t => t.Id == TenantA);
            tenant.CustomerDataPurgedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        var purged = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.RequestDeletionAsync(TenantA, "mgr", null));
        Assert.Contains("already purged", purged.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TenantDataManagementOverview_CountsActiveTenantsAndPendingDeletion()
    {
        var factory = await SeedTenantsAsync();
        await using (var db = factory.CreateDbContext())
        {
            db.TenantDataDeletionRequests.Add(new TenantDataDeletionRequest
            {
                TenantId = TenantA,
                Status = TenantDataDeletionRequestStatuses.Pending,
                RequestedAtUtc = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        var sut = new TenantDataManagementOverviewService(factory, new LicenseLifecycleResolver());
        var overview = await sut.ListAsync();

        Assert.Equal(2, overview.TotalTenants);
        Assert.DoesNotContain(overview.Items, i => i.TenantId == InactiveTenant);
        Assert.Equal(1, overview.PendingDeletionRequestCount);
        var cafe = Assert.Single(overview.Items, i => i.TenantId == TenantA);
        Assert.True(cafe.HasPendingDeletionRequest);
        Assert.Equal(TenantDataDeletionRequestStatuses.Pending, cafe.DeletionRequestStatus);
        var other = Assert.Single(overview.Items, i => i.TenantId == TenantB);
        Assert.False(other.HasPendingDeletionRequest);
    }

    private static async Task<IDbContextFactory<AppDbContext>> SeedTenantsAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("ExportGap_" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = TenantTestDoubles.DbContextFactoryForTests(
            options,
            TenantTestDoubles.TenantAccessorReturning(null));
        await using var db = factory.CreateDbContext();
        db.Tenants.AddRange(
            new Tenant
            {
                Id = TenantA,
                Name = "Cafe",
                Slug = "cafe",
                IsActive = true,
                LicenseValidUntilUtc = DateTime.UtcNow.AddDays(-40),
            },
            new Tenant
            {
                Id = TenantB,
                Name = "Other",
                Slug = "other",
                IsActive = true,
                LicenseValidUntilUtc = DateTime.UtcNow.AddDays(20),
            },
            new Tenant
            {
                Id = InactiveTenant,
                Name = "Gone",
                Slug = "gone",
                IsActive = false,
            });
        await db.SaveChangesAsync();
        return factory;
    }
}
