using System.Text.RegularExpressions;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models.Constants;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Dev;

/// <summary>
/// Development-only purge of load-test mandants (<c>lt-tNNN</c>).
/// Operational demo tenants (<c>dev</c>, <c>prod</c>, <c>platform</c>, cafe/bar leftovers, <c>dev-*</c>) are never selected.
/// </summary>
public static class DevLoadTestTenantCleanup
{
    public const string ConfirmPhrase = "DELETE-LOAD-TEST-TENANTS";
    public const int SampleSize = 10;

    private static readonly Regex LoadTestSlug = new(
        @"^lt-t\d{3}$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly HashSet<string> ProtectedSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        "dev",
        "prod",
        "platform",
        "cafe",
        "bar",
        "test-cafe",
        "test-bar",
        "test_cafe",
        "test_bar",
        "www",
        "pos",
        "api",
        "admin",
    };

    private static readonly HashSet<string> ProtectedUserNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin@admin.com",
        "demo@demo.com",
        "manager1",
        "cashier1",
        "chef1",
        DemoTenantAdminUserIds.Dev,
        DemoTenantAdminUserIds.Prod,
    };

    public static bool IsLoadTestTenantSlug(string? slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return false;

        var value = slug.Trim();
        if (ProtectedSlugs.Contains(value) || LeftoverDemoTenantSlugs.Matches(value))
            return false;

        if (value.StartsWith("dev-", StringComparison.OrdinalIgnoreCase))
            return false;

        if (SystemTenantIds.IsPlatformSlug(value))
            return false;

        return LoadTestSlug.IsMatch(value);
    }

    public static async Task<DevLoadTestTenantCleanupPreview> PreviewAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var tenants = await SelectTargetsAsync(db, cancellationToken).ConfigureAwait(false);
        if (tenants.Count == 0)
            return new DevLoadTestTenantCleanupPreview(0, 0, 0, []);

        var tenantIds = tenants.Select(row => row.Id).ToList();
        var registers = await db.CashRegisters.IgnoreQueryFilters()
            .CountAsync(row => tenantIds.Contains(row.TenantId), cancellationToken)
            .ConfigureAwait(false);
        var users = await db.UserTenantMemberships.IgnoreQueryFilters()
            .Where(row => tenantIds.Contains(row.TenantId))
            .Select(row => row.UserId)
            .Distinct()
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);

        var sample = tenants
            .OrderBy(row => row.Slug, StringComparer.OrdinalIgnoreCase)
            .Take(SampleSize)
            .Select(row => new DevLoadTestTenantCleanupSample(row.Slug, row.Name))
            .ToList();

        return new DevLoadTestTenantCleanupPreview(tenants.Count, registers, users, sample);
    }

    public static async Task<DevLoadTestTenantCleanupResult> DeleteAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (db.Database.IsRelational())
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);
            var result = await DeleteCoreAsync(db, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }

        return await DeleteCoreAsync(db, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<DevLoadTestTenantCleanupResult> DeleteCoreAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var tenants = await SelectTargetsAsync(db, cancellationToken).ConfigureAwait(false);
        if (tenants.Any(row => !IsLoadTestTenantSlug(row.Slug)
            || row.Id == SystemTenantIds.Platform
            || row.Id == DemoTenantIds.Dev
            || row.Id == DemoTenantIds.Prod))
        {
            throw new LoadTestTenantCleanupBlockedException(
                "Refusing to delete a protected demo or platform tenant.");
        }

        if (tenants.Count == 0)
            return new DevLoadTestTenantCleanupResult(0, 0, 0, 0);

        var tenantIds = tenants.Select(row => row.Id).ToList();
        var registerIds = await db.CashRegisters.IgnoreQueryFilters()
            .Where(row => tenantIds.Contains(row.TenantId))
            .Select(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var registerResult = await DevLoadTestCashRegisterCleanup
            .DeleteRegisterIdsAsync(db, registerIds, cancellationToken)
            .ConfigureAwait(false);

        var deviceIds = await db.TseDevices.IgnoreQueryFilters()
            .Where(row => row.TenantId != null && tenantIds.Contains(row.TenantId.Value))
            .Select(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TseDeviceHealthSamples.IgnoreQueryFilters().Where(row =>
                (row.TenantId != null && tenantIds.Contains(row.TenantId.Value))
                || deviceIds.Contains(row.DeviceId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TseFailoverLogs.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TseHealingHistory.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);

        if (deviceIds.Count > 0)
        {
            var devices = await db.TseDevices.IgnoreQueryFilters()
                .Where(row => deviceIds.Contains(row.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var device in devices)
                device.PrimaryDeviceId = null;
            if (devices.Count > 0)
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            db.TseDevices.RemoveRange(devices);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var activityIds = await db.ActivityEvents.IgnoreQueryFilters()
            .Where(row => tenantIds.Contains(row.TenantId))
            .Select(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.ActivityEventReads.IgnoreQueryFilters().Where(row => activityIds.Contains(row.ActivityEventId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.ActivityEvents.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.AuditLogs.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.Products.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.Categories.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.SystemSettings.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TenantSettingsHistory.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);

        var memberIds = await db.UserTenantMemberships.IgnoreQueryFilters()
            .Where(row => tenantIds.Contains(row.TenantId))
            .Select(row => row.UserId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var sharedIds = memberIds.Count == 0
            ? []
            : await db.UserTenantMemberships.IgnoreQueryFilters()
                .Where(row => memberIds.Contains(row.UserId) && !tenantIds.Contains(row.TenantId))
                .Select(row => row.UserId)
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        var shared = sharedIds.ToHashSet(StringComparer.Ordinal);
        var exclusiveIds = memberIds.Where(id => !shared.Contains(id)).ToList();
        var exclusiveUsers = exclusiveIds.Count == 0
            ? []
            : await db.Users.IgnoreQueryFilters()
                .Where(row => exclusiveIds.Contains(row.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        var deletableUsers = exclusiveUsers
            .Where(row => !ProtectedUserNames.Contains(row.UserName ?? string.Empty))
            .ToList();
        var deletableIds = deletableUsers.Select(row => row.Id).ToList();

        await DevUserCartCleanup.ClearSplitSessionsForUsersAsync(db, deletableIds, cancellationToken)
            .ConfigureAwait(false);
        await DevUserShiftClosingCleanup.ClearForUsersAsync(db, deletableIds, cancellationToken)
            .ConfigureAwait(false);
        await DevUserCartCleanup.DeleteCartsForUsersAsync(db, deletableIds, cancellationToken)
            .ConfigureAwait(false);

        await ExecuteDeleteOrRemoveAsync(
            db,
            db.UserTenantMemberships.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        if (deletableUsers.Count > 0)
        {
            db.Users.RemoveRange(deletableUsers);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var tenantRows = await db.Tenants.IgnoreQueryFilters()
            .Where(row => tenantIds.Contains(row.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        db.Tenants.RemoveRange(tenantRows);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new DevLoadTestTenantCleanupResult(
            tenantRows.Count,
            deletableUsers.Count,
            registerResult.DeletedRegisters,
            shared.Count + (exclusiveUsers.Count - deletableUsers.Count));
    }

    private static async Task<List<TenantRow>> SelectTargetsAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var rows = await db.Tenants.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(row => row.Slug.ToLower().StartsWith("lt-t"))
            .Select(row => new TenantRow(row.Id, row.Slug, row.Name))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Where(row => IsLoadTestTenantSlug(row.Slug)).ToList();
    }

    private static async Task<int> ExecuteDeleteOrRemoveAsync<T>(
        AppDbContext db,
        IQueryable<T> query,
        CancellationToken cancellationToken)
        where T : class
    {
        if (db.Database.IsRelational())
            return await query.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        var rows = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
            return 0;

        db.RemoveRange(rows);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count;
    }

    private sealed record TenantRow(Guid Id, string Slug, string Name);
}

public sealed record DevLoadTestTenantCleanupPreview(
    int TotalTenants,
    int Registers,
    int Users,
    IReadOnlyList<DevLoadTestTenantCleanupSample> Sample);

public sealed record DevLoadTestTenantCleanupSample(string Slug, string Name);

public sealed record DevLoadTestTenantCleanupResult(
    int DeletedTenants,
    int DeletedUsers,
    int DeletedRegisters,
    int SkippedSharedUsers);

public sealed class DevLoadTestTenantCleanupRequest
{
    public string? Confirmation { get; set; }
}

public sealed class LoadTestTenantCleanupBlockedException : InvalidOperationException
{
    public LoadTestTenantCleanupBlockedException(string message)
        : base(message)
    {
    }
}
