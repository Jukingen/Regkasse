using System.Security.Claims;
using System.Text.Json;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Controllers;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Repositories;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.AdminProducts;
using KasseAPI_Final.Services.Loyalty;
using KasseAPI_Final.Services.Tenancy;
using KasseAPI_Final.Services.Tse;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Cross-tenant product, customer, and receipt 404s increment
/// <see cref="CoreMetrics.TenantIsolation404ResourceTotal"/> without changing the 404 body.
/// </summary>
[Collection("CoreMetrics")]
public sealed class TenantIsolation404ResourceMetricsTests
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task AdminProduct_OtherTenant_ReturnsSame404_AndIncrementsResourceCounter()
    {
        await using var db = CreateContext(TenantA);
        var productB = await SeedProductAsync(db, TenantB);
        var controller = CreateAdminProductsController(db, TenantA);
        var beforeResource = CoreMetrics.TenantIsolation404ResourceTotal.Value;

        var result = await controller.GetById(productB);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        var json = JsonSerializer.Serialize(notFound.Value);
        Assert.Contains("Product not found", json, StringComparison.Ordinal);
        Assert.Equal(beforeResource + 1, CoreMetrics.TenantIsolation404ResourceTotal.Value);
    }

    [Fact]
    public async Task AdminProduct_MissingId_Returns404_WithoutIncrement()
    {
        await using var db = CreateContext(TenantA);
        await SeedProductAsync(db, TenantA);
        var controller = CreateAdminProductsController(db, TenantA);
        var before = CoreMetrics.TenantIsolation404ResourceTotal.Value;

        var result = await controller.GetById(Guid.NewGuid());

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        Assert.Equal(before, CoreMetrics.TenantIsolation404ResourceTotal.Value);
    }

    [Fact]
    public async Task Customer_OtherTenant_ReturnsSame404_AndIncrementsResourceCounter()
    {
        var dbName = $"Iso404Cust_{Guid.NewGuid():N}";
        var customerB = await SeedCustomerAsync(dbName, TenantB);
        await using var db = CreateContext(TenantA, dbName);
        var controller = CreateCustomerController(db, TenantA);
        var before = CoreMetrics.TenantIsolation404ResourceTotal.Value;

        var result = await controller.GetById(customerB);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        var json = JsonSerializer.Serialize(notFound.Value);
        Assert.Contains("Customer with ID", json, StringComparison.Ordinal);
        Assert.Contains("not found", json, StringComparison.Ordinal);
        Assert.Equal(before + 1, CoreMetrics.TenantIsolation404ResourceTotal.Value);
    }

    [Fact]
    public async Task Customer_MissingId_Returns404_WithoutIncrement()
    {
        var dbName = $"Iso404CustMiss_{Guid.NewGuid():N}";
        await SeedCustomerAsync(dbName, TenantA);
        await using var db = CreateContext(TenantA, dbName);
        var controller = CreateCustomerController(db, TenantA);
        var before = CoreMetrics.TenantIsolation404ResourceTotal.Value;

        var result = await controller.GetById(Guid.NewGuid());

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        Assert.Equal(before, CoreMetrics.TenantIsolation404ResourceTotal.Value);
    }

    [Fact]
    public async Task Receipt_OtherTenant_ReturnsSame404_AndIncrementsResourceCounter()
    {
        await using var db = CreateContext(TenantA);
        var receiptB = await SeedReceiptAsync(db, TenantB);
        var controller = CreateReceiptsController(db, TenantA);
        var before = CoreMetrics.TenantIsolation404ResourceTotal.Value;

        var result = await controller.GetReceipt(receiptB);

        var notFound = Assert.IsType<NotFoundObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        var json = JsonSerializer.Serialize(notFound.Value);
        Assert.Contains("Receipt not found", json, StringComparison.Ordinal);
        Assert.Equal(before + 1, CoreMetrics.TenantIsolation404ResourceTotal.Value);
    }

    [Fact]
    public async Task Receipt_MissingId_Returns404_WithoutIncrement()
    {
        await using var db = CreateContext(TenantA);
        await SeedReceiptAsync(db, TenantA);
        var controller = CreateReceiptsController(db, TenantA);
        var before = CoreMetrics.TenantIsolation404ResourceTotal.Value;

        var result = await controller.GetReceipt(Guid.NewGuid());

        var notFound = Assert.IsType<NotFoundObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        Assert.Equal(before, CoreMetrics.TenantIsolation404ResourceTotal.Value);
    }

    private static AppDbContext CreateContext(Guid tenantId, string? databaseName = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName ?? $"Iso404Res_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(tenantId));
    }

    private static void EnsureTenants(AppDbContext db)
    {
        if (!db.Tenants.Any(t => t.Id == TenantA))
        {
            db.Tenants.Add(new Tenant
            {
                Id = TenantA,
                Name = "Tenant A",
                Slug = "iso-a",
                Status = TenantStatuses.Active,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
            });
        }

        if (!db.Tenants.Any(t => t.Id == TenantB))
        {
            db.Tenants.Add(new Tenant
            {
                Id = TenantB,
                Name = "Tenant B",
                Slug = "iso-b",
                Status = TenantStatuses.Active,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
            });
        }
    }

    private static async Task<Guid> SeedProductAsync(AppDbContext db, Guid tenantId)
    {
        EnsureTenants(db);
        var taxGroupId = TenantTestDoubles.EnsureTaxGroup(db, tenantId);
        var catId = Guid.NewGuid();
        db.Categories.Add(new Category
        {
            TenantId = tenantId,
            Id = catId,
            Name = "C",
            VatRate = 10m,
        });
        var productId = Guid.NewGuid();
        db.Products.Add(new Product
        {
            Id = productId,
            TenantId = tenantId,
            Name = "Secret Product",
            Price = 1m,
            CategoryId = catId,
            TaxGroupId = taxGroupId,
            Category = "C",
            StockQuantity = 1,
            MinStockLevel = 0,
            Unit = "Stk",
            TaxType = TaxTypes.Reduced,
            TaxRate = TaxTypes.GetTaxRate(TaxTypes.Reduced),
            Barcode = $"bc-{productId:N}",
            IsFiscalCompliant = true,
            IsTaxable = true,
            RksvProductType = RksvProductTypes.Standard,
            IsActive = true,
        });
        await db.SaveChangesAsync();
        return productId;
    }

    private static async Task<Guid> SeedCustomerAsync(string dbName, Guid tenantId)
    {
        // Seed with filters off so Tenant B rows keep their TenantId.
        await using var unscoped = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options,
            TenantTestDoubles.TenantAccessorReturning(null));
        EnsureTenants(unscoped);
        var customerId = Guid.NewGuid();
        unscoped.Customers.Add(new Customer
        {
            Id = customerId,
            TenantId = tenantId,
            Name = "Secret Customer",
            CustomerNumber = $"C-{customerId:N}"[..12],
            Email = $"{customerId:N}@example.test",
            Phone = string.Empty,
            Address = string.Empty,
            TaxNumber = string.Empty,
            Notes = string.Empty,
            IsSystem = false,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        });
        await unscoped.SaveChangesAsync();
        return customerId;
    }

    private static async Task<Guid> SeedReceiptAsync(AppDbContext db, Guid tenantId)
    {
        EnsureTenants(db);
        var now = DateTime.UtcNow;
        var registerId = Guid.NewGuid();
        db.CashRegisters.Add(new CashRegister
        {
            TenantId = tenantId,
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
            CustomerName = "Payer",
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
        var receiptId = Guid.NewGuid();
        db.Receipts.Add(new Receipt
        {
            ReceiptId = receiptId,
            TenantId = tenantId,
            PaymentId = paymentId,
            ReceiptNumber = "R1",
            IssuedAt = now,
            CashierId = "cashier",
            CashRegisterId = registerId,
            SubTotal = 9,
            TaxTotal = 1,
            GrandTotal = 10,
            QrCodePayload = "",
            SignatureValue = "",
            PrevSignatureValue = "",
            CreatedAt = now,
        });
        await db.SaveChangesAsync();
        return receiptId;
    }

    private static AdminProductsController CreateAdminProductsController(AppDbContext db, Guid tenantId)
    {
        var accessor = TenantTestDoubles.TenantAccessorReturning(tenantId);
        return new AdminProductsController(
            db,
            Mock.Of<IGenericRepository<Product>>(),
            NullLogger<AdminProductsController>.Instance,
            TenantTestDoubles.SettingsResolverReturning(tenantId),
            Mock.Of<IWebHostEnvironment>(),
            Options.Create(new ProductMediaOptions()),
            new ProductImageThumbnailService(
                Options.Create(new ProductMediaOptions()),
                NullLogger<ProductImageThumbnailService>.Instance),
            Mock.Of<IDemoProductImportService>(),
            accessor,
            new AdminProductListService(db, TenantTestDoubles.SettingsResolverReturning(tenantId)),
            Mock.Of<IProductService>(),
            Mock.Of<IProductExportService>(),
            Mock.Of<KasseAPI_Final.Services.Operations.IOperationLogService>(),
            Mock.Of<IProductPriceHistoryService>(),
            Mock.Of<IPriceChangeService>());
    }

    private static CustomerController CreateCustomerController(AppDbContext db, Guid tenantId)
    {
        var repository = new GenericRepository<Customer>(db, NullLogger<GenericRepository<Customer>>.Instance);
        var controller = new CustomerController(
            db,
            repository,
            Mock.Of<IPaymentService>(),
            new CustomerService(db),
            Mock.Of<ILoyaltyService>(),
            Mock.Of<ICustomerExportService>(),
            TenantTestDoubles.SettingsResolverReturning(tenantId),
            Mock.Of<KasseAPI_Final.Services.Operations.IOperationLogService>(),
            NullLogger<CustomerController>.Instance);

        var probe = new TenantIsolation404Probe(
            db,
            TenantTestDoubles.TenantAccessorReturning(tenantId),
            NullLogger<TenantIsolation404Probe>.Instance);
        var services = new ServiceCollection();
        services.AddSingleton<ITenantIsolation404Probe>(probe);
        var identity = new ClaimsIdentity("Test");
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, "user-1"));
        identity.AddClaim(new Claim(ClaimTypes.Role, Roles.Manager));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity),
                RequestServices = services.BuildServiceProvider(),
            },
        };
        return controller;
    }

    private static ReceiptsController CreateReceiptsController(AppDbContext db, Guid tenantId)
    {
        var receiptService = new ReceiptService(
            db,
            NullLogger<ReceiptService>.Instance,
            Mock.Of<ITseService>(),
            TenantTestDoubles.CompanyProfileProviderReturning(new CompanyProfileOptions
            {
                CompanyName = "T",
                TaxNumber = "ATU12345678",
                Street = "S",
                ZipCode = "1",
                City = "W",
                FooterText = "",
            }),
            Mock.Of<IUserService>(),
            TenantTestDoubles.SettingsResolverReturning(tenantId),
            TenantTestDoubles.ProductionHostEnvironment);
        var probe = new TenantIsolation404Probe(
            db,
            TenantTestDoubles.TenantAccessorReturning(tenantId),
            NullLogger<TenantIsolation404Probe>.Instance);
        return new ReceiptsController(
            receiptService,
            Mock.Of<ITseVerificationService>(),
            NullLogger<ReceiptsController>.Instance,
            probe);
    }
}
