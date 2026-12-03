namespace KasseAPI_Final.Services.RestoreVerification;

public interface IRestoreVerificationManualTriggerService
{
/// <summary>
/// Manuel restore drill sıraya koyar veya mevcut satırı döndürür.
/// Sıra: (1) dolu idempotency anahtarı ile eşleşen satır (her durum), (2) herhangi bir Queued/Running satırı,
/// (3) yeni Queued satırı. PostgreSQL’de <c>idempotency_key</c> için kısmi benzersiz indeks yarışını yakalar.
/// </summary>
/// <param name="idempotencyKey">İsteğe bağlı; trim, en fazla 200 karakter; aynı değer aynı satırı döndürür (terminal dahil).</param>
/// <param name="sourceBackupRunId">
/// Optional pin to a succeeded backup run (LogicalDump). Null = orchestrator picks latest eligible dump.
/// </param>
/// <param name="cancellationToken">Token to cancel the operation.</param>
/// <param name="requestedByUserId">User who requested the operation. Null when the caller is not a user.</param>
/// <param name="correlationId">Correlation id for logs and audit. Null when the caller does not supply one.</param>
Task<RestoreVerificationManualTriggerResult> EnqueueManualAsync(
    string? requestedByUserId,
    string? correlationId,
    string? idempotencyKey,
    Guid? sourceBackupRunId = null,
    CancellationToken cancellationToken = default);
}
