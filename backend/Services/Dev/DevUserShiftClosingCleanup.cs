using KasseAPI_Final.Data;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Dev;

/// <summary>
/// Clears cashier-shift links before daily closings so a user delete does not hit
/// <c>FK_cashier_shifts_DailyClosings_daily_closing_id</c> (ON DELETE RESTRICT).
/// </summary>
internal static class DevUserShiftClosingCleanup
{
    public static async Task ClearForUsersAsync(
        AppDbContext db,
        IReadOnlyList<string> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
            return;

        var closingIds = await db.DailyClosings
            .IgnoreQueryFilters()
            .Where(closing => userIds.Contains(closing.UserId))
            .Select(closing => closing.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var shifts = await db.CashierShifts
            .IgnoreQueryFilters()
            .Where(shift =>
                userIds.Contains(shift.CashierId)
                || (shift.DailyClosingId != null && closingIds.Contains(shift.DailyClosingId.Value)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var changed = false;
        foreach (var shift in shifts)
        {
            if (shift.DailyClosingId == null)
                continue;
            shift.DailyClosingId = null;
            changed = true;
        }

        if (changed)
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var ownShifts = shifts.Where(shift => userIds.Contains(shift.CashierId)).ToList();
        if (ownShifts.Count > 0)
        {
            db.CashierShifts.RemoveRange(ownShifts);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (closingIds.Count == 0)
            return;

        var closings = await db.DailyClosings
            .IgnoreQueryFilters()
            .Where(closing => closingIds.Contains(closing.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (closings.Count == 0)
            return;

        db.DailyClosings.RemoveRange(closings);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
