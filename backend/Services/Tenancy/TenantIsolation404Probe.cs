using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Tenancy;

/// <summary>
/// Existence-only probe for cross-tenant resource misses. Does not return foreign rows.
/// </summary>
public interface ITenantIsolation404Probe
{
    /// <summary>
    /// Increments <see cref="CoreMetrics.TenantIsolation404ResourceTotal"/> when <paramref name="id"/>
    /// exists on another tenant. Probe failures must not change the caller's 404.
    /// </summary>
    Task RecordIfForeignByIdAsync<TEntity>(Guid id, CancellationToken cancellationToken = default)
        where TEntity : class, IEntity, ITenantEntity;

    /// <summary>
    /// Same as <see cref="RecordIfForeignByIdAsync{TEntity}"/> for receipts keyed by <c>ReceiptId</c> or <c>PaymentId</c>.
    /// </summary>
    Task RecordIfForeignReceiptAsync(Guid receiptOrPaymentId, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class TenantIsolation404Probe : ITenantIsolation404Probe
{
    private readonly AppDbContext _db;
    private readonly ICurrentTenantAccessor _tenantAccessor;
    private readonly ILogger<TenantIsolation404Probe> _logger;

    public TenantIsolation404Probe(
        AppDbContext db,
        ICurrentTenantAccessor tenantAccessor,
        ILogger<TenantIsolation404Probe> logger)
    {
        _db = db;
        _tenantAccessor = tenantAccessor;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task RecordIfForeignByIdAsync<TEntity>(Guid id, CancellationToken cancellationToken = default)
        where TEntity : class, IEntity, ITenantEntity
    {
        var tenantId = _tenantAccessor.TenantId;
        if (tenantId is null || tenantId == Guid.Empty)
            return;

        try
        {
            // Existence check only. IgnoreQueryFilters matches the payment isolation probe; the foreign row is never returned.
            var foreign = await _db.Set<TEntity>().IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(e => e.Id == id && e.TenantId != tenantId.Value, cancellationToken)
                .ConfigureAwait(false);
            if (foreign)
                CoreMetrics.TenantIsolation404ResourceTotal.Inc();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cross-tenant resource probe failed");
        }
    }

    /// <inheritdoc />
    public async Task RecordIfForeignReceiptAsync(Guid receiptOrPaymentId, CancellationToken cancellationToken = default)
    {
        var tenantId = _tenantAccessor.TenantId;
        if (tenantId is null || tenantId == Guid.Empty)
            return;

        try
        {
            var foreign = await _db.Receipts.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(
                    r => (r.ReceiptId == receiptOrPaymentId || r.PaymentId == receiptOrPaymentId)
                        && r.TenantId != tenantId.Value,
                    cancellationToken)
                .ConfigureAwait(false);
            if (foreign)
                CoreMetrics.TenantIsolation404ResourceTotal.Inc();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cross-tenant receipt probe failed");
        }
    }
}
