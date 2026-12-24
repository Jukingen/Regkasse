using KasseAPI_Final.Data;
using KasseAPI_Final.Middleware;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Tenancy;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

[Collection("CoreMetrics")]
public sealed class TenantResolutionMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_Development_DevHeader_BindsDevTenant()
    {
        await using var db = CreateContext();
        TenantTestDoubles.EnsurePlatformTenant(db);
        db.Tenants.Add(new Tenant
        {
            Id = DemoTenantIds.Dev,
            Name = "Development",
            Slug = "dev",
            Status = TenantStatuses.Active,
            IsActive = true,
        });
        await db.SaveChangesAsync();

        var accessor = new CurrentTenantAccessor();
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Development);

        var tenantContextService = new TenantContextService(
            db,
            accessor,
            environment.Object,
            Mock.Of<KasseAPI_Final.Services.Tenancy.ITenantDomainService>(),
            NullLogger<TenantContextService>.Instance);

        var httpContextAccessor = new HttpContextAccessor();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[SubdomainTenantProvider.DevTenantHeaderName] = "dev";
        httpContextAccessor.HttpContext = httpContext;

        var currentTenantService = new CurrentTenantService(tenantContextService, httpContextAccessor, environment.Object);
        var middleware = new TenantResolutionMiddleware(
            _ => Task.CompletedTask,
            environment.Object,
            NullLogger<TenantResolutionMiddleware>.Instance);

        await middleware.InvokeAsync(httpContext, currentTenantService, accessor);

        Assert.Equal(DemoTenantIds.Dev, accessor.TenantId);
    }

    [Fact]
    public async Task InvokeAsync_Development_NoDevHeader_UsesHostSlug()
    {
        await using var db = CreateContext();
        TenantTestDoubles.EnsurePlatformTenant(db);
        db.Tenants.Add(new Tenant
        {
            Id = DemoTenantIds.Dev,
            Name = "Development",
            Slug = "dev",
            Status = TenantStatuses.Active,
            IsActive = true,
        });
        await db.SaveChangesAsync();

        var accessor = new CurrentTenantAccessor();
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Development);

        var tenantContextService = new TenantContextService(
            db,
            accessor,
            environment.Object,
            Mock.Of<KasseAPI_Final.Services.Tenancy.ITenantDomainService>(),
            NullLogger<TenantContextService>.Instance);

        var httpContextAccessor = new HttpContextAccessor();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString("localhost");
        httpContextAccessor.HttpContext = httpContext;

        var currentTenantService = new CurrentTenantService(tenantContextService, httpContextAccessor, environment.Object);
        var middleware = new TenantResolutionMiddleware(
            _ => Task.CompletedTask,
            environment.Object,
            NullLogger<TenantResolutionMiddleware>.Instance);

        await middleware.InvokeAsync(httpContext, currentTenantService, accessor);

        // Development: localhost/admin host remaps to seeded `dev` (not platform).
        Assert.Equal(DemoTenantIds.Dev, accessor.TenantId);
    }

    [Fact]
    public async Task InvokeAsync_Development_CafeAliasHeader_RemapsToDev()
    {
        await using var db = CreateContext();
        TenantTestDoubles.EnsurePlatformTenant(db);
        db.Tenants.Add(new Tenant
        {
            Id = DemoTenantIds.Dev,
            Name = "Development",
            Slug = "dev",
            Status = TenantStatuses.Active,
            IsActive = true,
        });
        await db.SaveChangesAsync();

        var accessor = new CurrentTenantAccessor();
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Development);

        var tenantContextService = new TenantContextService(
            db,
            accessor,
            environment.Object,
            Mock.Of<KasseAPI_Final.Services.Tenancy.ITenantDomainService>(),
            NullLogger<TenantContextService>.Instance);

        var httpContextAccessor = new HttpContextAccessor();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[SubdomainTenantProvider.DevTenantHeaderName] = "cafe";
        httpContextAccessor.HttpContext = httpContext;

        var currentTenantService = new CurrentTenantService(tenantContextService, httpContextAccessor, environment.Object);
        var middleware = new TenantResolutionMiddleware(
            _ => Task.CompletedTask,
            environment.Object,
            NullLogger<TenantResolutionMiddleware>.Instance);

        await middleware.InvokeAsync(httpContext, currentTenantService, accessor);

        Assert.Equal(DemoTenantIds.Dev, accessor.TenantId);
    }

    [Fact]
    public async Task InvokeAsync_Production_ApiHost_LeavesAmbientTenantUnset()
    {
        await using var db = CreateContext();
        TenantTestDoubles.EnsurePlatformTenant(db);
        await db.SaveChangesAsync();

        var accessor = new CurrentTenantAccessor { TenantId = Guid.NewGuid() };
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

        var tenantContextService = new TenantContextService(
            db,
            accessor,
            environment.Object,
            Mock.Of<KasseAPI_Final.Services.Tenancy.ITenantDomainService>(),
            NullLogger<TenantContextService>.Instance);

        var httpContextAccessor = new HttpContextAccessor();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString("api.regkasse.at");
        httpContext.Request.Headers[SubdomainTenantProvider.DevTenantHeaderName] = "dev";
        httpContextAccessor.HttpContext = httpContext;

        // Pre-set ambient must be cleared on platform-host skip (no JWT yet).
        accessor.TenantId = Guid.NewGuid();

        var currentTenantService = new CurrentTenantService(tenantContextService, httpContextAccessor, environment.Object);
        var middleware = new TenantResolutionMiddleware(
            _ => Task.CompletedTask,
            environment.Object,
            NullLogger<TenantResolutionMiddleware>.Instance);

        await middleware.InvokeAsync(httpContext, currentTenantService, accessor);

        Assert.Null(accessor.TenantId);
    }

    [Fact]
    public async Task InvokeAsync_Production_MandantSubdomain_BindsFromHost()
    {
        await using var db = CreateContext();
        TenantTestDoubles.EnsurePlatformTenant(db);
        db.Tenants.Add(new Tenant
        {
            Id = DemoTenantIds.Dev,
            Name = "Development",
            Slug = "dev",
            Status = TenantStatuses.Active,
            IsActive = true,
        });
        await db.SaveChangesAsync();

        var accessor = new CurrentTenantAccessor();
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

        var tenantContextService = new TenantContextService(
            db,
            accessor,
            environment.Object,
            Mock.Of<KasseAPI_Final.Services.Tenancy.ITenantDomainService>(),
            NullLogger<TenantContextService>.Instance);

        var httpContextAccessor = new HttpContextAccessor();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString("dev.regkasse.at");
        httpContextAccessor.HttpContext = httpContext;

        var currentTenantService = new CurrentTenantService(tenantContextService, httpContextAccessor, environment.Object);
        var middleware = new TenantResolutionMiddleware(
            _ => Task.CompletedTask,
            environment.Object,
            NullLogger<TenantResolutionMiddleware>.Instance);

        await middleware.InvokeAsync(httpContext, currentTenantService, accessor);

        Assert.Equal(DemoTenantIds.Dev, accessor.TenantId);
    }

    [Fact]
    public async Task InvokeAsync_Production_QueryTenant_IsIgnoredAndLeavesAmbientUnsetOnApiHost()
    {
        await using var db = CreateContext();
        TenantTestDoubles.EnsurePlatformTenant(db);
        await db.SaveChangesAsync();

        var accessor = new CurrentTenantAccessor { TenantId = Guid.NewGuid() };
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

        var tenantContextService = new TenantContextService(
            db,
            accessor,
            environment.Object,
            Mock.Of<KasseAPI_Final.Services.Tenancy.ITenantDomainService>(),
            NullLogger<TenantContextService>.Instance);

        var httpContextAccessor = new HttpContextAccessor();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString("api.regkasse.at");
        httpContext.Request.QueryString = new QueryString("?tenant=dev");
        httpContextAccessor.HttpContext = httpContext;

        var currentTenantService = new CurrentTenantService(tenantContextService, httpContextAccessor, environment.Object);
        var middleware = new TenantResolutionMiddleware(
            _ => Task.CompletedTask,
            environment.Object,
            NullLogger<TenantResolutionMiddleware>.Instance);

        await middleware.InvokeAsync(httpContext, currentTenantService, accessor);

        // Query must not bind tenant in Production; platform host clears ambient.
        Assert.Null(accessor.TenantId);
    }

    [Fact]
    public async Task Invoke_Production_QueryTenant_IncrementsCounterAndDoesNotBind()
    {
        await using var db = CreateContext();
        TenantTestDoubles.EnsurePlatformTenant(db);
        await db.SaveChangesAsync();

        var accessor = new CurrentTenantAccessor { TenantId = Guid.NewGuid() };
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);
        var logger = new CapturingLogger();
        var before = CoreMetrics.TenantQueryParamProductionTotal.Value;

        var middleware = CreateMiddleware(environment.Object, logger);
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString("api.regkasse.at");
        httpContext.Request.QueryString = new QueryString("?tenant=foo");

        await middleware.InvokeAsync(httpContext, CreateCurrentTenant(db, accessor, environment.Object, httpContext), accessor);

        Assert.Equal(before + 1, CoreMetrics.TenantQueryParamProductionTotal.Value);
        Assert.Null(accessor.TenantId);
        var warning = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Equal(71061, warning.EventId.Id);
        Assert.Equal("TenantQueryParamIgnoredInProduction", warning.EventId.Name);
        Assert.Contains("foo", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("password", warning.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Invoke_Development_QueryTenant_BindsAndDoesNotIncrementCounter()
    {
        var fooId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        await using var db = CreateContext();
        TenantTestDoubles.EnsurePlatformTenant(db);
        db.Tenants.Add(new Tenant
        {
            Id = fooId,
            Name = "Foo",
            Slug = "foo",
            Status = TenantStatuses.Active,
            IsActive = true,
        });
        await db.SaveChangesAsync();

        var accessor = new CurrentTenantAccessor();
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Development);
        var before = CoreMetrics.TenantQueryParamProductionTotal.Value;

        var httpContext = new DefaultHttpContext();
        httpContext.Request.QueryString = new QueryString("?tenant=foo");
        var middleware = CreateMiddleware(environment.Object, NullLogger<TenantResolutionMiddleware>.Instance);

        await middleware.InvokeAsync(httpContext, CreateCurrentTenant(db, accessor, environment.Object, httpContext), accessor);

        Assert.Equal(fooId, accessor.TenantId);
        Assert.Equal(before, CoreMetrics.TenantQueryParamProductionTotal.Value);
    }

    [Fact]
    public async Task Invoke_Production_NoQueryTenant_CounterUnchanged()
    {
        await using var db = CreateContext();
        TenantTestDoubles.EnsurePlatformTenant(db);
        await db.SaveChangesAsync();

        var accessor = new CurrentTenantAccessor { TenantId = Guid.NewGuid() };
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);
        var before = CoreMetrics.TenantQueryParamProductionTotal.Value;

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString("api.regkasse.at");
        var middleware = CreateMiddleware(environment.Object, NullLogger<TenantResolutionMiddleware>.Instance);

        await middleware.InvokeAsync(httpContext, CreateCurrentTenant(db, accessor, environment.Object, httpContext), accessor);

        Assert.Equal(before, CoreMetrics.TenantQueryParamProductionTotal.Value);
        Assert.Null(accessor.TenantId);
    }

    private static TenantResolutionMiddleware CreateMiddleware(
        IWebHostEnvironment environment,
        ILogger<TenantResolutionMiddleware> logger) =>
        new(_ => Task.CompletedTask, environment, logger);

    private static CurrentTenantService CreateCurrentTenant(
        AppDbContext db,
        CurrentTenantAccessor accessor,
        IWebHostEnvironment environment,
        HttpContext httpContext)
    {
        var tenantContextService = new TenantContextService(
            db,
            accessor,
            environment,
            Mock.Of<ITenantDomainService>(),
            NullLogger<TenantContextService>.Instance);
        var httpContextAccessor = new HttpContextAccessor { HttpContext = httpContext };
        return new CurrentTenantService(tenantContextService, httpContextAccessor, environment);
    }

    private sealed class CapturingLogger : ILogger<TenantResolutionMiddleware>
    {
        public List<(LogLevel Level, EventId EventId, string Message)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => Empty.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, eventId, formatter(state, exception)));

        private sealed class Empty : IDisposable
        {
            public static readonly Empty Instance = new();
            public void Dispose()
            {
            }
        }
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"TenantResolutionMiddleware_{Guid.NewGuid()}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
    }
}
