using System.Linq.Expressions;
using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Repositories;
using KasseAPI_Final.Middleware;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Cross-tenant payment 404s increment <see cref="CoreMetrics.TenantIsolation404Total"/> and keep the existing 404 body.
/// </summary>
[Collection("CoreMetrics")]
public sealed class TenantIsolation404MetricsTests
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private const string TenantBSlug = "tenant-b-secret";
    private const string TenantBName = "Tenant B Secret";
    private const string PayerBody = "Payer Body Secret";

    [Fact]
    public async Task GetPaymentAsync_OtherTenant_ReturnsNull_AndIncrementsCounter()
    {
        await using var db = CreateContext();
        var payB = await SeedPaymentAsync(db, TenantB);
        var logger = new WarningCaptureLogger();
        var sut = CreateQueryService(db, TenantA, logger);
        var before = CoreMetrics.TenantIsolation404Total.Value;

        var payment = await sut.GetPaymentAsync(payB);

        Assert.Null(payment);
        Assert.Equal(before + 1, CoreMetrics.TenantIsolation404Total.Value);
        var warning = Assert.Single(logger.Warnings);
        Assert.Contains(payB.ToString(), warning, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TenantA.ToString(), warning, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TenantB.ToString(), warning, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TenantBSlug, warning, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TenantBName, warning, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(PayerBody, warning, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetPaymentAsync_MissingId_ReturnsNull_WithoutIncrement()
    {
        await using var db = CreateContext();
        await SeedPaymentAsync(db, TenantA);
        var logger = new WarningCaptureLogger();
        var sut = CreateQueryService(db, TenantA, logger);
        var before = CoreMetrics.TenantIsolation404Total.Value;

        var payment = await sut.GetPaymentAsync(Guid.NewGuid());

        Assert.Null(payment);
        Assert.Equal(before, CoreMetrics.TenantIsolation404Total.Value);
        Assert.Empty(logger.Warnings);
    }

    [Fact]
    public async Task GetPaymentAsync_OwnPayment_ReturnsRow_WithoutIncrement()
    {
        await using var db = CreateContext();
        var payA = await SeedPaymentAsync(db, TenantA);
        var logger = new WarningCaptureLogger();
        var sut = CreateQueryService(db, TenantA, logger);
        var before = CoreMetrics.TenantIsolation404Total.Value;

        var payment = await sut.GetPaymentAsync(payA);

        Assert.NotNull(payment);
        Assert.Equal(payA, payment.Id);
        Assert.Equal(before, CoreMetrics.TenantIsolation404Total.Value);
        Assert.Empty(logger.Warnings);
    }

    [Fact]
    public async Task GetDetail_OtherTenant_ReturnsSame404_AndIncrementsCounter()
    {
        await using var db = CreateContext();
        var payB = await SeedPaymentAsync(db, TenantB);
        var controller = TenantTestDoubles.CreateAdminPaymentsController(
            db,
            TenantTestDoubles.SettingsResolverReturning(TenantA));
        var before = CoreMetrics.TenantIsolation404Total.Value;

        var result = await controller.GetDetail(payB, CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        var json = JsonSerializer.Serialize(notFound.Value);
        Assert.Contains("ADMIN_PAYMENT_NOT_FOUND", json, StringComparison.Ordinal);
        Assert.DoesNotContain(TenantBName, json, StringComparison.Ordinal);
        Assert.DoesNotContain(TenantBSlug, json, StringComparison.Ordinal);
        Assert.DoesNotContain(PayerBody, json, StringComparison.Ordinal);
        Assert.Equal(before + 1, CoreMetrics.TenantIsolation404Total.Value);
    }

    [Fact]
    public async Task GetDetail_ProbeThrows_StillReturns404_WithoutIncrement()
    {
        await using var db = CreateContext(throwOnForeignTenantProbe: true);
        var payB = await SeedPaymentAsync(db, TenantB);
        var controller = TenantTestDoubles.CreateAdminPaymentsController(
            db,
            TenantTestDoubles.SettingsResolverReturning(TenantA));
        var before = CoreMetrics.TenantIsolation404Total.Value;

        var result = await controller.GetDetail(payB, CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        var json = JsonSerializer.Serialize(notFound.Value);
        Assert.Contains("ADMIN_PAYMENT_NOT_FOUND", json, StringComparison.Ordinal);
        Assert.Equal(before, CoreMetrics.TenantIsolation404Total.Value);
    }

    [Fact]
    public async Task MissingAmbientTenant_Middleware404_DoesNotIncrement()
    {
        var before = CoreMetrics.TenantIsolation404Total.Value;
        var accessor = new CurrentTenantAccessor { TenantId = null };
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/admin/products";
        context.Response.Body = new MemoryStream();
        var nextCalled = false;
        var sut = new TenantValidationMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            NullLogger<TenantValidationMiddleware>.Instance);

        await sut.InvokeAsync(context, accessor);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.Equal(before, CoreMetrics.TenantIsolation404Total.Value);
    }

    private static AppDbContext CreateContext(bool throwOnForeignTenantProbe = false)
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"Isolation404_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));
        if (throwOnForeignTenantProbe)
            builder.AddInterceptors(new ThrowOnForeignTenantProbeInterceptor());
        return new AppDbContext(builder.Options, TenantTestDoubles.TenantAccessorReturning(TenantA));
    }

    private static PaymentQueryService CreateQueryService(AppDbContext db, Guid tenantId, ILogger logger)
    {
        var repo = new GenericRepository<PaymentDetails>(
            db,
            NullLogger<GenericRepository<PaymentDetails>>.Instance);
        return new PaymentQueryService(
            repo,
            db,
            Moq.Mock.Of<IPaymentMethodCatalogService>(),
            TenantTestDoubles.SettingsResolverReturning(tenantId),
            logger);
    }

    private static async Task<Guid> SeedPaymentAsync(AppDbContext db, Guid registerTenantId)
    {
        var now = DateTime.UtcNow;
        if (!await db.Tenants.AnyAsync(t => t.Id == TenantA))
        {
            db.Tenants.Add(new Tenant
            {
                Id = TenantA,
                Name = "Tenant A",
                Slug = "tenant-a",
                Status = TenantStatuses.Active,
                IsActive = true,
                CreatedAt = now,
            });
        }

        if (!await db.Tenants.AnyAsync(t => t.Id == TenantB))
        {
            db.Tenants.Add(new Tenant
            {
                Id = TenantB,
                Name = TenantBName,
                Slug = TenantBSlug,
                Status = TenantStatuses.Active,
                IsActive = true,
                CreatedAt = now,
            });
        }

        var registerId = Guid.NewGuid();
        db.CashRegisters.Add(new CashRegister
        {
            TenantId = registerTenantId,
            Id = registerId,
            RegisterNumber = "K-1",
            Location = "L",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = now,
            Status = RegisterStatus.Open,
            CreatedAt = now,
            IsActive = true,
        });

        var paymentId = Guid.NewGuid();
        db.PaymentDetails.Add(new PaymentDetails
        {
            Id = paymentId,
            CustomerId = Guid.NewGuid(),
            CustomerName = PayerBody,
            TableNumber = 1,
            CashierId = "cashier",
            TotalAmount = 10m,
            TaxAmount = 1m,
            PaymentMethodRaw = "0",
            Steuernummer = "ATU12345678",
            TseSignature = "sig",
            TseTimestamp = now,
            CashRegisterId = registerId,
            ReceiptNumber = "R1",
            CreatedAt = now,
            UpdatedAt = now,
            IsActive = true,
        });
        await db.SaveChangesAsync();
        return paymentId;
    }

    private sealed class WarningCaptureLogger : ILogger
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
                Warnings.Add(formatter(state, exception));
        }
    }

    /// <summary>
    /// Fails only the foreign-tenant existence probe (<c>TenantId !=</c>), not the scoped lookup (<c>TenantId ==</c>).
    /// </summary>
    private sealed class ThrowOnForeignTenantProbeInterceptor : IQueryExpressionInterceptor
    {
        public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
        {
            if (TenantIdNotEqualVisitor.Contains(queryExpression))
                throw new InvalidOperationException("probe failed");
            return queryExpression;
        }
    }

    private sealed class TenantIdNotEqualVisitor : ExpressionVisitor
    {
        public bool Found { get; private set; }

        public static bool Contains(Expression expression)
        {
            var visitor = new TenantIdNotEqualVisitor();
            visitor.Visit(expression);
            return visitor.Found;
        }

        public override Expression? Visit(Expression? node)
        {
            if (IsForeignTenantComparison(node))
                Found = true;
            return base.Visit(node);
        }

        private static bool IsForeignTenantComparison(Expression? node)
        {
            if (node is BinaryExpression { NodeType: ExpressionType.NotEqual } binary)
                return ReferencesTenantId(binary.Left) || ReferencesTenantId(binary.Right);

            if (node is MethodCallExpression { Method.Name: "op_Inequality" } call)
                return call.Arguments.Any(ReferencesTenantId);

            return false;
        }

        private static bool ReferencesTenantId(Expression expression)
        {
            if (expression is MemberExpression member)
                return member.Member.Name == "TenantId";
            if (expression is UnaryExpression unary)
                return ReferencesTenantId(unary.Operand);
            return false;
        }
    }
}
