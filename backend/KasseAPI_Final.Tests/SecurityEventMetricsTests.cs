using System.Net;
using System.Net.Http.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.PosPin;
using KasseAPI_Final.Tenancy;
using KasseAPI_Final.Tests.Integration;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Security audit events increment unlabeled Prometheus counters on <see cref="CoreMetrics"/>.
/// </summary>
[Collection("CoreMetrics")]
public sealed class SecurityEventMetricsTests
{
    private static readonly Guid PinTenantId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private const string PinUserId = "cashier-pin";

    [Fact]
    public async Task FailedPosPinVerify_IncrementsPosPinFailedTotal()
    {
        await using var db = CreatePinDb();
        var svc = CreatePinService(db);
        await svc.EnsureDefaultAsync(PinTenantId);

        var before = CoreMetrics.PosPinFailedTotal.Value;
        var fail = await svc.VerifyAsync(PinTenantId, PinUserId, "Cashier", "0000", "Nullbeleg", "127.0.0.1");

        Assert.False(fail.Ok);
        Assert.Equal(before + 1, CoreMetrics.PosPinFailedTotal.Value);
    }

    [Fact]
    public async Task SuccessfulPosPinVerify_DoesNotIncrementPosPinFailedTotal()
    {
        await using var db = CreatePinDb();
        var svc = CreatePinService(db);
        await svc.EnsureDefaultAsync(PinTenantId);

        var before = CoreMetrics.PosPinFailedTotal.Value;
        var ok = await svc.VerifyAsync(PinTenantId, PinUserId, "Cashier", "1034", "Monatsbeleg", "127.0.0.1");

        Assert.True(ok.Ok);
        Assert.Equal(before, CoreMetrics.PosPinFailedTotal.Value);
    }

    [Fact]
    public async Task RefreshTokenReuse_IncrementsRefreshTokenReuseDetectedTotal()
    {
        using var db = CreateRefreshDb();
        var audit = new Mock<IAuditLogService>();
        audit.Setup(a => a.LogSystemOperationAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()))
            .ReturnsAsync(new AuditLog());
        var service = new RefreshTokenService(
            db,
            Options.Create(new AuthOptions { AccessTokenLifetimeMinutes = 15, RefreshTokenLifetimeDays = 7 }),
            NullLogger<RefreshTokenService>.Instance,
            audit.Object);

        var login = await service.IssueLoginTokensAsync("u1", "admin", BuildAccessToken);
        var first = await service.RotateAsync(login.RefreshToken, BuildAccessToken);
        Assert.True(first.Success);

        var before = CoreMetrics.RefreshTokenReuseDetectedTotal.Value;
        var reuse = await service.RotateAsync(login.RefreshToken, BuildAccessToken);

        Assert.False(reuse.Success);
        Assert.True(reuse.ReuseDetected);
        Assert.Equal(before + 1, CoreMetrics.RefreshTokenReuseDetectedTotal.Value);
    }

    private static AppDbContext CreatePinDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"SecurityPin_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var db = new AppDbContext(options, new FixedTenantAccessor(PinTenantId));
        db.Tenants.Add(new Tenant
        {
            Id = PinTenantId,
            Name = "PIN Tenant",
            Slug = "pin-tenant",
            CreatedAt = DateTime.UtcNow,
            IsActive = true,
        });
        db.SaveChanges();
        return db;
    }

    private static PosPinService CreatePinService(AppDbContext db)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:SecretKey"] = "test-secret-key-at-least-32-characters-long!!",
                ["JwtSettings:Issuer"] = "KasseAPI-Test",
                ["JwtSettings:Audience"] = "KasseAPIUsers-Test",
            })
            .Build();
        var audit = new Mock<IAuditLogService>();
        audit.Setup(a => a.LogSystemOperationAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()))
            .ReturnsAsync(new AuditLog());

        return new PosPinService(
            db,
            audit.Object,
            new JwtAccessTokenIssuer(config),
            config,
            NullLogger<PosPinService>.Instance);
    }

    private static AppDbContext CreateRefreshDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"SecurityRefresh_{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
    }

    private static Task<string> BuildAccessToken(
        string userId,
        string jti,
        Guid sessionId,
        DateTime expiresAtUtc,
        string clientApp,
        string? persistedSessionTenantId = null) =>
        Task.FromResult($"{userId}:{jti}:{sessionId:N}:{expiresAtUtc:O}:{clientApp}:{persistedSessionTenantId ?? ""}");

    private sealed class FixedTenantAccessor(Guid? tenantId) : ICurrentTenantAccessor
    {
        public Guid? TenantId { get; set; } = tenantId;
        public string? TenantSlug { get; set; }
    }
}

/// <summary>
/// HTTP login failures increment <see cref="CoreMetrics.LoginFailedTotal"/>.
/// </summary>
[Collection("OpenApiExportWebHost")]
public sealed class SecurityEventLoginMetricsTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly HttpClient _client;

    public SecurityEventLoginMetricsTests(TestWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Login_InvalidCredentials_IncrementsLoginFailedTotal()
    {
        var before = CoreMetrics.LoginFailedTotal.Value;
        var response = await _client.PostAsJsonAsync("/api/Auth/login", new
        {
            loginIdentifier = "invalid@test.com",
            password = "wrongpassword",
            clientApp = "admin",
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(before + 1, CoreMetrics.LoginFailedTotal.Value);
    }

    [Fact]
    public async Task Login_ValidCredentials_DoesNotIncrementLoginFailedTotal()
    {
        var before = CoreMetrics.LoginFailedTotal.Value;
        var response = await _client.PostAsJsonAsync("/api/Auth/login", new
        {
            loginIdentifier = TestWebApplicationFactory.AdminEmail,
            password = TestWebApplicationFactory.AdminPassword,
            clientApp = "admin",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before, CoreMetrics.LoginFailedTotal.Value);
    }
}
