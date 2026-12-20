using System.Security.Claims;
using KasseAPI_Final.Controllers;
using PosCartResponse = KasseAPI_Final.Controllers.CartResponse;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Pricing;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class PosCartTableOpsTests
{
    [Fact]
    public async Task MergeTables_CombinesItemsOnTargetCart()
    {
        await using var context = CreateContext();
        var productA = Guid.NewGuid();
        var productB = Guid.NewGuid();
        SeedProduct(context, productA, "Suppe", 4.00m);
        SeedProduct(context, productB, "Schnitzel", 12.50m);
        SeedCart(context, "user-1", 1, productA, 1, 4.00m);
        SeedCart(context, "user-1", 2, productB, 1, 12.50m);
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var result = await service.MergeTablesAsync("user-1", new MergeTableCartsRequest
        {
            SourceTableNumber = 1,
            TargetTableNumber = 2,
        });

        Assert.Equal(2, result.TableNumber);
        Assert.Equal(2, result.Items.Count);
        Assert.Contains(result.Items, i => i.ProductId == productA);
        Assert.Contains(result.Items, i => i.ProductId == productB);
        Assert.Null(await context.Carts.FirstOrDefaultAsync(c => c.TableNumber == 1 && c.UserId == "user-1"));
    }

    [Fact]
    public async Task MoveTables_TransfersItemsToEmptyTarget()
    {
        await using var context = CreateContext();
        var productId = Guid.NewGuid();
        SeedProduct(context, productId, "Kaffee", 3.50m);
        SeedCart(context, "user-1", 3, productId, 2, 3.50m);
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var result = await service.MoveTablesAsync("user-1", new MoveTableCartsRequest
        {
            SourceTableNumber = 3,
            TargetTableNumber = 4,
        });

        Assert.Equal(4, result.TableNumber);
        Assert.Equal(2, Assert.Single(result.Items).Quantity);
        Assert.Null(await context.Carts.FirstOrDefaultAsync(c => c.TableNumber == 3 && c.UserId == "user-1"));
    }

    [Fact]
    public async Task MoveTables_OccupiedTarget_ReturnsConflict()
    {
        await using var context = CreateContext();
        var productA = Guid.NewGuid();
        var productB = Guid.NewGuid();
        SeedProduct(context, productA, "Suppe", 4.00m);
        SeedProduct(context, productB, "Bier", 4.50m);
        SeedCart(context, "user-1", 3, productA, 1, 4.00m);
        SeedCart(context, "user-1", 4, productB, 1, 4.50m);
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var ex = await Assert.ThrowsAsync<PosCartTableOpsException>(() =>
            service.MoveTablesAsync("user-1", new MoveTableCartsRequest
            {
                SourceTableNumber = 3,
                TargetTableNumber = 4,
            }));

        Assert.Equal(409, ex.StatusCode);
    }

    [Fact]
    public async Task SplitItems_MovesSelectedLinesToTargetTable()
    {
        await using var context = CreateContext();
        var keepId = Guid.NewGuid();
        var moveId = Guid.NewGuid();
        SeedProduct(context, keepId, "Salat", 8.00m);
        SeedProduct(context, moveId, "Bier", 4.50m);
        var source = SeedCart(context, "user-1", 5, keepId, 1, 8.00m);
        var moved = new CartItem
        {
            CartId = source.CartId,
            ProductId = moveId,
            Quantity = 1,
            UnitPrice = 4.50m,
        };
        context.CartItems.Add(moved);
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var result = await service.SplitItemsAsync("user-1", new SplitCartItemsRequest
        {
            SourceTableNumber = 5,
            TargetTableNumber = 6,
            ItemIds = [moved.Id],
        });

        Assert.Equal(6, result.TableNumber);
        Assert.Equal(moveId, Assert.Single(result.Items).ProductId);

        var remaining = await context.Carts
            .Include(c => c.Items)
            .FirstAsync(c => c.TableNumber == 5 && c.UserId == "user-1");
        Assert.Equal(keepId, Assert.Single(remaining.Items).ProductId);
    }

    [Fact]
    public async Task MergeEndpoint_ReturnsCombinedCart()
    {
        await using var context = CreateContext();
        var productA = Guid.NewGuid();
        var productB = Guid.NewGuid();
        SeedProduct(context, productA, "Suppe", 4.00m);
        SeedProduct(context, productB, "Schnitzel", 12.50m);
        SeedCart(context, "cashier-1", 1, productA, 1, 4.00m);
        SeedCart(context, "cashier-1", 2, productB, 1, 12.50m);
        await context.SaveChangesAsync();

        var controller = CreateController(context, "cashier-1");
        var result = await controller.MergeTableCarts(new MergeTableCartsRequest
        {
            SourceTableNumber = 1,
            TargetTableNumber = 2,
        });

        var ok = Assert.IsType<OkObjectResult>(result);
        var cart = ReadCart(ok.Value);
        Assert.Equal(2, cart.Items.Count);
    }

    [Fact]
    public async Task MoveEndpoint_ReturnsMovedCart()
    {
        await using var context = CreateContext();
        var productId = Guid.NewGuid();
        SeedProduct(context, productId, "Kaffee", 3.50m);
        SeedCart(context, "cashier-1", 8, productId, 1, 3.50m);
        await context.SaveChangesAsync();

        var controller = CreateController(context, "cashier-1");
        var result = await controller.MoveTableCarts(new MoveTableCartsRequest
        {
            SourceTableNumber = 8,
            TargetTableNumber = 9,
        });

        var ok = Assert.IsType<OkObjectResult>(result);
        var cart = ReadCart(ok.Value);
        Assert.Equal(9, cart.TableNumber);
        Assert.Single(cart.Items);
    }

    [Fact]
    public async Task SplitEndpoint_ReturnsTargetCartWithMovedItem()
    {
        await using var context = CreateContext();
        var keepId = Guid.NewGuid();
        var moveId = Guid.NewGuid();
        SeedProduct(context, keepId, "Salat", 8.00m);
        SeedProduct(context, moveId, "Bier", 4.50m);
        var source = SeedCart(context, "cashier-1", 5, keepId, 1, 8.00m);
        var moved = new CartItem
        {
            CartId = source.CartId,
            ProductId = moveId,
            Quantity = 1,
            UnitPrice = 4.50m,
        };
        context.CartItems.Add(moved);
        await context.SaveChangesAsync();

        var controller = CreateController(context, "cashier-1");
        var result = await controller.SplitCartItems(new SplitCartItemsRequest
        {
            SourceTableNumber = 5,
            TargetTableNumber = 7,
            ItemIds = [moved.Id],
        });

        var ok = Assert.IsType<OkObjectResult>(result);
        var cart = ReadCart(ok.Value);
        Assert.Equal(7, cart.TableNumber);
        Assert.Equal(moveId, Assert.Single(cart.Items).ProductId);
    }

    private static PosCartResponse ReadCart(object? value)
    {
        Assert.NotNull(value);
        var cartProp = value.GetType().GetProperty("cart");
        Assert.NotNull(cartProp);
        return Assert.IsType<PosCartResponse>(cartProp.GetValue(value));
    }

    private static PosCartTableOpsService CreateService(AppDbContext context) =>
        new(context, NullLogger<PosCartTableOpsService>.Instance);

    private static CartController CreateController(AppDbContext context, string userId)
    {
        var controller = new CartController(
            context,
            NullLogger<CartController>.Instance,
            new NoOpProductModifierValidationService(),
            new PricingRuleResolver(context, TenantTestDoubles.PrimaryTenantResolver),
            TenantTestDoubles.PrimaryTenantResolver,
            CreateService(context));
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId)],
            authenticationType: "test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
        };
        return controller;
    }

    private static Cart SeedCart(
        AppDbContext context,
        string userId,
        int tableNumber,
        Guid productId,
        int quantity,
        decimal unitPrice)
    {
        var cartId = Guid.NewGuid().ToString("N")[..24];
        var cart = new Cart
        {
            CartId = cartId,
            TableNumber = tableNumber,
            UserId = userId,
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2),
            Items =
            {
                new CartItem
                {
                    CartId = cartId,
                    ProductId = productId,
                    Quantity = quantity,
                    UnitPrice = unitPrice,
                },
            },
        };
        context.Carts.Add(cart);
        return cart;
    }

    private static void SeedProduct(AppDbContext context, Guid productId, string name, decimal price)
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
            Name = name,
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
            .UseInMemoryDatabase(databaseName: $"CartTableOps_{Guid.NewGuid()}")
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
    }
}
