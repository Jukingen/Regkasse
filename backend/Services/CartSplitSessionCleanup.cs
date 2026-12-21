using KasseAPI_Final.Data;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services;

/// <summary>
/// Removes bill-split rows before a cart delete.
/// <c>split_sessions.original_cart_id</c> is required and ON DELETE RESTRICT,
/// so deleting a cart while a session still points at it fails.
/// Tenant query filters stay on; callers must already be in the ambient tenant.
/// </summary>
internal static class CartSplitSessionCleanup
{
    public static async Task RemoveSessionsForCartsAsync(
        AppDbContext context,
        IReadOnlyCollection<Guid> cartRowIds,
        CancellationToken cancellationToken = default)
    {
        if (cartRowIds.Count == 0)
            return;

        var ids = cartRowIds as IList<Guid> ?? cartRowIds.ToList();
        var sessions = await context.SplitSessions
            .Where(session => ids.Contains(session.OriginalCartId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (sessions.Count == 0)
            return;

        var sessionIds = sessions.Select(session => session.Id).ToList();
        var items = await context.SplitItems
            .Where(item => sessionIds.Contains(item.SplitSessionId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (items.Count > 0)
            context.SplitItems.RemoveRange(items);

        context.SplitSessions.RemoveRange(sessions);
    }
}
