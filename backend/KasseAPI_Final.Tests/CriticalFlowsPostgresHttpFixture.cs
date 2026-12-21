using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Shared PostgreSQL + HTTP host for fiscal POS flows (payment signing, offline replay).
/// </summary>
public sealed class CriticalFlowsPostgresHttpFixture : IAsyncLifetime
{
    private readonly PostgreSqlReplayFixture _postgres = new();
    private CustomWebApplicationFactory? _factory;

    public bool HasDatabase => _postgres.HasDatabase;

    public string SkipReason => _postgres.SkipReason;

    public CustomWebApplicationFactory Factory =>
        _factory ?? throw new InvalidOperationException("PostgreSQL HTTP factory is not available: " + SkipReason);

    public async Task InitializeAsync()
    {
        await _postgres.InitializeAsync().ConfigureAwait(false);
        if (_postgres.HasDatabase)
            _factory = CustomWebApplicationFactory.CreatePostgreSql(_postgres.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
            await _factory.DisposeAsync().ConfigureAwait(false);
        await _postgres.DisposeAsync().ConfigureAwait(false);
    }
}
