using KasseAPI_Final.Authorization;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Seed;
using KasseAPI_Final.Models;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class StartupSeedHealTests
{
    [Fact]
    public async Task StartupSeeds_SecondRun_DoesNotOverwritePasswordRoleEmailOrActiveStatus()
    {
        await using var db = CreateDb();
        var now = DateTime.UtcNow;
        db.Tenants.Add(new Tenant
        {
            Id = DemoTenantIds.Dev,
            Name = "Development",
            Slug = "dev",
            Status = TenantStatuses.Active,
            IsActive = true,
            CreatedAt = now,
        });
        foreach (var role in new[] { Roles.Cashier, Roles.Manager, Roles.Kitchen, Roles.SuperAdmin })
        {
            db.Roles.Add(new IdentityRole
            {
                Id = Guid.NewGuid().ToString("D"),
                Name = role,
                NormalizedName = role.ToUpperInvariant(),
            });
        }

        await db.SaveChangesAsync();
        var users = CreateUserManager(db);
        const string changed = "ChangedPass1!";

        var cashier = await CreateUserAsync(users, "cashier1", changed, Roles.Manager, "custom-cashier@example.com", active: false);
        var chef = await CreateUserAsync(users, "chef1", changed, Roles.Cashier, "custom-chef@example.com", active: false);
        chef.MustChangePasswordOnNextLogin = true;
        await users.UpdateAsync(chef);
        var admin = await CreateUserAsync(users, "admin@admin.com", changed, Roles.Cashier, "admin@admin.com", active: false);
        var legacy = await CreateUserAsync(users, "admin@kasse.com", changed, Roles.Cashier, "admin@kasse.com", active: true);

        var provisioner = TenantTestDoubles.NoOpProvisioner();
        var host = DevelopmentHost();
        await DevTenantSeeder.SeedPosDemoStaffAsync(db, users, provisioner);
        await DevTenantSeeder.SeedKitchenDemoUserAsync(db, users, provisioner);
        await UserSeedData.SeedUsersAsync(users, provisioner, host);
        await DevTenantSeeder.SeedPosDemoStaffAsync(db, users, provisioner);
        await DevTenantSeeder.SeedKitchenDemoUserAsync(db, users, provisioner);
        await UserSeedData.SeedUsersAsync(users, provisioner, host);

        var cashierAgain = await users.FindByNameAsync("cashier1");
        var chefAgain = await users.FindByNameAsync("chef1");
        var adminAgain = await users.FindByNameAsync("admin@admin.com");
        Assert.NotNull(cashierAgain);
        Assert.NotNull(chefAgain);
        Assert.NotNull(adminAgain);
        Assert.Equal(Roles.Manager, cashierAgain!.Role);
        Assert.Equal("custom-cashier@example.com", cashierAgain.Email);
        Assert.False(cashierAgain.IsActive);
        Assert.True(await users.CheckPasswordAsync(cashierAgain, changed));
        Assert.False(await users.CheckPasswordAsync(cashierAgain, DevTenantSeeder.KitchenPassword));
        Assert.Equal(Roles.Cashier, chefAgain!.Role);
        Assert.True(chefAgain.MustChangePasswordOnNextLogin);
        Assert.False(chefAgain.IsActive);
        Assert.True(await users.CheckPasswordAsync(chefAgain, changed));
        Assert.Equal(Roles.Cashier, adminAgain!.Role);
        Assert.False(adminAgain.IsActive);
        Assert.True(await users.CheckPasswordAsync(adminAgain, changed));
        Assert.NotNull(await users.FindByIdAsync(legacy.Id));
    }

    [Fact]
    public async Task ResetDemoPasswords_RequiresConfirmation_AndSkipsUnknownUsers()
    {
        await using var db = CreateDb();
        var users = CreateUserManager(db);
        const string changed = "ChangedPass1!";
        await CreateUserAsync(users, "cashier1", changed, Roles.Cashier, "cashier1@dev.regkasse.at", active: true);
        await CreateUserAsync(users, "not-a-demo", changed, Roles.Cashier, "not-a-demo@example.com", active: true);

        var refused = await DevDemoPasswordReset.ResetAsync(users, confirm: false);
        Assert.False(refused.Confirmed);
        Assert.Equal(0, refused.Reset);
        Assert.True(await users.CheckPasswordAsync(await users.FindByNameAsync("cashier1"), changed));

        var applied = await DevDemoPasswordReset.ResetAsync(users, confirm: true);
        Assert.True(applied.Confirmed);
        Assert.Equal(1, applied.Reset);
        Assert.True(await users.CheckPasswordAsync(await users.FindByNameAsync("cashier1"), DevTenantSeeder.KitchenPassword));
        Assert.True(await users.CheckPasswordAsync(await users.FindByNameAsync("not-a-demo"), changed));
    }

    [Fact]
    public async Task PruneDevUsers_RunsOnlyWhenInvoked()
    {
        await using var db = CreateDb();
        var now = DateTime.UtcNow;
        db.Tenants.Add(new Tenant
        {
            Id = DemoTenantIds.Dev,
            Name = "Development",
            Slug = "dev",
            Status = TenantStatuses.Active,
            IsActive = true,
            CreatedAt = now,
        });
        foreach (var role in new[] { Roles.Cashier, Roles.Manager })
        {
            db.Roles.Add(new IdentityRole
            {
                Id = Guid.NewGuid().ToString("D"),
                Name = role,
                NormalizedName = role.ToUpperInvariant(),
            });
        }
        await db.SaveChangesAsync();

        var users = CreateUserManager(db);
        var extra = await CreateUserAsync(users, "qa_extra", "ChangedPass1!", Roles.Cashier, "qa_extra@example.com", active: true);
        db.UserTenantMemberships.Add(new UserTenantMembership
        {
            UserId = extra.Id,
            TenantId = DemoTenantIds.Dev,
            IsActive = true,
            CreatedAtUtc = now,
        });
        await db.SaveChangesAsync();

        await DevTenantSeeder.SeedPosDemoStaffAsync(db, users, TenantTestDoubles.NoOpProvisioner());
        var afterStartup = await users.FindByNameAsync("qa_extra");
        Assert.NotNull(afterStartup);
        Assert.True(afterStartup!.IsActive);
        Assert.True(await db.UserTenantMemberships.IgnoreQueryFilters()
            .AnyAsync(row => row.UserId == extra.Id && row.IsActive));

        var recognized = DevSeedCli.TryParse(["--seed-command", "prune-dev-users"], out var dryCommand, out var dryConfirm);
        Assert.True(recognized);
        Assert.Equal(DevSeedCli.PruneDevUsers, dryCommand);
        Assert.False(dryConfirm);

        var parsed = DevSeedCli.TryParse(["--seed-command", "prune-dev-users", "--confirm"], out var command, out var confirm);
        Assert.True(parsed);
        Assert.Equal(DevSeedCli.PruneDevUsers, command);
        Assert.True(confirm);

        await DevTenantSeeder.PruneDevelopmentDemoUsersAsync(db, users);
        var pruned = await users.FindByNameAsync("qa_extra");
        Assert.False(pruned!.IsActive);
        Assert.False(await db.UserTenantMemberships.IgnoreQueryFilters()
            .AnyAsync(row => row.UserId == extra.Id && row.IsActive));
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"StartupSeedHeal_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, NullCurrentTenantAccessor.Instance);
    }

    private static UserManager<ApplicationUser> CreateUserManager(AppDbContext db)
    {
        var store = new UserStore<ApplicationUser>(db);
        return new UserManager<ApplicationUser>(
            store,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(),
            new List<IUserValidator<ApplicationUser>>(),
            new List<IPasswordValidator<ApplicationUser>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            null!,
            Mock.Of<ILogger<UserManager<ApplicationUser>>>());
    }

    private static IHostEnvironment DevelopmentHost()
    {
        var env = new Mock<IHostEnvironment>();
        env.Setup(host => host.EnvironmentName).Returns(Environments.Development);
        return env.Object;
    }

    private static async Task<ApplicationUser> CreateUserAsync(
        UserManager<ApplicationUser> users,
        string userName,
        string password,
        string role,
        string email,
        bool active)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString("D"),
            UserName = userName,
            Email = email,
            FirstName = "Test",
            LastName = "User",
            Role = role,
            IsActive = active,
            EmailConfirmed = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        var created = await users.CreateAsync(user, password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Description)));
        return user;
    }
}
