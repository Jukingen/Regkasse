using System.Security.Claims;
using System.Text;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Middleware;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.FinanzOnlineIntegration;
using KasseAPI_Final.Services.Tenancy;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

[Collection("CoreMetrics")]
public sealed class ObservabilityMetricsTests
{
    [Fact]
    public async Task TenantHostMismatch_IncrementsOnceAndKeeps403Body()
    {
        var jwtTenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var hostTenant = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var before = CoreMetrics.TenantHostMismatchTotal.Value;
        var (status, body, nextCalled) = await InvokeHostMatchAsync(jwtTenant, hostTenant, requireHostMatch: true);

        Assert.Equal(before + 1, CoreMetrics.TenantHostMismatchTotal.Value);
        Assert.Equal(StatusCodes.Status403Forbidden, status);
        Assert.Contains("TENANT_HOST_MISMATCH", body, StringComparison.Ordinal);
        Assert.False(nextCalled);
    }

    [Fact]
    public async Task TenantHostMismatch_DoesNotIncrementWhenTenantsMatch()
    {
        var tenant = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var before = CoreMetrics.TenantHostMismatchTotal.Value;
        var (status, _, nextCalled) = await InvokeHostMatchAsync(tenant, tenant, requireHostMatch: true);

        Assert.Equal(before, CoreMetrics.TenantHostMismatchTotal.Value);
        Assert.NotEqual(StatusCodes.Status403Forbidden, status);
        Assert.True(nextCalled);
    }

    [Fact]
    public async Task FinanzOnlineOutboxPending_SetsGaugeToPendingCount()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"FonPending_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        await using var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
        db.FinanzOnlineOutboxMessages.Add(Outbox("Pending"));
        db.FinanzOnlineOutboxMessages.Add(Outbox("Pending"));
        db.FinanzOnlineOutboxMessages.Add(Outbox(FinanzOnlineOutboxStatuses.ProtocolSuccess));
        await db.SaveChangesAsync();

        await FinanzOnlineOutboxHostedService.PublishPendingGaugeAsync(db, CancellationToken.None);

        Assert.Equal(2, CoreMetrics.FinanzOnlineOutboxPending.Value);
    }

    [Fact]
    public void NtpClockOffset_SetsAbsoluteSeconds()
    {
        var status = new NtpTimeSyncStatus(
            NullLogger<NtpTimeSyncStatus>.Instance,
            Mock.Of<IHostEnvironment>(),
            Mock.Of<IOptionsMonitor<DevelopmentOptions>>(),
            Mock.Of<IDevelopmentModeService>());
        var now = DateTime.UtcNow;

        status.RecordSynchronizationAttempt(now, now, now.AddSeconds(-7.25), -7.25, true, null);

        Assert.Equal(7.25, CoreMetrics.NtpClockOffsetSeconds.Value, precision: 3);
    }

    [Fact]
    public void TseBreakGlass_SetsGaugeOnlyWhenBothFlagsSet()
    {
        TseBreakGlassStartupAudit.PublishGauge(Config(
            (TseBreakGlassStartupAudit.AllowUnsafeKey, "true"),
            (TseBreakGlassStartupAudit.AcknowledgedByKey, "ops@regkasse.at")));
        Assert.Equal(1, CoreMetrics.TseBreakGlassActive.Value);

        TseBreakGlassStartupAudit.PublishGauge(Config(
            (TseBreakGlassStartupAudit.AllowUnsafeKey, "true")));
        Assert.Equal(0, CoreMetrics.TseBreakGlassActive.Value);

        TseBreakGlassStartupAudit.PublishGauge(Config(
            (TseBreakGlassStartupAudit.AcknowledgedByKey, "ops@regkasse.at")));
        Assert.Equal(0, CoreMetrics.TseBreakGlassActive.Value);
    }

    private static async Task<(int Status, string Body, bool NextCalled)> InvokeHostMatchAsync(
        Guid jwtTenant,
        Guid hostTenant,
        bool requireHostMatch)
    {
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);
        var nextCalled = false;
        var middleware = new TenantContextMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, environment.Object);

        var tenantContext = new Mock<ITenantContextService>();
        tenantContext
            .Setup(s => s.TryResolveHostBoundTenantIdAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(hostTenant);
        tenantContext
            .Setup(s => s.ApplyAuthenticatedTenantAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var httpContext = new DefaultHttpContext();
        httpContext.Response.Body = new MemoryStream();
        httpContext.Request.Host = new HostString("shop.regkasse.at");
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ScopeCheckService.TenantIdClaim, jwtTenant.ToString("D"))],
            authenticationType: "Test"));

        await middleware.InvokeAsync(
            httpContext,
            tenantContext.Object,
            new CurrentTenantAccessor(),
            Options.Create(new AuthOptions { RequireTenantHostMatch = requireHostMatch }),
            NullLogger<TenantContextMiddleware>.Instance);

        httpContext.Response.Body.Position = 0;
        var body = await new StreamReader(httpContext.Response.Body, Encoding.UTF8).ReadToEndAsync();
        return (httpContext.Response.StatusCode, body, nextCalled);
    }

    private static FinanzOnlineOutboxMessage Outbox(string status) => new()
    {
        AggregateType = "receipt",
        AggregateId = Guid.NewGuid(),
        MessageType = "beleg",
        BusinessKey = Guid.NewGuid().ToString("N"),
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        PayloadJson = "{}",
        PayloadHash = "hash",
        Status = status,
    };

    private static IConfiguration Config(params (string Key, string? Value)[] pairs) =>
        new ConfigurationBuilder().AddInMemoryCollection(pairs.ToDictionary(p => p.Key, p => p.Value)).Build();
}
