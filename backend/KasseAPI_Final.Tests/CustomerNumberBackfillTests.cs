using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Seed;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class CustomerNumberBackfillTests
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public void Cli_Defaults_To_DryRun_And_Recognizes_Apply()
    {
        Assert.True(CustomerNumberBackfillCli.TryParse(["--backfill-customer-numbers"], out var dryApply));
        Assert.False(dryApply);

        Assert.True(CustomerNumberBackfillCli.TryParse(["--backfill-customer-numbers", "--apply"], out var apply));
        Assert.True(apply);

        Assert.False(CustomerNumberBackfillCli.TryParse(["--seed-command", "prune-dev-users"], out _));
    }

    [Fact]
    public async Task BuildPlan_Assigns_PerTenant_K_Sequence_And_Skips_Seed_Numbers()
    {
        await using var db = CreateDb();
        SeedTenants(db);
        var older = new DateTime(2026, 7, 16, 12, 0, 0, DateTimeKind.Utc);
        var newer = older.AddMinutes(5);
        db.Customers.AddRange(
            Customer(TenantA, "Seed D", "D-vet-1", older),
            Customer(TenantA, "Seed Demo", "DEMO-CUST-01", older),
            Customer(TenantA, "Guest", "GUEST-000", older, isSystem: true),
            Customer(TenantA, "Existing K", "K-000003", older),
            Customer(TenantA, "Older empty", "", older),
            Customer(TenantA, "Newer empty", "", newer),
            Customer(TenantB, "Other empty", "", older));
        await db.SaveChangesAsync();

        var plan = await CustomerNumberBackfill.BuildPlanAsync(db);

        Assert.Equal(3, plan.EmptyCount);
        var tenantA = Assert.Single(plan.Tenants, t => t.TenantId == TenantA);
        Assert.Equal(3, tenantA.MaxGeneratedSequence);
        Assert.Equal(["K-000004", "K-000005"], tenantA.Assignments.Select(a => a.ProposedNumber).ToArray());
        Assert.Equal("Older empty", tenantA.Assignments[0].Name);
        Assert.Equal("Newer empty", tenantA.Assignments[1].Name);

        var tenantB = Assert.Single(plan.Tenants, t => t.TenantId == TenantB);
        Assert.Equal(0, tenantB.MaxGeneratedSequence);
        Assert.Equal("K-000001", Assert.Single(tenantB.Assignments).ProposedNumber);

        Assert.Equal("D-vet-1", (await db.Customers.IgnoreQueryFilters().SingleAsync(c => c.Name == "Seed D")).CustomerNumber);
        Assert.Equal("DEMO-CUST-01", (await db.Customers.IgnoreQueryFilters().SingleAsync(c => c.Name == "Seed Demo")).CustomerNumber);
        Assert.Equal("GUEST-000", (await db.Customers.IgnoreQueryFilters().SingleAsync(c => c.Name == "Guest")).CustomerNumber);
        Assert.Equal("", (await db.Customers.IgnoreQueryFilters().SingleAsync(c => c.Name == "Older empty")).CustomerNumber);
    }

    [Fact]
    public async Task BuildPlan_Increments_When_Proposed_Number_Is_Taken()
    {
        await using var db = CreateDb();
        SeedTenants(db);
        db.Customers.AddRange(
            Customer(TenantA, "Manual collision", "K-000001", DateTime.UtcNow),
            Customer(TenantA, "Empty", "", DateTime.UtcNow));
        await db.SaveChangesAsync();

        var plan = await CustomerNumberBackfill.BuildPlanAsync(db);
        Assert.Equal("K-000002", Assert.Single(plan.Assignments).ProposedNumber);
    }

    [Fact]
    public async Task Apply_Fills_Empty_Rows_And_Rerun_Is_NoOp()
    {
        await using var db = CreateDb();
        SeedTenants(db);
        db.Customers.AddRange(
            Customer(TenantA, "Keep", "DEMO-POLISH-01", DateTime.UtcNow),
            Customer(TenantA, "Empty one", "", DateTime.UtcNow.AddMinutes(-2)),
            Customer(TenantA, "Empty two", "", DateTime.UtcNow.AddMinutes(-1)));
        await db.SaveChangesAsync();

        var first = await CustomerNumberBackfill.ApplyAsync(db);
        Assert.Equal(2, first);
        Assert.Equal("K-000001", (await db.Customers.IgnoreQueryFilters().SingleAsync(c => c.Name == "Empty one")).CustomerNumber);
        Assert.Equal("K-000002", (await db.Customers.IgnoreQueryFilters().SingleAsync(c => c.Name == "Empty two")).CustomerNumber);
        Assert.Equal("DEMO-POLISH-01", (await db.Customers.IgnoreQueryFilters().SingleAsync(c => c.Name == "Keep")).CustomerNumber);

        var second = await CustomerNumberBackfill.ApplyAsync(db);
        Assert.Equal(0, second);
        Assert.Equal(0, await db.Customers.IgnoreQueryFilters().CountAsync(c => c.CustomerNumber == ""));
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"CustomerNumberBackfill_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, NullCurrentTenantAccessor.Instance);
    }

    private static void SeedTenants(AppDbContext db)
    {
        db.Tenants.AddRange(
            new Tenant { Id = TenantA, Name = "Tenant A", Slug = "tenant-a", CreatedAt = DateTime.UtcNow, IsActive = true },
            new Tenant { Id = TenantB, Name = "Tenant B", Slug = "tenant-b", CreatedAt = DateTime.UtcNow, IsActive = true });
    }

    private static Customer Customer(
        Guid tenantId,
        string name,
        string number,
        DateTime createdAt,
        bool isSystem = false) =>
        new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = name,
            CustomerNumber = number,
            Email = "",
            Phone = "",
            Address = "",
            TaxNumber = "",
            Notes = "",
            IsSystem = isSystem,
            IsActive = true,
            CreatedAt = createdAt,
        };
}
