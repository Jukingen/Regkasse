using KasseAPI_Final.Services;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Data.Seed;

/// <summary>
/// Manual one-off CLI for empty customer numbers. Startup never calls this.
/// Default is dry-run; writes require <see cref="ApplySwitch"/>.
/// </summary>
public static class CustomerNumberBackfillCli
{
    public const string CommandSwitch = "--backfill-customer-numbers";
    public const string ApplySwitch = "--apply";

    public static bool TryParse(string[] args, out bool apply)
    {
        apply = false;
        var matched = false;
        foreach (var arg in args)
        {
            if (string.Equals(arg, CommandSwitch, StringComparison.Ordinal))
                matched = true;
            if (string.Equals(arg, ApplySwitch, StringComparison.Ordinal))
                apply = true;
        }

        return matched;
    }

    public static async Task<int> ExecuteAsync(
        IServiceProvider services,
        bool apply,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var plan = await CustomerNumberBackfill.BuildPlanAsync(db, cancellationToken)
            .ConfigureAwait(false);
        CustomerNumberBackfill.WritePlan(plan, Console.Out, apply);

        if (!apply)
        {
            Console.WriteLine("DRY-RUN complete: no database writes.");
            return 0;
        }

        var applied = await CustomerNumberBackfill.ApplyAsync(db, cancellationToken)
            .ConfigureAwait(false);
        var remaining = await db.Customers
            .IgnoreQueryFilters()
            .CountAsync(c => c.CustomerNumber == "", cancellationToken)
            .ConfigureAwait(false);
        Console.WriteLine($"APPLY complete: assigned={applied} remainingEmpty={remaining}");
        return remaining == 0 ? 0 : 1;
    }
}
