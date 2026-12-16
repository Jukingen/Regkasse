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

        await DevUserShiftClosingCleanup.ClearForUsersAsync(db, deletableIds, cancellationToken)
            .ConfigureAwait(false);
        await DeleteCatalogBeforeProductsAsync(db, tenantIds, deletableIds, cancellationToken)
            .ConfigureAwait(false);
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

        await ExecuteDeleteOrRemoveAsync(
            db,
            db.UserTenantMemberships.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        if (deletableUsers.Count > 0)
        {
            db.Users.RemoveRange(deletableUsers);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        await DeleteTenantRestrictChildrenAsync(db, tenantIds, cancellationToken).ConfigureAwait(false);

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

    /// <summary>
    /// Product children with ON DELETE RESTRICT must go before <c>products</c>.
    /// <c>cart_items.ProductId</c> is required, so the row is deleted rather than nulled.
    /// Order: modifiers and split items, cart items, split sessions, carts, then the other
    /// product RESTRICT children. <c>cart_items.CartId</c> cascades from <c>carts</c>, so carts
    /// go after the items. <c>split_sessions.original_cart_id</c> is RESTRICT, so sessions go
    /// before carts.
    /// </summary>
    private static async Task DeleteCatalogBeforeProductsAsync(
        AppDbContext db,
        IReadOnlyList<Guid> tenantIds,
        IReadOnlyList<string> userIds,
        CancellationToken cancellationToken)
    {
        var productIds = await db.Products.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(row => tenantIds.Contains(row.TenantId))
            .Select(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (productIds.Count > 0)
        {
            var cartRows = await db.CartItems.IgnoreQueryFilters()
                .Where(row => productIds.Contains(row.ProductId))
                .Select(row => new { row.Id, row.CartId })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var cartItemIds = cartRows.Select(row => row.Id).ToList();
            var cartKeys = cartRows.Select(row => row.CartId).Distinct().ToList();
            await ExecuteDeleteOrRemoveAsync(
                db,
                db.CartItemModifiers.IgnoreQueryFilters().Where(row => cartItemIds.Contains(row.CartItemId)),
                cancellationToken).ConfigureAwait(false);
            await ExecuteDeleteOrRemoveAsync(
                db,
                db.SplitItems.IgnoreQueryFilters().Where(row => productIds.Contains(row.ProductId)),
                cancellationToken).ConfigureAwait(false);
            await ExecuteDeleteOrRemoveAsync(
                db,
                db.CartItems.IgnoreQueryFilters().Where(row => productIds.Contains(row.ProductId)),
                cancellationToken).ConfigureAwait(false);
            await DevUserCartCleanup.ClearSplitSessionsForUsersAsync(db, userIds, cancellationToken)
                .ConfigureAwait(false);
            await DeleteCartsByOperationalKeyAsync(db, cartKeys, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await DevUserCartCleanup.ClearSplitSessionsForUsersAsync(db, userIds, cancellationToken)
                .ConfigureAwait(false);
        }

        await DevUserCartCleanup.DeleteCartsForUsersAsync(db, userIds, cancellationToken)
            .ConfigureAwait(false);

        await ExecuteDeleteOrRemoveAsync(
            db,
            db.ProductPriceHistories.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TaxHistories.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.OnlineOrderProductMappings.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.RoomMinibarItems.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.ProductImeis.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.ProductVariants.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);

        var selfLinked = await db.Products.IgnoreQueryFilters()
            .Where(row => tenantIds.Contains(row.TenantId) && row.OriginalProductId != null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var product in selfLinked)
            product.OriginalProductId = null;
        if (selfLinked.Count > 0)
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task DeleteCartsByOperationalKeyAsync(
        AppDbContext db,
        IReadOnlyList<string> cartKeys,
        CancellationToken cancellationToken)
    {
        if (cartKeys.Count == 0)
            return;

        var carts = await db.Carts.IgnoreQueryFilters()
            .Where(row => cartKeys.Contains(row.CartId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (carts.Count == 0)
            return;

        var cartIds = carts.Select(row => row.Id).ToList();
        var sessions = await db.SplitSessions.IgnoreQueryFilters()
            .Where(row => cartIds.Contains(row.OriginalCartId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (sessions.Count > 0)
        {
            var sessionIds = sessions.Select(row => row.Id).ToList();
            var items = await db.SplitItems.IgnoreQueryFilters()
                .Where(row => sessionIds.Contains(row.SplitSessionId))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (items.Count > 0)
                db.SplitItems.RemoveRange(items);
            db.SplitSessions.RemoveRange(sessions);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        db.Carts.RemoveRange(carts);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Rows with ON DELETE RESTRICT on <c>tenants</c> must go before the tenant row.
    /// <c>tenant_settings</c> and <c>tenant_vertical_overrides</c> are CASCADE; they are
    /// removed here as well so a later restrict change cannot block the tenant delete.
    /// </summary>
    private static async Task DeleteTenantRestrictChildrenAsync(
        AppDbContext db,
        IReadOnlyList<Guid> tenantIds,
        CancellationToken cancellationToken)
    {
        var orderIds = await db.OnlineOrders.IgnoreQueryFilters()
            .Where(row => tenantIds.Contains(row.TenantId))
            .Select(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var orderItemIds = orderIds.Count == 0
            ? []
            : await db.OnlineOrderItems.IgnoreQueryFilters()
                .Where(row => orderIds.Contains(row.OnlineOrderId))
                .Select(row => row.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.OnlineOrderItemModifiers.IgnoreQueryFilters().Where(row => orderItemIds.Contains(row.OnlineOrderItemId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.OnlineOrderStatusChanges.IgnoreQueryFilters().Where(row => orderIds.Contains(row.OnlineOrderId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.OnlineOrderItems.IgnoreQueryFilters().Where(row => orderIds.Contains(row.OnlineOrderId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.OnlineOrders.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.OnlineOrderIntegrationLocations.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.OnlineOrderIntegrationOAuthTokens.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.OnlineOrderIntegrationTenantCredentials.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.OnlineOrderIntegrations.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);

        var folioIds = await db.GuestFolios.IgnoreQueryFilters()
            .Where(row => tenantIds.Contains(row.TenantId))
            .Select(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.GuestFolioItems.IgnoreQueryFilters().Where(row => folioIds.Contains(row.FolioId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.GuestFolios.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);

        var eventIds = await db.TicketEvents.IgnoreQueryFilters()
            .Where(row => tenantIds.Contains(row.TenantId))
            .Select(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TicketSeats.IgnoreQueryFilters().Where(row => eventIds.Contains(row.EventId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TicketEventCategoryPrices.IgnoreQueryFilters().Where(row => eventIds.Contains(row.EventId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TicketRedemptions.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TicketPriceCategories.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TicketEvents.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);

        await ExecuteDeleteOrRemoveAsync(
            db,
            db.VoucherLedgerEntries.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.Vouchers.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.Appointments.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.HairSalonCampaigns.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.Rooms.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.PosTables.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.UserTableLayouts.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.Customers.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.Suppliers.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.ProductModifierGroups.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.ProductRecipeLines.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.ProductPriceVersions.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.CashierFavorites.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TaxGroups.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.LocalizationSettings.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.CompanySettings.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.AuthSessions.IgnoreQueryFilters().Where(row => row.TenantId != null && tenantIds.Contains(row.TenantId.Value)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.BackupRuns.IgnoreQueryFilters().Where(row => row.TenantId != null && tenantIds.Contains(row.TenantId.Value)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.GracePeriodPendings.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.LicenseReminders.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.OperationLogs.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.PeppolParticipants.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.SubscriptionInvoices.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.Subscriptions.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TenantFiskalyCredentials.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.FinanzOnlineSubmissions.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TenantSettings.IgnoreQueryFilters().Where(row => row.TenantId != null && tenantIds.Contains(row.TenantId.Value)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TenantVerticalOverrides.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TenantLimits.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TenantDomains.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
        await ExecuteDeleteOrRemoveAsync(
            db,
            db.TenantCustomizations.IgnoreQueryFilters().Where(row => tenantIds.Contains(row.TenantId)),
            cancellationToken).ConfigureAwait(false);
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
