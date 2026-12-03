using KasseAPI_Final.Models.Backup;

namespace KasseAPI_Final.Services.Backup;

public interface IBackupManualTriggerService
{
    /// <summary>Enqueues a backup run. Does not execute backup work on the caller thread.</summary>
    /// <param name="strategy">
    /// When null, resolved from tenant scope (tenant present → Tenant, else System).
    /// </param>
    /// <param name="deploymentWide">
    /// When true, forces System strategy and <c>tenant_id</c> null (Super Admin system backup),
    /// ignoring ambient tenant for the run row.
    /// </param>
    /// <param name="incrementalSinceUtc">
    /// When set (Tenant strategy only), marks the run as an incremental package watermark for the worker exporter.
    /// </param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <param name="requestedByUserId">User who requested the operation. Null when the caller is not a user.</param>
    /// <param name="requestedByRole">Role of the caller that requested the operation.</param>
    /// <param name="idempotencyKey">Caller idempotency key. Null when the request is not idempotent.</param>
    /// <param name="correlationId">Correlation id for logs and audit. Null when the caller does not supply one.</param>
    /// <param name="requestedFromIp">Caller IP address. Null when it is not available.</param>
    Task<BackupManualTriggerOutcome> RequestManualBackupAsync(
        string? requestedByUserId,
        string requestedByRole,
        string? idempotencyKey,
        string? correlationId,
        BackupStrategyKind? strategy = null,
        bool deploymentWide = false,
        CancellationToken cancellationToken = default,
        DateTime? incrementalSinceUtc = null,
        string? requestedFromIp = null);
}
