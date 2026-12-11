using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class UserTableLayoutModelTests
{
    [Fact]
    public void Unique_index_covers_tenant_user_and_pos_table()
    {
        using var db = CreateContext();
        var entity = db.Model.FindEntityType(typeof(UserTableLayout));
        Assert.NotNull(entity);

        var unique = entity!.GetIndexes().Single(index =>
            index.IsUnique
            && index.Properties.Select(property => property.Name).SequenceEqual(
                [nameof(UserTableLayout.TenantId), nameof(UserTableLayout.UserId), nameof(UserTableLayout.PosTableId)]));

        Assert.Equal("ux_user_table_layouts_tenant_user_table", unique.GetDatabaseName());
    }

    [Fact]
    public void PosTable_foreign_key_cascades()
    {
        using var db = CreateContext();
        var entity = db.Model.FindEntityType(typeof(UserTableLayout));
        var foreignKey = entity!.GetForeignKeys()
            .Single(key => key.PrincipalEntityType.ClrType == typeof(PosTable));

        Assert.Equal(DeleteBehavior.Cascade, foreignKey.DeleteBehavior);
    }

    [Fact]
    public void Tenant_query_filter_is_applied()
    {
        using var db = CreateContext();
        var entity = db.Model.FindEntityType(typeof(UserTableLayout));
        Assert.NotNull(entity!.GetQueryFilter());
    }

    [Fact]
    public void Geometry_check_requires_all_four_or_none_and_size_range()
    {
        var migration = File.ReadAllText(FindMigration());
        Assert.Contains("CK_user_table_layouts_geometry", migration, StringComparison.Ordinal);
        Assert.Contains(
            "(x IS NULL AND y IS NULL AND width IS NULL AND height IS NULL) OR (x IS NOT NULL AND y IS NOT NULL AND width IS NOT NULL AND height IS NOT NULL AND width >= 44 AND width <= 400 AND height >= 44 AND height <= 400)",
            migration,
            StringComparison.Ordinal);
    }

    private static string FindMigration()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var match = Directory.EnumerateFiles(dir.FullName, "*AddUserTableLayouts.cs", SearchOption.AllDirectories)
                .FirstOrDefault(path => path.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
            if (match != null)
                return match;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("AddUserTableLayouts migration was not found.");
    }

    [SkippableFact]
    public async Task Geometry_check_rejects_partial_and_undersized_rows()
    {
        PostgreSqlContainer? container = null;
        try
        {
            container = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
            await container.StartAsync();
        }
        catch (Exception ex)
        {
            Skip.If(true, "Docker/Testcontainers unavailable: " + ex.Message);
            return;
        }

        await using (container)
        {
            await using var connection = new NpgsqlConnection(container.GetConnectionString());
            await connection.OpenAsync();
            await using (var create = connection.CreateCommand())
            {
                create.CommandText = """
                    CREATE TABLE user_table_layouts (
                        x int NULL,
                        y int NULL,
                        width int NULL,
                        height int NULL,
                        CONSTRAINT "CK_user_table_layouts_geometry" CHECK (
                            (x IS NULL AND y IS NULL AND width IS NULL AND height IS NULL)
                            OR (x IS NOT NULL AND y IS NOT NULL AND width IS NOT NULL AND height IS NOT NULL
                                AND width >= 44 AND width <= 400 AND height >= 44 AND height <= 400)
                        )
                    );
                    """;
                await create.ExecuteNonQueryAsync();
            }

            await AssertRejects(connection, "INSERT INTO user_table_layouts (x, y, width, height) VALUES (1, NULL, NULL, NULL)");
            await AssertRejects(connection, "INSERT INTO user_table_layouts (x, y, width, height) VALUES (0, 0, 43, 80)");
            await AssertAccepts(connection, "INSERT INTO user_table_layouts (x, y, width, height) VALUES (NULL, NULL, NULL, NULL)");
            await AssertAccepts(connection, "INSERT INTO user_table_layouts (x, y, width, height) VALUES (0, 0, 44, 80)");
        }
    }

    private static async Task AssertRejects(NpgsqlConnection connection, string sql)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        });
        Assert.Equal("23514", exception.SqlState);
    }

    private static async Task AssertAccepts(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"UserTableLayout_{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(options, new TenantTestDoubles.MutableTenantAccessor(Guid.NewGuid()));
    }
}
