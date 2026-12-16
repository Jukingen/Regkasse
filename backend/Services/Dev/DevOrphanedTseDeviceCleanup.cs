using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Dev;

/// <summary>
/// Development-only purge of TSE devices whose cash-register FK was cleared
/// and that have no remaining signature, payment, or receipt link.
/// </summary>
public static class DevOrphanedTseDeviceCleanup
{
    public const string ConfirmPhrase = "DELETE-ORPHANED-TSE-DEVICES";
    public const int SampleSize = 10;
    private const int ChunkSize = 400;

    public static async Task<OrphanedTseDeviceCleanupPreview> PreviewAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var orphans = await SelectOrphansAsync(db, cancellationToken).ConfigureAwait(false);
        var samples = await CountHealthSamplesAsync(db, orphans.Select(row => row.Id).ToList(), cancellationToken)
            .ConfigureAwait(false);
        return new OrphanedTseDeviceCleanupPreview(
            orphans.Count,
            samples,
            orphans.Take(SampleSize).ToList());
    }

    public static async Task<OrphanedTseDeviceCleanupResult> DeleteAsync(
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

    private static async Task<OrphanedTseDeviceCleanupResult> DeleteCoreAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var orphans = await SelectOrphansAsync(db, cancellationToken).ConfigureAwait(false);
        if (orphans.Count == 0)
            return new OrphanedTseDeviceCleanupResult(0, 0);

        var ids = orphans.Select(row => row.Id).ToList();
        await ClearInternalPrimaryLinksAsync(db, ids, cancellationToken).ConfigureAwait(false);

        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var chunkIds = chunk.ToList();
            await DeleteQueryAsync(
                db,
                db.TseFailoverLogs.IgnoreQueryFilters().Where(row =>
                    chunkIds.Contains(row.PrimaryDeviceId)
                    && (row.BackupDeviceId == null || chunkIds.Contains(row.BackupDeviceId.Value))),
                cancellationToken).ConfigureAwait(false);
            await DeleteQueryAsync(
                db,
                db.TseHealingHistory.IgnoreQueryFilters().Where(row => chunkIds.Contains(row.DeviceId)),
                cancellationToken).ConfigureAwait(false);
        }

        var deletedSamples = await CountHealthSamplesAsync(db, ids, cancellationToken).ConfigureAwait(false);
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var chunkIds = chunk.ToList();
            await DeleteQueryAsync(
                db,
                db.TseDeviceHealthSamples.IgnoreQueryFilters().Where(row => chunkIds.Contains(row.DeviceId)),
                cancellationToken).ConfigureAwait(false);
        }

        var deletedDevices = 0;
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var chunkIds = chunk.ToList();
            deletedDevices += await DeleteQueryAsync(
                db,
                db.TseDevices.IgnoreQueryFilters().Where(row => chunkIds.Contains(row.Id)),
                cancellationToken).ConfigureAwait(false);
        }

        return new OrphanedTseDeviceCleanupResult(deletedDevices, deletedSamples);
    }

    private static async Task<List<OrphanedTseDeviceSample>> SelectOrphansAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var candidates = await db.TseDevices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(device => device.CashRegisterId == null)
            .Select(device => new Candidate(device.Id, device.SerialNumber, device.DeviceId, device.KassenId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (candidates.Count == 0)
            return [];

        var ids = candidates.Select(row => row.Id).ToList();
        var blocked = new HashSet<Guid>();

        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var chunkIds = chunk.ToList();
            var signed = await db.TseSignatures
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => row.TseDeviceId != null && chunkIds.Contains(row.TseDeviceId.Value))
                .Select(row => row.TseDeviceId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var id in signed)
                blocked.Add(id);
        }

        var kassenIds = candidates
            .Select(row => row.KassenId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        var fiscalRegisters = new HashSet<Guid>();
        foreach (var chunk in kassenIds.Chunk(ChunkSize))
        {
            var chunkIds = chunk.ToList();
            var paid = await db.PaymentDetails
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => chunkIds.Contains(row.CashRegisterId))
                .Select(row => row.CashRegisterId)
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var receipted = await db.Receipts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => chunkIds.Contains(row.CashRegisterId))
                .Select(row => row.CashRegisterId)
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var id in paid.Concat(receipted))
                fiscalRegisters.Add(id);
        }

        foreach (var candidate in candidates)
        {
            if (fiscalRegisters.Contains(candidate.KassenId))
                blocked.Add(candidate.Id);
        }

        var remaining = candidates.Where(row => !blocked.Contains(row.Id)).Select(row => row.Id).ToList();
        if (remaining.Count == 0)
            return [];

        foreach (var chunk in remaining.Chunk(ChunkSize))
        {
            var chunkIds = chunk.ToList();
            var servingActive = await db.TseDevices
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(device =>
                    device.PrimaryDeviceId != null
                    && chunkIds.Contains(device.PrimaryDeviceId.Value)
                    && !remaining.Contains(device.Id))
                .Select(device => device.PrimaryDeviceId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var id in servingActive)
                blocked.Add(id);

            var failoverOutside = await db.TseFailoverLogs
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(log =>
                    (chunkIds.Contains(log.PrimaryDeviceId)
                        && log.BackupDeviceId != null
                        && !remaining.Contains(log.BackupDeviceId.Value))
                    || (log.BackupDeviceId != null
                        && chunkIds.Contains(log.BackupDeviceId.Value)
                        && !remaining.Contains(log.PrimaryDeviceId)))
                .Select(log => new { log.PrimaryDeviceId, log.BackupDeviceId })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var log in failoverOutside)
            {
                if (remaining.Contains(log.PrimaryDeviceId))
                    blocked.Add(log.PrimaryDeviceId);
                if (log.BackupDeviceId != null && remaining.Contains(log.BackupDeviceId.Value))
                    blocked.Add(log.BackupDeviceId.Value);
            }
        }

        return candidates
            .Where(row => !blocked.Contains(row.Id))
            .Select(row => new OrphanedTseDeviceSample(row.Id, DisplayName(row)))
            .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Id)
            .ToList();
    }

    private static async Task ClearInternalPrimaryLinksAsync(
        AppDbContext db,
        IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken)
    {
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            var chunkIds = chunk.ToList();
            var rows = await db.TseDevices
                .IgnoreQueryFilters()
                .Where(device =>
                    chunkIds.Contains(device.Id)
                    && device.PrimaryDeviceId != null
                    && ids.Contains(device.PrimaryDeviceId.Value))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (rows.Count == 0)
                continue;

            foreach (var row in rows)
                row.PrimaryDeviceId = null;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<int> CountHealthSamplesAsync(
        AppDbContext db,
        IReadOnlyList<Guid> deviceIds,
        CancellationToken cancellationToken)
    {
        if (deviceIds.Count == 0)
            return 0;

        var total = 0;
        foreach (var chunk in deviceIds.Chunk(ChunkSize))
        {
            var chunkIds = chunk.ToList();
            total += await db.TseDeviceHealthSamples
                .IgnoreQueryFilters()
                .CountAsync(row => chunkIds.Contains(row.DeviceId), cancellationToken)
                .ConfigureAwait(false);
        }

        return total;
    }

    private static string DisplayName(Candidate candidate)
    {
        if (!string.IsNullOrWhiteSpace(candidate.SerialNumber))
            return candidate.SerialNumber;
        if (!string.IsNullOrWhiteSpace(candidate.ProviderDeviceId))
            return candidate.ProviderDeviceId;
        return candidate.Id.ToString();
    }

    private static async Task<int> DeleteQueryAsync<T>(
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

    private sealed record Candidate(Guid Id, string SerialNumber, string? ProviderDeviceId, Guid KassenId);
}

public sealed record OrphanedTseDeviceSample(Guid Id, string Name);

public sealed record OrphanedTseDeviceCleanupPreview(
    int OrphanedDevices,
    int OrphanedHealthSamples,
    IReadOnlyList<OrphanedTseDeviceSample> Sample);

public sealed record OrphanedTseDeviceCleanupResult(int DeletedDevices, int DeletedHealthSamples);

public sealed class OrphanedTseDeviceCleanupRequest
{
    public string? Confirmation { get; set; }
}
