using System.Security.Claims;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Controllers;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Pricing;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class CartCurrentTableReadTests
{
    [Fact]
    public async Task Cashier_WithPaymentTake_ReadsTableCartCreatedByAnotherUser()
    {
        await using var context = CreateContext();
        var productId = Guid.NewGuid();
        SeedProduct(context, productId, 12.50m);
        var cartId = Guid.NewGuid().ToString("N")[..24];
        context.Carts.Add(new Cart
        {
            CartId = cartId,
            TableNumber = 7,
            UserId = "waiter-1",
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2),
            Items =
            {
                new CartItem
                {
                    CartId = cartId,
                    ProductId = productId,
                    Quantity = 2,
                    UnitPrice = 12.50m,
                },
            },
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context, "cashier-1", Roles.Cashier);
        var result = await controller.GetCurrentUserCart(7);

        var ok = Assert.IsType<OkObjectResult>(result);
        var body = Assert.IsType<KasseAPI_Final.Controllers.CartResponse>(ok.Value);
        Assert.Equal(cartId, body.CartId);
        Assert.Equal(2, Assert.Single(body.Items).Quantity);
        Assert.True(body.GrandTotalGross > 0);
    }

    [Fact]
    public async Task Kitchen_WithoutPaymentTake_DoesNotReadAnotherUsersTableCart()
    {
        await using var context = CreateContext();
        var otherCartId = Guid.NewGuid().ToString("N")[..24];
        context.Carts.Add(new Cart
        {
            CartId = otherCartId,
            TableNumber = 7,
            UserId = "waiter-1",
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2),
            Items =
            {
                new CartItem
                {
                    CartId = otherCartId,
                    ProductId = Guid.NewGuid(),
                    Quantity = 1,
                    UnitPrice = 9m,
                },
            },
        });
        await context.SaveChangesAsync();

        var controller = CreateController(context, "kitchen-1", Roles.Kitchen);
        var result = await controller.GetCurrentUserCart(7);

        var ok = Assert.IsType<OkObjectResult>(result);
        var body = Assert.IsType<KasseAPI_Final.Controllers.CartResponse>(ok.Value);
        Assert.Empty(body.Items);
        Assert.Equal("kitchen-1", body.ActorUserId);
    }

    private static CartController CreateController(AppDbContext context, string userId, string role)
    {
        var controller = new CartController(
            context,
            new Microsoft.Extensions.Logging.Abstractions.NullLogger<CartController>(),
            new NoOpProductModifierValidationService(),
            new PricingRuleResolver(context, TenantTestDoubles.PrimaryTenantResolver),
            TenantTestDoubles.PrimaryTenantResolver,
            Mock.Of<IPosCartTableOpsService>());
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Role, role),
            ],
            authenticationType: "test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
        };
        return controller;
    }

    private static void SeedProduct(AppDbContext context, Guid productId, decimal price)
    {
        var categoryId = Guid.NewGuid();
        TenantTestDoubles.EnsurePlatformTenant(context);
        context.Categories.Add(new Category
        {
            TenantId = SystemTenantIds.Platform,
            Id = categoryId,
            Name = "Speisen",
            VatRate = 10m,
        });
        context.Products.Add(new Product
        {
            Id = productId,
            TenantId = SystemTenantIds.Platform,
            Name = "Schnitzel",
            Price = price,
            CategoryId = categoryId,
            Category = "Speisen",
            StockQuantity = 10,
            MinStockLevel = 0,
            Unit = "Stk",
            TaxType = 2,
            TaxRate = TaxTypes.GetTaxRate(2),
            Barcode = $"t-{productId:N}",
            IsFiscalCompliant = true,
            IsTaxable = true,
            RksvProductType = RksvProductTypes.Standard,
            IsActive = true,
        });
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: $"CartCurrent_{Guid.NewGuid()}")
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
    }
}
