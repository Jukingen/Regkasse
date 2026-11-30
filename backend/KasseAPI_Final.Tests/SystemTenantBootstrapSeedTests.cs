using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Seed;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Constants;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Hosting;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class SystemTenantBootstrapSeedTests
{
    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"SystemTenantBootstrap_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, NullCurrentTenantAccessor.Instance);
    }

    private static IHostEnvironment Host(string environmentName)
    {
        var env = new Mock<IHostEnvironment>();
        env.Setup(e => e.EnvironmentName).Returns(environmentName);
        return env.Object;
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    public async Task EmptyDatabase_NonProduction_CreatesPlatformAndDevTenants(string environmentName)
    {
        await using var db = CreateDb();

        var result = await SystemTenantBootstrapSeed.EnsureAsync(db, Host(environmentName));

        Assert.True(result.PlatformCreated);
        Assert.True(result.DevCreated);

        var platform = await db.Tenants.SingleAsync(t => t.Id == SystemTenantIds.Platform);
        Assert.Equal("platform", platform.Slug);
        Assert.Equal(SystemTenantBootstrapSeed.PlatformTenantName, platform.Name);
        Assert.Equal(TenantStatuses.Suspended, platform.Status);
        Assert.False(platform.IsActive);
        Assert.Null(platform.Email);

        var dev = await db.Tenants.SingleAsync(t => t.Id == DemoTenantIds.Dev);
        Assert.Equal("dev", dev.Slug);
        Assert.Equal(SystemTenantBootstrapSeed.DevTenantName, dev.Name);
        Assert.Equal(TenantStatuses.Active, dev.Status);
        Assert.True(dev.IsActive);
        Assert.Equal(SystemTenantBootstrapSeed.DevTenantEmail, dev.Email);
    }

    [Fact]
    public async Task EmptyDatabase_Production_CreatesOnlyThePlatformSentinel()
    {
        await using var db = CreateDb();

        var result = await SystemTenantBootstrapSeed.EnsureAsync(db, Host("Production"));

        Assert.True(result.PlatformCreated);
        Assert.False(result.DevCreated);
        Assert.Equal(new[] { SystemTenantIds.Platform }, await db.Tenants.Select(t => t.Id).ToArrayAsync());
    }

    [Fact]
    public async Task SecondRun_CreatesNothingAndChangesNothing()
    {
        await using var db = CreateDb();
        await SystemTenantBootstrapSeed.EnsureAsync(db, Host("Staging"));
        var before = await db.Tenants.AsNoTracking().OrderBy(t => t.Slug).ToListAsync();

        var second = await SystemTenantBootstrapSeed.EnsureAsync(db, Host("Staging"));

        Assert.False(second.PlatformCreated);
        Assert.False(second.DevCreated);
        var after = await db.Tenants.AsNoTracking().OrderBy(t => t.Slug).ToListAsync();
        Assert.Equal(before.Count, after.Count);
        Assert.Equal(before.Select(t => (t.Id, t.Name, t.Status, t.IsActive, t.UpdatedAt)),
            after.Select(t => (t.Id, t.Name, t.Status, t.IsActive, t.UpdatedAt)));
    }

    [Fact]
    public async Task ExistingRows_AreNeverModified()
    {
        await using var db = CreateDb();
        var past = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        db.Tenants.Add(new Tenant
        {
            Id = SystemTenantIds.Platform, Name = "Custom platform name", Slug = "platform",
            Status = TenantStatuses.Active, IsActive = true, CreatedAt = past, UpdatedAt = past,
        });
        db.Tenants.Add(new Tenant
        {
            Id = DemoTenantIds.Dev, Name = "Renamed dev", Slug = "dev",
            Status = TenantStatuses.Suspended, IsActive = false, CreatedAt = past, UpdatedAt = past,
        });
        await db.SaveChangesAsync();

        var result = await SystemTenantBootstrapSeed.EnsureAsync(db, Host("Development"));

        Assert.False(result.PlatformCreated);
        Assert.False(result.DevCreated);
        var platform = await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == SystemTenantIds.Platform);
        Assert.Equal("Custom platform name", platform.Name);
        Assert.Equal(TenantStatuses.Active, platform.Status);
        Assert.Equal(past, platform.UpdatedAt);
        var dev = await db.Tenants.AsNoTracking().SingleAsync(t => t.Id == DemoTenantIds.Dev);
        Assert.Equal("Renamed dev", dev.Name);
        Assert.Equal(TenantStatuses.Suspended, dev.Status);
        Assert.Equal(past, dev.UpdatedAt);
    }

    [Fact]
    public async Task ArchivedDevTenant_IsNotResurrectedOrDuplicated()
    {
        await using var db = CreateDb();
        db.Tenants.Add(new Tenant
        {
            Id = DemoTenantIds.Dev, Name = "Development", Slug = "dev",
            Status = TenantStatuses.Archived, IsActive = false, DeletedAtUtc = DateTime.UtcNow.AddDays(-1),
            CreatedAt = DateTime.UtcNow.AddDays(-30), UpdatedAt = DateTime.UtcNow.AddDays(-1),
        });
        await db.SaveChangesAsync();

        var result = await SystemTenantBootstrapSeed.EnsureAsync(db, Host("Staging"));

        Assert.False(result.DevCreated);
        var dev = await db.Tenants.AsNoTracking().SingleAsync(t => t.Slug == "dev");
        Assert.Equal(TenantStatuses.Archived, dev.Status);
        Assert.NotNull(dev.DeletedAtUtc);
    }

    [Fact]
    public async Task SlugCollisionUnderAnotherId_InsertsNothing()
    {
        await using var db = CreateDb();
        var otherId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = otherId, Name = "Somebody's dev", Slug = "dev",
            Status = TenantStatuses.Active, IsActive = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var result = await SystemTenantBootstrapSeed.EnsureAsync(db, Host("Development"));

        Assert.False(result.DevCreated);
        Assert.True(result.PlatformCreated);
        Assert.Equal(otherId, (await db.Tenants.AsNoTracking().SingleAsync(t => t.Slug == "dev")).Id);
        Assert.DoesNotContain(await db.Tenants.AsNoTracking().ToListAsync(), t => t.Id == DemoTenantIds.Dev);
    }
}
