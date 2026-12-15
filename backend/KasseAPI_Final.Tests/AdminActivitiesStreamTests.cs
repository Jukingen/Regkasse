using System.Security.Claims;
using KasseAPI_Final.Controllers;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.Activity;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class AdminActivitiesStreamTests
{
    [Fact]
    public async Task Stream_WhenClientWriteIsCanceled_Returns499_AndDoesNotLogError()
    {
        var logger = new ListLogger<AdminActivitiesController>();
        var controller = CreateController(logger, new CancelOnWriteStream());

        await controller.Stream(CancellationToken.None);

        Assert.Equal(499, controller.Response.StatusCode);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Information);
        Assert.DoesNotContain(logger.Entries, entry => entry.Level >= LogLevel.Error);
    }

    [Fact]
    public async Task Stream_WhenWriteFails_StillReturns500()
    {
        var logger = new ListLogger<AdminActivitiesController>();
        var controller = CreateController(logger, new ThrowingStream());

        await controller.Stream(CancellationToken.None);

        Assert.Equal(StatusCodes.Status500InternalServerError, controller.Response.StatusCode);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error);
    }

    private static AdminActivitiesController CreateController(
        ILogger<AdminActivitiesController> logger,
        Stream body)
    {
        var tenantId = Guid.NewGuid();
        var activity = new Mock<IActivityEventService>();
        var config = new Mock<INotificationConfigService>();
        config
            .Setup(c => c.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NotificationConfig { InAppEnabled = true });
        var hub = new Mock<IActivityStreamHub>();
        hub
            .Setup(h => h.SubscribeAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(OneFrame());
        var resolver = new Mock<ISettingsTenantResolver>();
        resolver
            .Setup(r => r.ResolveEffectiveTenantIdAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(tenantId);
        var accessor = new Mock<ICurrentTenantAccessor>();
        accessor.SetupProperty(a => a.TenantSlug, "dev");
        accessor.SetupProperty(a => a.TenantId, tenantId);

        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("userId", "user-1"),
                new Claim(ClaimTypes.Email, "admin@example.at"),
            ],
            "test")),
        };
        http.Response.Body = body;

        return new AdminActivitiesController(
            activity.Object,
            config.Object,
            hub.Object,
            resolver.Object,
            accessor.Object,
            logger)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
    }

    private static async IAsyncEnumerable<ActivityStreamMessage> OneFrame()
    {
        yield return new ActivityStreamMessage("ping", new { });
        await Task.CompletedTask;
    }

    private sealed class CancelOnWriteStream : MemoryStream
    {
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            throw new OperationCanceledException();

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new OperationCanceledException();
    }

    private sealed class ThrowingStream : MemoryStream
    {
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("write failed");

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("write failed");
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }
}
