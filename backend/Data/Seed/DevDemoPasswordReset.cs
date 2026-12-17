using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using Microsoft.AspNetCore.Identity;

namespace KasseAPI_Final.Data.Seed;

/// <summary>
/// Manual reset of documented demo passwords. Does nothing unless <c>confirm</c> is true,
/// and never touches a username outside <see cref="Targets"/>.
/// </summary>
public static class DevDemoPasswordReset
{
    public static readonly IReadOnlyList<DemoPasswordTarget> Targets =
    [
        new("admin@admin.com", DevDemoPasswords.Admin),
        new("demo@demo.com", DevDemoPasswords.DemoCashier),
        new("manager1", DevTenantSeeder.KitchenPassword),
        new("cashier1", DevTenantSeeder.KitchenPassword),
        new("chef1", DevTenantSeeder.KitchenPassword),
        new("cashier-gastro", DevTenantSeeder.KitchenPassword),
        new("cashier-doctor", DevTenantSeeder.KitchenPassword),
    ];

    public static async Task<DevDemoPasswordResetResult> ResetAsync(
        UserManager<ApplicationUser> userManager,
        bool confirm,
        CancellationToken cancellationToken = default)
    {
        if (!confirm)
            return new DevDemoPasswordResetResult(Confirmed: false, Reset: 0, Missing: 0);

        var reset = 0;
        var missing = 0;
        foreach (var target in Targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var user = await userManager.FindByNameAsync(target.UserName).ConfigureAwait(false);
            if (user is null)
            {
                missing++;
                continue;
            }

            if (await userManager.CheckPasswordAsync(user, target.Password).ConfigureAwait(false))
                continue;

            var removed = await userManager.RemovePasswordAsync(user).ConfigureAwait(false);
            if (!removed.Succeeded)
                continue;

            var added = await userManager.AddPasswordAsync(user, target.Password).ConfigureAwait(false);
            if (added.Succeeded)
                reset++;
        }

        return new DevDemoPasswordResetResult(Confirmed: true, Reset: reset, Missing: missing);
    }

    public readonly record struct DemoPasswordTarget(string UserName, string Password);
}

public readonly record struct DevDemoPasswordResetResult(bool Confirmed, int Reset, int Missing);
