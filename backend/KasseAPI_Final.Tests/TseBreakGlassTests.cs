using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Constants;
using KasseAPI_Final.Services.Tse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class TseBreakGlassTests
{
    private static IConfiguration Config(params (string Key, string? Value)[] pairs) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(pairs.ToDictionary(p => p.Key, p => p.Value))
            .Build();

    private static IHostEnvironment Env(string name)
    {
        var env = new Mock<IHostEnvironment>();
        env.Setup(e => e.EnvironmentName).Returns(name);
        return env.Object;
    }

    private static TseProductionOptionsValidator CreateValidator(IConfiguration? configuration = null) =>
        new(
            Env(Environments.Production),
            configuration ?? Config(("RKSV:Mode", "Production"), ("RKSV:TseMode", "Real")),
            NullLogger<TseProductionOptionsValidator>.Instance);

    private static TseOptions UnsafeOptions() => new()
    {
        TseMode = "Demo",
        Mode = "Fake",
        Provider = "soft",
        AllowUnsafeFiscalModesInProduction = true,
    };

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"TseBreakGlass_{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
    }

    [Fact]
    public void Validate_Production_EscapeHatchWithoutAcknowledgment_Fails()
    {
        var r = CreateValidator().Validate(null, UnsafeOptions());
        Assert.True(r.Failed);
        Assert.Contains("BreakGlassAcknowledgedBy", r.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_Production_EscapeHatchWithAcknowledgment_Succeeds()
    {
        var config = Config(
            ("RKSV:Mode", "Production"),
            ("RKSV:TseMode", "Real"),
            (TseBreakGlassStartupAudit.AcknowledgedByKey, "ops@regkasse.at"));
        var r = CreateValidator(config).Validate(null, UnsafeOptions());
        Assert.False(r.Failed);
    }

    [Fact]
    public void Validate_Production_EscapeHatchFalse_StillFails()
    {
        var opts = UnsafeOptions();
        opts.AllowUnsafeFiscalModesInProduction = false;
        var config = Config(
            ("RKSV:Mode", "Production"),
            ("RKSV:TseMode", "Real"),
            (TseBreakGlassStartupAudit.AcknowledgedByKey, "ops@regkasse.at"));
        var r = CreateValidator(config).Validate(null, opts);
        Assert.True(r.Failed);
        Assert.Contains("Tse:TseMode", r.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteAsync_WhenBothFlagsSet_InsertsAuditRow()
    {
        await using var db = CreateDb();
        var config = Config(
            (TseBreakGlassStartupAudit.AllowUnsafeKey, "true"),
            (TseBreakGlassStartupAudit.AcknowledgedByKey, "ops@regkasse.at"));

        await TseBreakGlassStartupAudit.WriteAsync(
            db,
            NullLogger.Instance,
            config,
            CancellationToken.None);

        var row = await db.AuditLogs.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(AuditEventType.TseBreakGlassActivated, row.ActionType);
        Assert.Contains("ops@regkasse.at", row.Metadata, StringComparison.Ordinal);
        Assert.Contains("enabledAtUtc", row.Metadata, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteAsync_WhenOnlyEscapeHatchSet_DoesNotInsert()
    {
        await using var db = CreateDb();
        var config = Config((TseBreakGlassStartupAudit.AllowUnsafeKey, "true"));

        await TseBreakGlassStartupAudit.WriteAsync(
            db,
            NullLogger.Instance,
            config,
            CancellationToken.None);

        Assert.Equal(0, await db.AuditLogs.IgnoreQueryFilters().CountAsync());
    }
}
