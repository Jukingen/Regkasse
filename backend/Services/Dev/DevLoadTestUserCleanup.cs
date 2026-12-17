using System.Text.RegularExpressions;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Dev;

/// <summary>
/// Development-only matcher for load-test cashiers (<c>lt-cashier-NNN</c>, <c>lt-tNNN-cNN</c>, <c>k6cashierN</c>, <c>qa_mgr_</c> hex).
/// Users with a cash-register transaction or a customer link are never deleted: deleting the user
/// would cascade those cash-book rows, and the signed payment, receipt, and TSE signature stay in place.
/// <c>payment_details.CashierId</c> is a required string, not a foreign key. It is cleared to empty
/// for users that are otherwise deletable so the receipt remains and the user row can go.
/// </summary>
public static class DevLoadTestUserCleanup
{
    public const string ConfirmPhrase = "DELETE-LOAD-TEST-USERS";
    public const int BatchSize = 50;
    public const int SampleSize = 20;

    private static readonly Regex CashierUserName = new(
        @"^lt-cashier-\d{3,}$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex TenantCashierUserName = new(
        @"^lt-t\d{3}-c\d{2,}$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex K6CashierUserName = new(
        @"^k6cashier\d+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex QaManagerUserName = new(
        @"^qa_mgr_[0-9a-f]+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly HashSet<string> ProtectedUserNames = BuildProtectedUserNames();

    public static bool IsLoadTestUserName(string? userName)
    {
        if (string.IsNullOrWhiteSpace(userName))
            return false;

        var name = userName.Trim();
        if (ProtectedUserNames.Contains(name))
            return false;

        return CashierUserName.IsMatch(name)
            || TenantCashierUserName.IsMatch(name)
            || K6CashierUserName.IsMatch(name)
            || QaManagerUserName.IsMatch(name);
    }

    public static async Task<DevLoadTestUserCleanupPreview> PreviewAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var rows = await ClassifyAsync(db, cancellationToken).ConfigureAwait(false);
        return ToPreview(rows);
    }

    public static async Task<DevLoadTestUserCleanupResult> DeleteAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var rows = await ClassifyAsync(db, cancellationToken).ConfigureAwait(false);
        var deletableIds = rows.Where(row => row.Deletable).Select(row => row.Id).ToList();
        var deleted = 0;

        foreach (var batch in deletableIds.Chunk(BatchSize))
        {
            var ids = batch.ToList();
            if (db.Database.IsRelational())
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
                    .ConfigureAwait(false);
                deleted += await DeleteBatchAsync(db, ids, cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                deleted += await DeleteBatchAsync(db, ids, cancellationToken).ConfigureAwait(false);
            }
        }

        return new DevLoadTestUserCleanupResult(
            deleted,
            rows.Count(row => row.HasFiscalTrace),
            rows.Count(row => row.HasCustomerLink),
            rows.Count(row => row.HasRestrictReference && !row.Deletable));
    }

    private static async Task<int> DeleteBatchAsync(
        AppDbContext db,
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken)
    {
        await DetachPaymentCashierIdsAsync(db, ids, cancellationToken).ConfigureAwait(false);
        await DevUserCartCleanup.ClearSplitSessionsForUsersAsync(db, ids, cancellationToken)
            .ConfigureAwait(false);
        await DevUserShiftClosingCleanup.ClearForUsersAsync(db, ids, cancellationToken)
            .ConfigureAwait(false);
        await DevUserCartCleanup.DeleteCartsForUsersAsync(db, ids, cancellationToken)
            .ConfigureAwait(false);

        var sessions = await db.AuthSessions
            .IgnoreQueryFilters()
            .Where(session => ids.Contains(session.UserId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (sessions.Count > 0)
            db.AuthSessions.RemoveRange(sessions);

        var memberships = await db.UserTenantMemberships
            .IgnoreQueryFilters()
            .Where(membership => ids.Contains(membership.UserId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (memberships.Count > 0)
            db.UserTenantMemberships.RemoveRange(memberships);

        var users = await db.Users
            .IgnoreQueryFilters()
            .Where(user => ids.Contains(user.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (users.Count > 0)
            db.Users.RemoveRange(users);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return users.Count;
    }

    /// <summary>
    /// <c>CashierId</c> is required (max 100). Empty string keeps the payment and receipt
    /// and drops the load-test user reference. Cash-register transactions are not touched.
    /// </summary>
    private static async Task DetachPaymentCashierIdsAsync(
        AppDbContext db,
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return;

        var idList = ids.ToList();
        var payments = await db.PaymentDetails
            .IgnoreQueryFilters()
            .Where(payment => idList.Contains(payment.CashierId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var payment in payments)
            payment.CashierId = string.Empty;

        var receipts = await db.Receipts
            .IgnoreQueryFilters()
            .Where(receipt => receipt.CashierId != null && idList.Contains(receipt.CashierId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var receipt in receipts)
            receipt.CashierId = string.Empty;

        if (payments.Count > 0 || receipts.Count > 0)
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<List<ClassifiedUser>> ClassifyAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var cashierRole = Roles.Cashier.ToLowerInvariant();
        var candidates = await db.Users
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(user => user.UserName != null && user.Role != null && user.Role.ToLower() == cashierRole)
            .Where(user =>
                user.UserName!.ToLower().StartsWith("lt-cashier-")
                || user.UserName.ToLower().StartsWith("lt-t")
                || user.UserName.ToLower().StartsWith("k6cashier")
                || user.UserName.ToLower().StartsWith("qa_mgr_"))
            .Select(user => new CandidateRow(
                user.Id,
                user.UserName!,
                user.FirstName,
                user.LastName,
                user.Email,
                user.Role))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var matched = candidates
            .Where(user => IsLoadTestUserName(user.UserName))
            .OrderBy(user => user.UserName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (matched.Count == 0)
            return [];

        var ids = matched.Select(user => user.Id).ToList();
        var fiscalIds = await IdsWithFiscalTraceAsync(db, ids, cancellationToken).ConfigureAwait(false);
        var customerIds = await IdsWithCustomerLinkAsync(db, ids, cancellationToken).ConfigureAwait(false);
        var restrictIds = await IdsWithRestrictReferenceAsync(db, ids, cancellationToken).ConfigureAwait(false);

        return matched
            .Select(user =>
            {
                var fiscal = fiscalIds.Contains(user.Id);
                var customer = customerIds.Contains(user.Id);
                var restrict = restrictIds.Contains(user.Id);
                return new ClassifiedUser(
                    user.Id,
                    user.UserName,
                    user.FirstName,
                    user.LastName,
                    user.Email,
                    user.Role,
                    fiscal,
                    customer,
                    restrict,
                    Deletable: !fiscal && !customer);
            })
            .ToList();
    }

    private static async Task<HashSet<string>> IdsWithFiscalTraceAsync(
        AppDbContext db,
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chunk in ids.Chunk(200))
        {
            var chunkIds = chunk.ToList();
            var register = await db.CashRegisterTransactions
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(transaction => chunkIds.Contains(transaction.UserId))
                .Select(transaction => transaction.UserId)
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var id in register)
            {
                if (!string.IsNullOrEmpty(id))
                    found.Add(id);
            }
        }

        return found;
    }

    private static async Task<HashSet<string>> IdsWithRestrictReferenceAsync(
        AppDbContext db,
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chunk in ids.Chunk(200))
        {
            var chunkIds = chunk.ToList();
            var payments = await db.PaymentDetails
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(payment => chunkIds.Contains(payment.CashierId))
                .Select(payment => payment.CashierId)
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var id in payments)
            {
                if (!string.IsNullOrEmpty(id))
                    found.Add(id);
            }
        }

        return found;
    }

    private static async Task<HashSet<string>> IdsWithCustomerLinkAsync(
        AppDbContext db,
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chunk in ids.Chunk(200))
        {
            var chunkIds = chunk.ToList();
            var linked = await db.Customers
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(customer =>
                    customer.ApplicationUserId != null && chunkIds.Contains(customer.ApplicationUserId))
                .Select(customer => customer.ApplicationUserId!)
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var id in linked)
                found.Add(id);
        }

        return found;
    }

    private static DevLoadTestUserCleanupPreview ToPreview(IReadOnlyList<ClassifiedUser> rows) =>
        new(
            rows.Count,
            rows.Count(row => row.Deletable),
            rows.Count(row => row.HasFiscalTrace),
            rows.Count(row => row.HasCustomerLink),
            rows.Count(row => row.HasRestrictReference && !row.Deletable),
            rows.Take(SampleSize)
                .Select(row => new DevLoadTestUserCleanupSample(
                    row.UserName,
                    row.FirstName,
                    row.LastName,
                    row.Email,
                    row.Role,
                    row.HasFiscalTrace,
                    row.HasCustomerLink))
                .ToList());

    private static HashSet<string> BuildProtectedUserNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "admin@admin.com",
            "demo@demo.com",
            "manager1",
            "cashier1",
            "chef1",
            DevTenantSeeder.KitchenUserName,
        };

        foreach (var staff in DevTenantSeeder.DemoCashierStaff)
            names.Add(staff.UserName);

        return names;
    }

    private sealed record CandidateRow(
        string Id,
        string UserName,
        string? FirstName,
        string? LastName,
        string? Email,
        string Role);

    private sealed record ClassifiedUser(
        string Id,
        string UserName,
        string? FirstName,
        string? LastName,
        string? Email,
        string Role,
        bool HasFiscalTrace,
        bool HasCustomerLink,
        bool HasRestrictReference,
        bool Deletable);
}

public sealed record DevLoadTestUserCleanupPreview(
    int Total,
    int Deletable,
    int SkippedFiscal,
    int SkippedCustomerLink,
    int SkippedRestrict,
    IReadOnlyList<DevLoadTestUserCleanupSample> Sample);

public sealed record DevLoadTestUserCleanupSample(
    string UserName,
    string? FirstName,
    string? LastName,
    string? Email,
    string Role,
    bool HasFiscalTrace,
    bool HasCustomerLink);

public sealed record DevLoadTestUserCleanupResult(
    int Deleted,
    int SkippedFiscal,
    int SkippedCustomerLink,
    int SkippedRestrict);

public sealed class DevLoadTestUserCleanupRequest
{
    public string? Confirmation { get; set; }
}
