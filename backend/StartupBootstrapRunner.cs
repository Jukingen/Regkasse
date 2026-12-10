using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Seed;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final
{
    /// <summary>
    /// Orchestrates all startup bootstrap responsibilities: database migration,
    /// pending migration gate, role/user seeding, demo data, product seed, guest customer seed,
    /// and (Development only) default cash registers for active tenants that do not yet have one.
    /// </summary>
    public static class StartupBootstrapRunner
    {
        /// <summary>
        /// Runs the full bootstrap sequence using services from the given scope.
        /// Pending migrations are logged first. Outside Development they block startup
        /// before <c>Database.Migrate()</c>; Development warns and then migrates.
        /// </summary>
        /// <param name="serviceProvider">Scoped service provider (e.g. from app.Services.CreateScope()).</param>
        public static async Task RunAsync(IServiceProvider serviceProvider)
        {
            var db = serviceProvider.GetRequiredService<AppDbContext>();
            var webEnv = serviceProvider.GetRequiredService<IWebHostEnvironment>();
            var startupLogger = serviceProvider.GetRequiredService<ILoggerFactory>()
                .CreateLogger("KasseAPI_Final.StartupBootstrapRunner");

            var pendingBeforeMigrate = (await db.Database.GetPendingMigrationsAsync()).ToList();
            StartupMigrationGuard.Enforce(pendingBeforeMigrate, webEnv, startupLogger);

            db.Database.Migrate();

            var context = serviceProvider.GetRequiredService<AppDbContext>();

            // Startup Migration Check Gate: halt if schema is out of date
            var pendingMigrations = await context.Database.GetPendingMigrationsAsync();
            if (pendingMigrations.Any())
            {
                var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("KasseAPI_Final.StartupBootstrapRunner");
                logger.LogCritical(
                    "🚨 Application startup halted: {Count} pending migrations detected. Please run 'dotnet ef database update'. Pending: {Migrations}",
                    pendingMigrations.Count(),
                    string.Join(", ", pendingMigrations));

                throw new InvalidOperationException(
                    $"Database schema drift detected. Application cannot start with {pendingMigrations.Count()} pending migrations.");
            }

            // Fail-fast: auth session/refresh schema must exist before login pipeline can issue tokens.
            await VerifyCriticalAuthSchemaAsync(context);

            await VerifyCriticalCatalogSchemaAsync(context);
            await VerifyCriticalTseSchemaAsync(context);

            // The default SuperAdmin is attached to the demo "dev" tenant and the demo categories use the "platform"
            // sentinel, so both rows must exist before any user or demo seed. A fresh database has neither
            // (the migrations that created them were squashed). Insert-only; never touches existing rows.
            await SystemTenantBootstrapSeed.EnsureAsync(context, webEnv);

            var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            await RoleSeedData.SeedRolesAsync(roleManager);
            var tenantMembershipProvisioner = serviceProvider.GetRequiredService<IUserTenantMembershipProvisioner>();
            await UserSeedData.SeedUsersAsync(userManager, tenantMembershipProvisioner, webEnv);

            var userSeedLogger = serviceProvider.GetRequiredService<ILoggerFactory>()
                .CreateLogger("KasseAPI_Final.Data.UserSeedData");
            await UserSeedData.WarnIfDefaultSeedUsersExistInProductionAsync(
                userManager,
                webEnv,
                userSeedLogger);
            await DemoTenantAdminSeed.SeedAsync(context, userManager, tenantMembershipProvisioner, webEnv);
            await DoctorProfileDemoSeed.SeedAsync(context, userManager, tenantMembershipProvisioner, webEnv);
            await AddDemoData.AddDemoDataAsync(context);

            if (webEnv.IsDevelopment())
            {
                var membershipHealLogger = serviceProvider.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("KasseAPI_Final.Data.UserTenantMembershipHealSeed");
                await UserTenantMembershipHealSeed.HealLegacyDefaultAlongsideDemoTenantsAsync(
                    context,
                    webEnv,
                    membershipHealLogger);
            }

            context = serviceProvider.GetRequiredService<AppDbContext>();
            await SeedData.SeedProductsAsync(context);
            await CustomerSeedData.SeedGuestCustomerAsync(context);

            if (webEnv.IsDevelopment())
            {
                var cashRegisterLogger = serviceProvider.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("KasseAPI_Final.Data.CashRegisterBootstrapSeed");
                await CashRegisterBootstrapSeed.EnsureMinimalOperationalCashRegisterWhenTableEmptyAsync(
                    context,
                    cashRegisterLogger);
                var devCatalog = await DevTenantSeeder.SeedAsync(context);
                await DevTenantSeeder.SeedKitchenDemoUserAsync(
                    context,
                    userManager,
                    tenantMembershipProvisioner);
                await DevTenantSeeder.SeedPosDemoStaffAsync(
                    context,
                    userManager,
                    tenantMembershipProvisioner);
                await DevTenantSeeder.AlignDemoUserEmailsAsync(context, userManager);
                await DevTenantSeeder.PruneDevelopmentDemoUsersAsync(context, userManager);
                await DevTenantSeeder.AssignDemoCashRegistersAsync(context);
                startupLogger.LogInformation(
                    "Dev tenant catalog isolation: removed {ForeignCategories} categories and {ForeignProducts} products on dev; generic categories {GenericCategories}, products {GenericProducts}; payment-protected products {Protected}; seeded {Tenants} tenants.",
                    devCatalog.ForeignCategoriesRemoved,
                    devCatalog.ForeignProductsRemoved,
                    devCatalog.GenericCategoriesRemoved,
                    devCatalog.GenericProductsRemoved,
                    devCatalog.PaymentProtectedProducts,
                    devCatalog.TenantsSeeded);
            }

            Console.WriteLine("Database seeding completed successfully");

            if (!OpenApiExportMode.IsEnabled)
            {
                using var auditScope = serviceProvider.GetRequiredService<IServiceScopeFactory>().CreateScope();
                var auditDb = auditScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var auditLogger = auditScope.ServiceProvider.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("KasseAPI_Final.Configuration.TseBreakGlassStartupAudit");
                var configuration = auditScope.ServiceProvider.GetRequiredService<IConfiguration>();
                await TseBreakGlassStartupAudit.WriteAsync(auditDb, auditLogger, configuration, CancellationToken.None)
                    .ConfigureAwait(false);
                TseBreakGlassStartupAudit.PublishGauge(configuration);
            }
        }

        private static async Task<bool> TableExistsAsync(AppDbContext db, string tableName)
        {
            var conn = db.Database.GetDbConnection();
            if (conn.State != System.Data.ConnectionState.Open)
                await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "select to_regclass(@t) is not null";
            var p = cmd.CreateParameter();
            p.ParameterName = "@t";
            p.Value = tableName;
            cmd.Parameters.Add(p);
            var result = await cmd.ExecuteScalarAsync();
            return result is bool b && b;
        }

        private static async Task<bool> ColumnExistsAsync(AppDbContext db, string table, string column)
        {
            var conn = db.Database.GetDbConnection();
            if (conn.State != System.Data.ConnectionState.Open)
                await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT EXISTS (
                    SELECT 1
                    FROM information_schema.columns
                    WHERE table_schema = 'public'
                      AND table_name = @table
                      AND column_name = @column
                )
                """;
            var tableParam = cmd.CreateParameter();
            tableParam.ParameterName = "@table";
            tableParam.Value = table;
            cmd.Parameters.Add(tableParam);
            var columnParam = cmd.CreateParameter();
            columnParam.ParameterName = "@column";
            columnParam.Value = column;
            cmd.Parameters.Add(columnParam);
            var result = await cmd.ExecuteScalarAsync();
            return result is bool b && b;
        }

        private static async Task VerifyCriticalAuthSchemaAsync(AppDbContext context)
        {
            var hasAuthSessions = await TableExistsAsync(context, "public.auth_sessions");
            var hasRefreshTokens = await TableExistsAsync(context, "public.refresh_tokens");

            if (hasAuthSessions && hasRefreshTokens)
                return;

            var conn = context.Database.GetDbConnection().ConnectionString ?? "(empty)";
            var safeConn = System.Text.RegularExpressions.Regex.Replace(conn, @"Password=[^;]*", "Password=***");
            throw new InvalidOperationException(
                $"Critical auth schema missing. auth_sessions={hasAuthSessions}, refresh_tokens={hasRefreshTokens}. " +
                $"Connection={safeConn}. Ensure migration 'AddAuthSessionsAndRefreshTokens' is applied to the active database.");
        }

        /// <summary>
        /// Ensures recent catalog migrations were applied to the same database the API uses (demo import / admin products).
        /// </summary>
        private static async Task VerifyCriticalCatalogSchemaAsync(AppDbContext context)
        {
            var hasCategoryFiscal = await ColumnExistsAsync(context, "categories", "fiscal_category");
            var hasCategoryKey = await ColumnExistsAsync(context, "categories", "category_key");
            var hasProductNameDe = await ColumnExistsAsync(context, "products", "name_de");

            if (hasCategoryFiscal && hasCategoryKey && hasProductNameDe)
                return;

            var conn = context.Database.GetDbConnection().ConnectionString ?? "(empty)";
            var safeConn = System.Text.RegularExpressions.Regex.Replace(conn, @"Password=[^;]*", "Password=***");
            throw new InvalidOperationException(
                "Critical catalog schema missing. " +
                $"categories.fiscal_category={hasCategoryFiscal}, categories.category_key={hasCategoryKey}, products.name_de={hasProductNameDe}. " +
                $"Connection={safeConn}. From the backend folder run: dotnet ef database update --project KasseAPI_Final.csproj");
        }

        /// <summary>
        /// TSE health samples must include <c>response_time_ms</c> (SLA / trend jobs). Fail fast if the
        /// ghost migration was skipped while later snapshot migrations were already applied.
        /// </summary>
        private static async Task VerifyCriticalTseSchemaAsync(AppDbContext context)
        {
            if (await ColumnExistsAsync(context, "tse_device_health_samples", "response_time_ms"))
                return;

            var conn = context.Database.GetDbConnection().ConnectionString ?? "(empty)";
            var safeConn = System.Text.RegularExpressions.Regex.Replace(conn, @"Password=[^;]*", "Password=***");
            throw new InvalidOperationException(
                "Critical TSE schema missing: tse_device_health_samples.response_time_ms. " +
                $"Connection={safeConn}. From the backend folder run: dotnet ef database update --project KasseAPI_Final.csproj");
        }
    }
}
