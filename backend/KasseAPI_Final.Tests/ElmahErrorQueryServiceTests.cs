using KasseAPI_Final.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// PostgreSQL proofs for Elmah list search, statusCode filter, and pagination.
/// </summary>
[Collection("PostgreSqlReplay")]
[Trait("Category", "PostgreSql")]
public sealed class ElmahErrorQueryServiceTests
{
    private readonly PostgreSqlReplayFixture _fixture;

    public ElmahErrorQueryServiceTests(PostgreSqlReplayFixture fixture) =>
        _fixture = fixture;

    [SkippableFact]
    public async Task ListAsync_FiltersBySearchAndStatusCode_AndPaginates()
    {
        Skip.IfNot(_fixture.HasDatabase, _fixture.SkipReason);

        var application = "ElmahQueryTest-" + Guid.NewGuid().ToString("N")[..12];
        await using var connection = new NpgsqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        await EnsureElmahTableAsync(connection);

        try
        {
            await InsertAsync(connection, application, "host-a", "InvalidOperationException", "Auth", "login failed for cashier", "cashier1", 401);
            await InsertAsync(connection, application, "host-b", "TimeoutException", "Payment", "payment timeout", "manager1", 500);
            await InsertAsync(connection, application, "host-c", "InvalidOperationException", "Cart", "cart restore failed", "cashier1", 500);

            var sut = CreateSut(_fixture.ConnectionString);

            var searchHits = await sut.ListAsync(application, 1, 20, "cashier", null);
            Assert.Equal(2, searchHits.TotalCount);
            Assert.Equal(2, searchHits.Items.Count);
            Assert.All(searchHits.Items, row => Assert.Contains("cashier", (row.Message + row.User), StringComparison.OrdinalIgnoreCase));

            var statusHits = await sut.ListAsync(application, 1, 20, null, 500);
            Assert.Equal(2, statusHits.TotalCount);
            Assert.All(statusHits.Items, row => Assert.Equal(500, row.StatusCode));

            var combined = await sut.ListAsync(application, 1, 20, "cart", 500);
            Assert.Equal(1, combined.TotalCount);
            Assert.Equal("cart restore failed", Assert.Single(combined.Items).Message);

            var page1 = await sut.ListAsync(application, 1, 2, null, null);
            var page2 = await sut.ListAsync(application, 2, 2, null, null);
            Assert.Equal(3, page1.TotalCount);
            Assert.Equal(2, page1.Items.Count);
            Assert.Single(page2.Items);
            Assert.Empty(page1.Items.Select(i => i.ErrorId).Intersect(page2.Items.Select(i => i.ErrorId)));
        }
        finally
        {
            await using var cleanup = new NpgsqlCommand(
                "DELETE FROM elmah_error WHERE application = @application",
                connection);
            cleanup.Parameters.AddWithValue("application", application);
            await cleanup.ExecuteNonQueryAsync();
        }
    }

    private static ElmahErrorQueryService CreateSut(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString,
            })
            .Build();
        return new ElmahErrorQueryService(configuration, NullLogger<ElmahErrorQueryService>.Instance);
    }

    private static async Task EnsureElmahTableAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(
            """
            CREATE SEQUENCE IF NOT EXISTS elmah_error_sequence;
            CREATE TABLE IF NOT EXISTS elmah_error
            (
                errorid UUID NOT NULL,
                application VARCHAR(60) NOT NULL,
                host VARCHAR(50) NOT NULL,
                type VARCHAR(100) NOT NULL,
                source VARCHAR(60) NOT NULL,
                message VARCHAR(500) NOT NULL,
                "User" text NULL,
                statuscode INT NOT NULL,
                timeutc TIMESTAMP NOT NULL,
                sequence INT NOT NULL DEFAULT NEXTVAL('elmah_error_sequence'),
                allxml TEXT NOT NULL,
                CONSTRAINT pk_elmah_error PRIMARY KEY (errorid)
            );
            """,
            connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task InsertAsync(
        NpgsqlConnection connection,
        string application,
        string host,
        string type,
        string source,
        string message,
        string user,
        int statusCode)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO elmah_error (errorid, application, host, type, source, message, "User", statuscode, timeutc, sequence, allxml)
            VALUES (@errorid, @application, @host, @type, @source, @message, @user, @statuscode, @timeutc, NEXTVAL('elmah_error_sequence'), @allxml)
            """,
            connection);
        command.Parameters.AddWithValue("errorid", Guid.NewGuid());
        command.Parameters.AddWithValue("application", application);
        command.Parameters.AddWithValue("host", host);
        command.Parameters.AddWithValue("type", type);
        command.Parameters.AddWithValue("source", source);
        command.Parameters.AddWithValue("message", message);
        command.Parameters.AddWithValue("user", user);
        command.Parameters.AddWithValue("statuscode", statusCode);
        command.Parameters.AddWithValue("timeutc", DateTime.UtcNow);
        command.Parameters.AddWithValue("allxml", "<error />");
        await command.ExecuteNonQueryAsync();
    }
}
