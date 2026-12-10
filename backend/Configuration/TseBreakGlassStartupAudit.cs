using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Constants;
using KasseAPI_Final.Services;

namespace KasseAPI_Final.Configuration;

/// <summary>
/// Writes one audit row when a Production/Staging host starts with the TSE unsafe-mode
/// escape hatch and a named operator acknowledgment. The options validator stays free of database I/O.
/// </summary>
public static class TseBreakGlassStartupAudit
{
    public const string AllowUnsafeKey = "Tse:AllowUnsafeFiscalModesInProduction";
    public const string AcknowledgedByKey = "Tse:BreakGlassAcknowledgedBy";

    public const string MissingAcknowledgmentMessage =
        "Tse:AllowUnsafeFiscalModesInProduction is true but Tse:BreakGlassAcknowledgedBy is empty. " +
        "Set Tse:BreakGlassAcknowledgedBy to the operator's email or identifier to acknowledge the break-glass override. " +
        "This is audited at startup.";

    /// <summary>
    /// Inserts the break-glass audit row when both config flags are set.
    /// A failed save is logged and rethrown so startup does not continue without the row.
    /// </summary>
    public static async Task WriteAsync(
        AppDbContext db,
        ILogger logger,
        IConfiguration configuration,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(configuration);

        var allowUnsafe = configuration[AllowUnsafeKey];
        if (!string.Equals(allowUnsafe?.Trim(), "true", StringComparison.OrdinalIgnoreCase))
            return;

        var acknowledgedBy = configuration[AcknowledgedByKey];
        if (string.IsNullOrWhiteSpace(acknowledgedBy))
            return;

        var actor = acknowledgedBy.Trim();
        if (actor.Length > 450)
            actor = actor[..450];

        var enabledAtUtc = DateTime.UtcNow;
        var row = new AuditLog
        {
            TenantId = SystemTenantIds.Platform,
            SessionId = Guid.NewGuid().ToString("N"),
            UserId = actor,
            UserRole = "system",
            Action = nameof(AuditEventType.TseBreakGlassActivated),
            EntityType = "TseOptions",
            ActionType = AuditEventType.TseBreakGlassActivated,
            Metadata = JsonSerializer.Serialize(new
            {
                acknowledgedBy = actor,
                enabledAtUtc,
            }),
            Status = AuditLogStatus.Warning,
            Timestamp = enabledAtUtc,
            Description = "TSE unsafe production mode started with a named break-glass acknowledgment.",
            IsActive = true,
            CreatedAt = enabledAtUtc,
            CreatedBy = actor,
        };

        db.AuditLogs.Add(row);
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogCritical(
                ex,
                "TSE break-glass audit row could not be saved. Startup is aborted. AcknowledgedBy={AcknowledgedBy}",
                actor);
            throw;
        }
    }

    /// <summary>
    /// True when both break-glass config flags are set. Does not write an audit row.
    /// </summary>
    internal static bool IsActive(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var allowUnsafe = configuration[AllowUnsafeKey];
        if (!string.Equals(allowUnsafe?.Trim(), "true", StringComparison.OrdinalIgnoreCase))
            return false;
        return !string.IsNullOrWhiteSpace(configuration[AcknowledgedByKey]);
    }

    /// <summary>
    /// Sets <c>tse_break_glass_active</c> to 1 only when both flags are set, otherwise 0.
    /// </summary>
    internal static void PublishGauge(IConfiguration configuration)
    {
        CoreMetrics.TseBreakGlassActive.Set(IsActive(configuration) ? 1 : 0);
    }
}
