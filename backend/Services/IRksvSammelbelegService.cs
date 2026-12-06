using KasseAPI_Final.DTOs;

namespace KasseAPI_Final.Services;

public interface IRksvSammelbelegService
{
    Task<IReadOnlyList<SammelbelegPreviewDto>> ListForRegisterAsync(
        Guid cashRegisterId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Signs one Sammelbeleg for the episode and register. Idempotent when that pair already has one.
    /// Returns <see cref="CreateSammelbelegResponse.Created"/> false when there are no uncovered outage receipts.
    /// </summary>
    Task<CreateSammelbelegResponse> CreateAsync(
        Guid episodeId,
        Guid cashRegisterId,
        string actorUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Signs a Sammelbeleg for each active Ausfall that Wiederinbetriebnahme is about to close.
    /// </summary>
    Task CreateForRecoveryAsync(
        Guid tenantId,
        Guid? cashRegisterId,
        Guid? relatedAusfallEpisodeId,
        string actorUserId,
        CancellationToken cancellationToken = default);
}
