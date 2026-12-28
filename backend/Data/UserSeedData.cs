using KasseAPI_Final.Authorization;
using KasseAPI_Final.Models;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Data
{
    public static class UserSeedData
    {
        internal const string DefaultAdminEmail = "admin@admin.com";
        internal const string DefaultDemoEmail = "demo@demo.com";

        private static readonly string[] DefaultSeedUserEmails =
        [
            DefaultAdminEmail,
            DefaultDemoEmail,
        ];

        /// <summary>
        /// Production safety check: warn when legacy bootstrap seed accounts are still present.
        /// </summary>
        public static async Task WarnIfDefaultSeedUsersExistInProductionAsync(
            UserManager<ApplicationUser> userManager,
            IHostEnvironment hostEnvironment,
            ILogger logger,
            CancellationToken cancellationToken = default)
        {
            if (!hostEnvironment.IsProduction())
                return;

            foreach (var email in DefaultSeedUserEmails)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var user = await userManager.FindByEmailAsync(email).ConfigureAwait(false);
                if (user == null)
                    continue;

                logger.LogWarning(
                    "Default seed user {Email} exists in production. Change the password, deactivate the account, or remove it.",
                    email);
            }
        }

        public static async Task SeedUsersAsync(
            UserManager<ApplicationUser> userManager,
            IUserTenantMembershipProvisioner tenantMembershipProvisioner,
            IHostEnvironment hostEnvironment)
        {
            if (!hostEnvironment.IsDevelopment())
                return;

            var adminUser = await userManager.FindByEmailAsync("admin@admin.com");
            if (adminUser == null)
            {
                adminUser = new ApplicationUser
                {
                    UserName = "admin@admin.com",
                    Email = "admin@admin.com",
                    FirstName = "Admin",
                    LastName = "User",
                    EmployeeNumber = "SUPER-ADMIN-001",
                    Role = Roles.SuperAdmin,
                    TaxNumber = "ATU99999901",
                    Notes = "Initial admin user",
                    IsActive = true,
                    AccountType = "Admin",
                    IsDemo = false,
                    MustChangePasswordOnNextLogin = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                try
                {
                    var result = await userManager.CreateAsync(adminUser, DevDemoPasswords.Admin);
                    if (result.Succeeded)
                    {
                        await userManager.AddToRoleAsync(adminUser, Roles.SuperAdmin);
                        await tenantMembershipProvisioner.ProvisionActiveMembershipAsync(adminUser.Id, SystemTenantIds.Platform);
                        Console.WriteLine("Admin user created successfully (role: SuperAdmin)");
                    }
                    else
                    {
                        Console.WriteLine("Failed to create admin user:");
                        foreach (var error in result.Errors)
                            Console.WriteLine($"- {error.Description}");
                    }
                }
                catch (DbUpdateException ex)
                {
                    Console.WriteLine($"Admin user seed skipped (database conflict): {ex.InnerException?.Message ?? ex.Message}");
                    _ = await userManager.FindByEmailAsync("admin@admin.com");
                }
            }
            else
            {
                await tenantMembershipProvisioner.ProvisionActiveMembershipAsync(adminUser.Id, SystemTenantIds.Platform);
            }

            // Demo kasiyer kullanıcısı var mı kontrol et
            if (await userManager.FindByEmailAsync("demo@demo.com") == null)
            {
                var demoUser = new ApplicationUser
                {
                    UserName = "demo@demo.com",
                    Email = "demo@demo.com",
                    FirstName = "Demo",
                    LastName = "Cashier",
                    EmployeeNumber = "DEMO-CASHIER-001",
                    Role = Roles.Cashier,
                    TaxNumber = "ATU99999902",
                    Notes = "Demo cashier user",
                    IsActive = true,
                    AccountType = "Cashier",
                    IsDemo = true,
                    MustChangePasswordOnNextLogin = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                try
                {
                    var result = await userManager.CreateAsync(demoUser, DevDemoPasswords.DemoCashier);

                    if (result.Succeeded)
                    {
                        await userManager.AddToRoleAsync(demoUser, Roles.Cashier);
                        await tenantMembershipProvisioner.ProvisionActiveMembershipAsync(demoUser.Id, SystemTenantIds.Platform);
                        Console.WriteLine("Demo cashier user created successfully");
                    }
                    else
                    {
                        Console.WriteLine("Failed to create demo user:");
                        foreach (var error in result.Errors)
                            Console.WriteLine($"- {error.Description}");
                    }
                }
                catch (DbUpdateException ex)
                {
                    Console.WriteLine($"Demo user seed skipped (database conflict): {ex.InnerException?.Message ?? ex.Message}");
                }
            }

            await EnsureSeedUserMembershipAsync(tenantMembershipProvisioner, userManager, "demo@demo.com");
        }

        private static async Task EnsureSeedUserMembershipAsync(
            IUserTenantMembershipProvisioner provisioner,
            UserManager<ApplicationUser> userManager,
            string email)
        {
            var u = await userManager.FindByEmailAsync(email);
            if (u != null)
                await provisioner.ProvisionActiveMembershipAsync(u.Id, SystemTenantIds.Platform);
        }
    }
}
