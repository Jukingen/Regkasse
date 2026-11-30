using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Constants;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using TenantSlugs = KasseAPI_Final.Constants.TenantSlugs;

namespace KasseAPI_Final.Data.Seed;

/// <summary>
/// Idempotent, insert-only bootstrap of the two well-known tenant rows that other startup steps depend on.
/// A fresh database no longer gets them from migrations (they were squashed away), so without this seed the
/// API cannot start: <c>UserSeedData</c> attaches the default SuperAdmin to the <c>dev</c> tenant, and
/// <c>AddDemoData</c> writes categories for the <c>platform</c> sentinel (foreign keys to <c>tenants</c>).
/// <list type="bullet">
/// <item><description>
/// <b>platform</b> (<see cref="SystemTenantIds.Platform"/>): all environments. Non-business system row,
/// stored suspended and inactive (same shape as the existing sentinel). It is not a mandant.
/// </description></item>
/// <item><description>
/// <b>dev</b> (<see cref="DemoTenantIds.Dev"/>): every environment except Production. Production has no demo
/// tenant and does not seed users. Richer Development data still comes from <see cref="DevTenantSeeder"/>
/// and <see cref="DemoTenantAdminSeed"/>, which look this row up and never needed to create it.
/// </description></item>
/// </list>
/// Existing rows are never modified, resurrected or replaced: if a row with the same id or slug exists
/// (even archived or renamed), this seed leaves it alone. It runs before the user seed.
/// </summary>
public static class SystemTenantBootstrapSeed
{
    public const string PlatformTenantName = "Platform";
    public const string DevTenantName = "Development";

    /// <summary>Same contact address <see cref="DemoTenantAdminSeed"/> uses for the demo tenant admin.</summary>
    public const string DevTenantEmail = "admin@dev.regkasse.at";

    public readonly record struct Result(bool PlatformCreated, bool DevCreated);

    public static async Task<Result> EnsureAsync(
        AppDbContext db,
        IHostEnvironment hostEnvironment,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(hostEnvironment);

        var now = DateTime.UtcNow;

        var platformCreated = await EnsureTenantAsync(
            db,
            new Tenant
            {
                Id = SystemTenantIds.Platform,
                Name = PlatformTenantName,
                Slug = TenantSlugs.Platform,
                Status = TenantStatuses.Suspended,
                IsActive = false,
                CreatedAt = now,
                UpdatedAt = now,
            },
            cancellationToken).ConfigureAwait(false);

        var devCreated = false;
        if (!hostEnvironment.IsProduction())
        {
            devCreated = await EnsureTenantAsync(
                db,
                new Tenant
                {
                    Id = DemoTenantIds.Dev,
                    Name = DevTenantName,
                    Slug = TenantSlugs.Dev,
                    Email = DevTenantEmail,
                    Status = TenantStatuses.Active,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now,
                },
                cancellationToken).ConfigureAwait(false);
        }

        return new Result(platformCreated, devCreated);
    }

    /// <summary>
    /// Adds <paramref name="tenant"/> only when no row has its id or slug. <c>Tenants</c> has no query filter
    /// (<see cref="Tenant"/> is not tenant-owned), so no filter bypass is needed.
    /// </summary>
    private static async Task<bool> EnsureTenantAsync(
        AppDbContext db,
        Tenant tenant,
        CancellationToken cancellationToken)
    {
        if (await ExistsAsync(db, tenant, cancellationToken).ConfigureAwait(false))
            return false;

        db.Tenants.Add(tenant);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Another instance may have inserted the same row between the check and the insert (unique id or
            // slug). If the row exists now, that is fine; any other failure is a real error.
            db.Entry(tenant).State = EntityState.Detached;
            if (await ExistsAsync(db, tenant, cancellationToken).ConfigureAwait(false))
                return false;

            throw;
        }

        Console.WriteLine("Bootstrap tenant created: {0} ({1})", tenant.Name, tenant.Slug);
        return true;
    }

    private static Task<bool> ExistsAsync(AppDbContext db, Tenant tenant, CancellationToken cancellationToken)
    {
        var id = tenant.Id;
        var slug = tenant.Slug;
        return db.Tenants.AsNoTracking().AnyAsync(t => t.Id == id || t.Slug == slug, cancellationToken);
    }
}
