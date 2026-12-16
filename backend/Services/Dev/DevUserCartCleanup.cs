using KasseAPI_Final.Data;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Dev;

/// <summary>
/// Removes bill-split rows before carts. <c>split_sessions.original_cart_id</c> is required and
/// ON DELETE RESTRICT, so a user delete that cascades to <c>carts</c> fails while a session remains.
/// </summary>
internal static class DevUserCartCleanup
{
    public static async Task ClearSplitSessionsForUsersAsync(
        AppDbContext db,
        IReadOnlyList<string> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
            return;

        var ids = userIds.ToList();
        var cartIds = await db.Carts
            .IgnoreQueryFilters()
            .Where(cart => ids.Contains(cart.UserId))
            .Select(cart => cart.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var sessions = await db.SplitSessions
            .IgnoreQueryFilters()
            .Where(session => ids.Contains(session.CashierId) || cartIds.Contains(session.OriginalCartId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (sessions.Count == 0)
            return;

        var sessionIds = sessions.Select(session => session.Id).ToList();
        var items = await db.SplitItems
            .IgnoreQueryFilters()
            .Where(item => sessionIds.Contains(item.SplitSessionId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (items.Count > 0)
            db.SplitItems.RemoveRange(items);

        db.SplitSessions.RemoveRange(sessions);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public static async Task DeleteCartsForUsersAsync(
        AppDbContext db,
        IReadOnlyList<string> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
            return;

        var ids = userIds.ToList();
        var carts = await db.Carts
            .IgnoreQueryFilters()
            .Where(cart => ids.Contains(cart.UserId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (carts.Count == 0)
            return;

        db.Carts.RemoveRange(carts);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
