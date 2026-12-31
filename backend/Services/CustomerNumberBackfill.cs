using System.Globalization;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services;

/// <summary>
/// One-off planner/applier for empty <see cref="Customer.CustomerNumber"/> rows.
/// Uses the same <c>K-######</c> parse/format rule as <see cref="CustomerService"/>.
/// Cross-tenant: CLI has no ambient tenant, so reads use <c>IgnoreQueryFilters</c>
/// and every query still pins <c>TenantId</c>.
/// </summary>
public static class CustomerNumberBackfill
{
    public const string GeneratedNumberPrefix = "K-";

    public static string FormatGenerated(int sequence) =>
        $"{GeneratedNumberPrefix}{sequence.ToString("D6", CultureInfo.InvariantCulture)}";

    public static async Task<CustomerNumberBackfillPlan> BuildPlanAsync(
        AppDbContext db,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);

        var emptyRows = await db.Customers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(c => c.CustomerNumber == "")
            .OrderBy(c => c.TenantId)
            .ThenBy(c => c.CreatedAt)
            .ThenBy(c => c.Id)
            .Select(c => new EmptyCustomerRow(c.Id, c.TenantId, c.Name, c.CreatedAt, c.IsActive))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var tenantIds = emptyRows.Select(r => r.TenantId).Distinct().ToList();
        var tenants = await db.Tenants
            .AsNoTracking()
            .Where(t => tenantIds.Contains(t.Id))
            .Select(t => new { t.Id, t.Slug })
            .ToDictionaryAsync(t => t.Id, t => t.Slug, cancellationToken)
            .ConfigureAwait(false);

        var assignments = new List<CustomerNumberBackfillAssignment>();
        var tenantPlans = new List<CustomerNumberBackfillTenantPlan>();

        foreach (var group in emptyRows.GroupBy(r => r.TenantId))
        {
            var tenantId = group.Key;
            var existingNumbers = await db.Customers
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.CustomerNumber != "")
                .Select(c => c.CustomerNumber)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            var taken = existingNumbers.ToHashSet(StringComparer.Ordinal);
            var max = 0;
            foreach (var number in existingNumbers)
            {
                if (CustomerService.TryParseGeneratedSequence(number, out var sequence) && sequence > max)
                    max = sequence;
            }

            var next = max + 1;
            var tenantAssignments = new List<CustomerNumberBackfillAssignment>();
            foreach (var row in group.OrderBy(r => r.CreatedAt).ThenBy(r => r.Id))
            {
                string proposed;
                do
                {
                    proposed = FormatGenerated(next);
                    next++;
                }
                while (!taken.Add(proposed));

                var assignment = new CustomerNumberBackfillAssignment(
                    tenantId,
                    tenants.GetValueOrDefault(tenantId) ?? tenantId.ToString("D"),
                    row.Id,
                    row.Name,
                    row.CreatedAt,
                    row.IsActive,
                    proposed);
                tenantAssignments.Add(assignment);
                assignments.Add(assignment);
            }

            tenantPlans.Add(new CustomerNumberBackfillTenantPlan(
                tenantId,
                tenants.GetValueOrDefault(tenantId) ?? tenantId.ToString("D"),
                tenantAssignments.Count,
                max,
                tenantAssignments));
        }

        return new CustomerNumberBackfillPlan(emptyRows.Count, tenantPlans, assignments);
    }

    public static async Task<int> ApplyAsync(
        AppDbContext db,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);

        var applied = 0;
        const int maxAttempts = 8;

        while (true)
        {
            var plan = await BuildPlanAsync(db, cancellationToken).ConfigureAwait(false);
            if (plan.EmptyCount == 0)
                return applied;

            foreach (var assignment in plan.Assignments)
            {
                var saved = false;
                for (var attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    var customer = await db.Customers
                        .IgnoreQueryFilters()
                        .FirstOrDefaultAsync(
                            c => c.Id == assignment.CustomerId && c.TenantId == assignment.TenantId,
                            cancellationToken)
                        .ConfigureAwait(false);

                    if (customer is null || customer.CustomerNumber != "")
                    {
                        saved = true;
                        break;
                    }

                    var number = assignment.ProposedNumber;
                    if (attempt > 1 || await NumberTakenAsync(db, assignment.TenantId, number, cancellationToken)
                            .ConfigureAwait(false))
                    {
                        number = await NextFreeNumberAsync(db, assignment.TenantId, cancellationToken)
                            .ConfigureAwait(false);
                    }

                    customer.CustomerNumber = number;
                    try
                    {
                        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                        applied++;
                        saved = true;
                        break;
                    }
                    catch (DbUpdateException)
                    {
                        db.Entry(customer).State = EntityState.Detached;
                    }
                }

                if (!saved)
                {
                    throw new InvalidOperationException(
                        $"Could not assign a unique customer number for {assignment.CustomerId}.");
                }
            }
        }
    }

    public static void WritePlan(CustomerNumberBackfillPlan plan, TextWriter output, bool apply)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(output);

        output.WriteLine(apply ? "MODE apply" : "MODE dry-run");
        output.WriteLine($"EMPTY_TOTAL {plan.EmptyCount}");
        foreach (var tenant in plan.Tenants.OrderBy(t => t.Slug, StringComparer.Ordinal))
        {
            output.WriteLine(
                $"TENANT {tenant.Slug} {tenant.TenantId:D} empty={tenant.EmptyCount} maxK={tenant.MaxGeneratedSequence}");
            foreach (var row in tenant.Assignments)
            {
                output.WriteLine(
                    $"PROPOSE {tenant.Slug} {row.CustomerId:D} {row.ProposedNumber} {row.CreatedAt:O} {row.Name}");
            }
        }
    }

    private static async Task<bool> NumberTakenAsync(
        AppDbContext db,
        Guid tenantId,
        string customerNumber,
        CancellationToken cancellationToken) =>
        await db.Customers
            .IgnoreQueryFilters()
            .AnyAsync(
                c => c.TenantId == tenantId && c.CustomerNumber == customerNumber,
                cancellationToken)
            .ConfigureAwait(false);

    private static async Task<string> NextFreeNumberAsync(
        AppDbContext db,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var numbers = await db.Customers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.CustomerNumber != "")
            .Select(c => c.CustomerNumber)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var taken = numbers.ToHashSet(StringComparer.Ordinal);
        var max = 0;
        foreach (var number in numbers)
        {
            if (CustomerService.TryParseGeneratedSequence(number, out var sequence) && sequence > max)
                max = sequence;
        }

        var next = max + 1;
        string proposed;
        do
        {
            proposed = FormatGenerated(next);
            next++;
        }
        while (!taken.Add(proposed));

        return proposed;
    }

    private sealed record EmptyCustomerRow(
        Guid Id,
        Guid TenantId,
        string Name,
        DateTime CreatedAt,
        bool IsActive);
}

public sealed record CustomerNumberBackfillPlan(
    int EmptyCount,
    IReadOnlyList<CustomerNumberBackfillTenantPlan> Tenants,
    IReadOnlyList<CustomerNumberBackfillAssignment> Assignments);

public sealed record CustomerNumberBackfillTenantPlan(
    Guid TenantId,
    string Slug,
    int EmptyCount,
    int MaxGeneratedSequence,
    IReadOnlyList<CustomerNumberBackfillAssignment> Assignments);

public sealed record CustomerNumberBackfillAssignment(
    Guid TenantId,
    string TenantSlug,
    Guid CustomerId,
    string Name,
    DateTime CreatedAt,
    bool IsActive,
    string ProposedNumber);
