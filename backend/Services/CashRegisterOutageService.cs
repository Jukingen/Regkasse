using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.Tse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KasseAPI_Final.Services;

public interface ICashRegisterOutageService
{
    /// <summary>
    /// Active receipt outage for this register. Opens one when TSE health has been Offline
    /// for <see cref="AusfallOptions.AusfallGraceMinutes"/>.
    /// </summary>
    Task<CashRegisterOutageStatusDto> GetStatusAsync(
        Guid tenantId,
        Guid cashRegisterId,
        CancellationToken cancellationToken = default);

    Task<bool> IsActiveAsync(
        Guid tenantId,
        Guid cashRegisterId,
        CancellationToken cancellationToken = default);
}

public sealed class CashRegisterOutageService : ICashRegisterOutageService
{
    public const string HealthActor = "tse-health";

    private readonly AppDbContext _db;
    private readonly ITseHealthMonitor _health;
    private readonly IOptionsMonitor<AusfallOptions> _ausfallOptions;
    private readonly ILogger<CashRegisterOutageService> _logger;

    public CashRegisterOutageService(
        AppDbContext db,
        ITseHealthMonitor health,
        IOptionsMonitor<AusfallOptions> ausfallOptions,
        ILogger<CashRegisterOutageService> logger)
    {
        _db = db;
        _health = health;
        _ausfallOptions = ausfallOptions;
        _logger = logger;
    }

    public async Task<CashRegisterOutageStatusDto> GetStatusAsync(
        Guid tenantId,
        Guid cashRegisterId,
        CancellationToken cancellationToken = default)
    {
        await TryOpenFromHealthGraceAsync(tenantId, cashRegisterId, cancellationToken).ConfigureAwait(false);
        var episode = await FindActiveAsync(tenantId, cashRegisterId, cancellationToken).ConfigureAwait(false);
        return new CashRegisterOutageStatusDto
        {
            Active = episode != null,
            EpisodeId = episode?.Id,
            BeginnUtc = episode?.BeginnUtc,
            CashRegisterId = cashRegisterId,
        };
    }

    public async Task<bool> IsActiveAsync(
        Guid tenantId,
        Guid cashRegisterId,
        CancellationToken cancellationToken = default)
    {
        var status = await GetStatusAsync(tenantId, cashRegisterId, cancellationToken).ConfigureAwait(false);
        return status.Active;
    }

    private async Task TryOpenFromHealthGraceAsync(
        Guid tenantId,
        Guid cashRegisterId,
        CancellationToken cancellationToken)
    {
        if (!OfflineLongEnough())
            return;

        if (await FindActiveAsync(tenantId, cashRegisterId, cancellationToken).ConfigureAwait(false) != null)
            return;

        var now = DateTimeOffset.UtcNow;
        var episode = new RksvAusfallEpisode
        {
            TenantId = tenantId,
            EpisodeType = RksvAusfallEpisodeTypes.Scu,
            OperationKind = RksvAusfallOperationKinds.Ausfall,
            Begruendung = RksvAusfallBegruendungCodes.NetworkOutage,
            BeginnUtc = now,
            Status = RksvAusfallEpisodeStatuses.Suggested,
            CashRegisterId = cashRegisterId,
            IsActiveOutage = true,
            CreatedBy = HealthActor,
            OperatorNote = "Receipt outage opened after TSE health stayed Offline past AusfallGraceMinutes.",
            CreatedAtUtc = now,
        };
        _db.RksvAusfallEpisodes.Add(episode);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogWarning(
            "RKSV receipt outage opened from TSE health. TenantId={TenantId} CashRegisterId={CashRegisterId} EpisodeId={EpisodeId}",
            tenantId,
            cashRegisterId,
            episode.Id);
    }

    private bool OfflineLongEnough()
    {
        var snap = _health.Snapshot;
        if (snap.Status != TseOperationalHealth.Offline)
            return false;

        var since = snap.LastSuccessfulPingUtc ?? snap.LastCheckUtc;
        if (since is null)
            return false;

        var graceMinutes = Math.Max(1, _ausfallOptions.CurrentValue.AusfallGraceMinutes);
        return DateTime.UtcNow - since.Value >= TimeSpan.FromMinutes(graceMinutes);
    }

    private Task<RksvAusfallEpisode?> FindActiveAsync(
        Guid tenantId,
        Guid cashRegisterId,
        CancellationToken cancellationToken) =>
        CashRegisterOutageQueries.ActiveForRegister(_db.RksvAusfallEpisodes, tenantId, cashRegisterId)
            .OrderByDescending(e => e.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
}

public static class CashRegisterOutageQueries
{
    public static IQueryable<RksvAusfallEpisode> ActiveForRegister(
        IQueryable<RksvAusfallEpisode> episodes,
        Guid tenantId,
        Guid cashRegisterId) =>
        episodes.Where(e =>
            e.TenantId == tenantId
            && e.IsActiveOutage
            && e.OperationKind == RksvAusfallOperationKinds.Ausfall
            && (e.CashRegisterId == cashRegisterId
                || (e.CashRegisterId == null && e.EpisodeType == RksvAusfallEpisodeTypes.Scu)));

    public static Task<bool> IsActiveForRegisterAsync(
        AppDbContext db,
        Guid tenantId,
        Guid cashRegisterId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || cashRegisterId == Guid.Empty)
            return Task.FromResult(false);

        return ActiveForRegister(db.RksvAusfallEpisodes, tenantId, cashRegisterId)
            .AnyAsync(cancellationToken);
    }
}
