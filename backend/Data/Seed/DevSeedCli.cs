using KasseAPI_Final.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Data.Seed;

/// <summary>Manual Development seed commands. Startup never calls these.</summary>
public static class DevSeedCli
{
    public const string CommandSwitch = "--seed-command";
    public const string ConfirmSwitch = "--confirm";
    public const string ResetPasswords = "reset-demo-passwords";
    public const string PruneDevUsers = "prune-dev-users";
    public const string RemoveForeignCatalog = "remove-foreign-dev-catalog";

    public static bool TryParse(string[] args, out string? command, out bool confirm)
    {
        command = null;
        confirm = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], ConfirmSwitch, StringComparison.Ordinal))
                confirm = true;

            if (string.Equals(args[i], CommandSwitch, StringComparison.Ordinal)
                && i + 1 < args.Length)
            {
                command = args[i + 1];
            }
        }

        return command is ResetPasswords or PruneDevUsers or RemoveForeignCatalog;
    }

    public static async Task<int> ExecuteAsync(
        IServiceProvider services,
        string command,
        bool confirm,
        CancellationToken cancellationToken = default)
    {
        var environment = services.GetRequiredService<IHostEnvironment>();
        if (!environment.IsDevelopment())
        {
            Console.Error.WriteLine("Refusing seed command outside Development.");
            return 3;
        }

        if (!confirm)
        {
            Console.Error.WriteLine($"Refusing '{command}' without {ConfirmSwitch}.");
            return 2;
        }

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        switch (command)
        {
            case ResetPasswords:
            {
                var result = await DevDemoPasswordReset.ResetAsync(users, confirm: true, cancellationToken)
                    .ConfigureAwait(false);
                Console.WriteLine($"reset-demo-passwords: reset={result.Reset} missing={result.Missing}");
                return 0;
            }
            case PruneDevUsers:
                await DevTenantSeeder.PruneDevelopmentDemoUsersAsync(db, users, cancellationToken)
                    .ConfigureAwait(false);
                Console.WriteLine("prune-dev-users: done");
                return 0;
            case RemoveForeignCatalog:
            {
                var removed = await DevTenantSeeder.RemoveForeignCatalogOnDevAsync(db, cancellationToken)
                    .ConfigureAwait(false);
                Console.WriteLine(
                    "remove-foreign-dev-catalog: categories={0} products={1} protected={2}",
                    removed.Categories,
                    removed.Products,
                    removed.Protected);
                return 0;
            }
            default:
                Console.Error.WriteLine($"Unknown seed command '{command}'.");
                return 2;
        }
    }
}
