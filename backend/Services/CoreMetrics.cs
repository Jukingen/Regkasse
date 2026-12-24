using Prometheus;

namespace KasseAPI_Final.Services;

/// <summary>
/// Core fiscal/replay metrics for Grafana dashboards. Exposed via Prometheus /metrics endpoint.
/// </summary>
public interface ICoreMetrics
{
    void RecordReplayTotal(int count = 1);
    void RecordReplayFailed(int count = 1);
    void RecordReplayDuplicate(int count = 1);
    void RecordAdvisoryLockWaitSeconds(double seconds);
    void RecordPayloadHashMismatch(int count = 1);
    /// <summary>Replay resolved an offline intent via structural fallback (hash path did not match).</summary>
    void RecordStructuralFallbackResolved(int count = 1);
    /// <summary>Structural fallback found multiple matches; resolved was skipped (ambiguous).</summary>
    void RecordStructuralFallbackAmbiguous(int count = 1);
    /// <summary>Payload hash repair job: rows skipped due to conflict (report only).</summary>
    void RecordPayloadHashRepairConflict(int count = 1);
    /// <summary>Set completion percent (0..100) from last payload_hash analyze/repair cycle.</summary>
    void SetPayloadHashCompletionPercent(double percent);
    void RecordFinanzOnlineSubmit(int count = 1);
    void RecordFinanzOnlineFailed(FinanzOnlineFailureKind kind, int count = 1);
    /// <summary>
    /// Historical counter for removed <c>/api/Payment|/api/Cart|/api/Product</c> aliases (always zero after 2026-08-13).
    /// Kept so existing Grafana dashboards do not break.
    /// </summary>
    void RecordLegacyRouteHit(string legacyFamily, string routePattern, string httpMethod, int count = 1);
}

/// <summary>
/// Prometheus-backed implementation of core metrics. Safe for concurrent use.
/// </summary>
public sealed class CoreMetrics : ICoreMetrics
{
    private readonly Counter _replayTotal;
    private readonly Counter _replayFailedTotal;
    private readonly Counter _replayDuplicateTotal;
    private readonly Histogram _advisoryLockWaitSeconds;
    private readonly Counter _payloadHashMismatchTotal;
    private readonly Counter _structuralFallbackResolvedTotal;
    private readonly Counter _structuralFallbackAmbiguousTotal;
    private readonly Counter _payloadHashRepairConflictTotal;
    private readonly Gauge _payloadHashCompletionPercent;
    private readonly Counter _finanzonlineSubmitTotal;
    private readonly Counter _finanzonlineSubmitFailedTotal;
    private readonly Counter _legacyRouteHitsTotal;

    /// <summary>
    /// 71061 TenantQueryParamIgnoredInProduction. No labels: the slug is untrusted input.
    /// Incremented once per ignored <c>?tenant=</c> outside Development.
    /// </summary>
    public static readonly Counter TenantQueryParamProductionTotal = global::Prometheus.Metrics.CreateCounter(
        "tenant_query_param_production_total",
        "Number of ?tenant= query parameters ignored by production tenant resolution.");

    public static readonly Counter TenantHostMismatchTotal = global::Prometheus.Metrics.CreateCounter(
        "tenant_host_mismatch_total",
        "HTTP 403 responses returned by TenantContextMiddleware.RejectJwtHostMismatchAsync (JWT tenant_id does not match host tenant).");

    /// <summary>
    /// Payment id lookup hidden as HTTP 404 because the row belongs to another tenant.
    /// No labels: tenant id, slug, and payment payload must not become series or log fields.
    /// </summary>
    public static readonly Counter TenantIsolation404Total = global::Prometheus.Metrics.CreateCounter(
        "tenant_isolation_404_total",
        "Payment lookups returned as HTTP 404 because the row belongs to another tenant.");

    /// <summary>
    /// Tenant-scoped resource lookup hidden as HTTP 404 because the row belongs to another tenant.
    /// No labels: tenant id, resource type, and payload must not become series.
    /// Payment lookups keep <see cref="TenantIsolation404Total"/>.
    /// </summary>
    public static readonly Counter TenantIsolation404ResourceTotal = global::Prometheus.Metrics.CreateCounter(
        "tenant_isolation_404_resource_total",
        "Tenant-scoped resource lookups returned as HTTP 404 because the row belongs to another tenant.");

    /// <summary>
    /// POS PIN verification failures (audit <c>POS_PIN_FAILED</c>). No labels: PIN, user id, and tenant id must not become series.
    /// </summary>
    public static readonly Counter PosPinFailedTotal = global::Prometheus.Metrics.CreateCounter(
        "pos_pin_failed_total",
        "POS PIN verification failures recorded as POS_PIN_FAILED.");

    /// <summary>
    /// Failed logins (audit <c>LOGIN_FAILED</c> / <c>USER_LOGIN_FAILED</c>). No labels: login identifiers must not become series.
    /// </summary>
    public static readonly Counter LoginFailedTotal = global::Prometheus.Metrics.CreateCounter(
        "login_failed_total",
        "Failed login attempts recorded as LOGIN_FAILED.");

    /// <summary>
    /// Refresh-token reuse detections (audit <c>REFRESH_TOKEN_REUSE_DETECTED</c>). No labels: tokens and session ids must not become series.
    /// </summary>
    public static readonly Counter RefreshTokenReuseDetectedTotal = global::Prometheus.Metrics.CreateCounter(
        "refresh_token_reuse_detected_total",
        "Refresh-token reuse detections recorded as REFRESH_TOKEN_REUSE_DETECTED.");

    public static readonly Gauge FinanzOnlineOutboxPending = global::Prometheus.Metrics.CreateGauge(
        "finanzonline_outbox_pending",
        "Number of FinanzOnline outbox messages in pending state.");

    public static readonly Gauge NtpClockOffsetSeconds = global::Prometheus.Metrics.CreateGauge(
        "ntp_clock_offset_seconds",
        "Last measured NTP clock offset in seconds (absolute value).");

    public static readonly Gauge TseBreakGlassActive = global::Prometheus.Metrics.CreateGauge(
        "tse_break_glass_active",
        "1 when Tse:AllowUnsafeFiscalModesInProduction=true and Tse:BreakGlassAcknowledgedBy is set; 0 otherwise.");

    public CoreMetrics()
    {
        _replayTotal = global::Prometheus.Metrics.CreateCounter(
            "replay_total",
            "Total number of offline replay items attempted (per item).");

        _replayFailedTotal = global::Prometheus.Metrics.CreateCounter(
            "replay_failed_total",
            "Total number of offline replay items that ended in failed state.");

        _replayDuplicateTotal = global::Prometheus.Metrics.CreateCounter(
            "replay_duplicate_total",
            "Total number of offline replay items that were already synced (idempotent duplicate).");

        _advisoryLockWaitSeconds = global::Prometheus.Metrics.CreateHistogram(
            "advisory_lock_wait_seconds",
            "Time spent waiting to acquire offline replay advisory lock (seconds).",
            new HistogramConfiguration
            {
                Buckets = Histogram.ExponentialBuckets(0.001, 2, 14) // 1ms to ~8s
            });

        _payloadHashMismatchTotal = global::Prometheus.Metrics.CreateCounter(
            "payload_hash_mismatch_total",
            "Total number of payload_hash mismatches detected and aligned (lazy repair on replay or maintenance).");

        _structuralFallbackResolvedTotal = global::Prometheus.Metrics.CreateCounter(
            "structural_fallback_resolved_total",
            "Number of offline replay items resolved via structural payload match (hash path did not match).");
        _structuralFallbackAmbiguousTotal = global::Prometheus.Metrics.CreateCounter(
            "structural_fallback_ambiguous_total",
            "Number of times structural fallback found multiple matches and skipped resolution.");

        _payloadHashRepairConflictTotal = global::Prometheus.Metrics.CreateCounter(
            "payload_hash_repair_conflicts_total",
            "Number of rows skipped during repair due to (CashRegisterId, canonicalHash) conflict (report only).");
        _payloadHashCompletionPercent = global::Prometheus.Metrics.CreateGauge(
            "payload_hash_completion_percent",
            "Percentage of offline_transactions with aligned payload_hash (0-100). From last repair/analyze cycle.");

        _finanzonlineSubmitTotal = global::Prometheus.Metrics.CreateCounter(
            "finanzonline_submit_total",
            "Total number of FinanzOnline submission attempts.");

        _finanzonlineSubmitFailedTotal = global::Prometheus.Metrics.CreateCounter(
            "finanzonline_submit_failed_total",
            "Total number of FinanzOnline submission failures.",
            new CounterConfiguration { LabelNames = ["failure_kind"] });

        _legacyRouteHitsTotal = global::Prometheus.Metrics.CreateCounter(
            "legacy_route_hits_total",
            "Removed alias hits (/api/Payment, /api/Cart, /api/Product). Expected zero after 2026-08-13 hard-remove.",
            new CounterConfiguration { LabelNames = ["legacy_family", "route_pattern", "http_method"] });
    }

    public void RecordReplayTotal(int count = 1)
    {
        if (count > 0)
            _replayTotal.Inc(count);
    }

    public void RecordReplayFailed(int count = 1)
    {
        if (count > 0)
            _replayFailedTotal.Inc(count);
    }

    public void RecordReplayDuplicate(int count = 1)
    {
        if (count > 0)
            _replayDuplicateTotal.Inc(count);
    }

    public void RecordAdvisoryLockWaitSeconds(double seconds)
    {
        if (seconds >= 0)
            _advisoryLockWaitSeconds.Observe(seconds);
    }

    public void RecordPayloadHashMismatch(int count = 1)
    {
        if (count > 0)
            _payloadHashMismatchTotal.Inc(count);
    }

    public void RecordStructuralFallbackResolved(int count = 1)
    {
        if (count > 0)
            _structuralFallbackResolvedTotal.Inc(count);
    }

    public void RecordStructuralFallbackAmbiguous(int count = 1)
    {
        if (count > 0)
            _structuralFallbackAmbiguousTotal.Inc(count);
    }

    public void RecordPayloadHashRepairConflict(int count = 1)
    {
        if (count > 0)
            _payloadHashRepairConflictTotal.Inc(count);
    }

    public void SetPayloadHashCompletionPercent(double percent)
    {
        var value = Math.Clamp(percent, 0, 100);
        _payloadHashCompletionPercent.Set(value);
    }

    public void RecordFinanzOnlineSubmit(int count = 1)
    {
        if (count > 0)
            _finanzonlineSubmitTotal.Inc(count);
    }

    public void RecordFinanzOnlineFailed(FinanzOnlineFailureKind kind, int count = 1)
    {
        if (count <= 0)
            return;
        var label = kind switch
        {
            FinanzOnlineFailureKind.Transient => "transient",
            FinanzOnlineFailureKind.Permanent => "permanent",
            _ => "unknown"
        };
        _finanzonlineSubmitFailedTotal.WithLabels(label).Inc(count);
    }

    public void RecordLegacyRouteHit(string legacyFamily, string routePattern, string httpMethod, int count = 1)
    {
        if (count <= 0)
            return;
        var family = string.IsNullOrWhiteSpace(legacyFamily) ? "unknown" : legacyFamily.Trim().ToLowerInvariant();
        var pattern = string.IsNullOrWhiteSpace(routePattern) ? "unknown" : routePattern;
        var method = string.IsNullOrWhiteSpace(httpMethod) ? "unknown" : httpMethod.ToUpperInvariant();
        _legacyRouteHitsTotal.WithLabels(family, pattern, method).Inc(count);
    }
}
