using KasseAPI_Final.Models;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class ServedTableBillTests
{
    [Fact]
    public async Task CreatePayment_WhenTableOrderIsServed_ClosesOrderAndFreesTable()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, productId, registerId, _) =
            await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx, unitPrice: 10m);
        var cartId = Guid.NewGuid().ToString("N")[..12];
        ctx.Carts.Add(new Cart
        {
            CartId = cartId,
            TableNumber = 1,
            UserId = PaymentServiceCoverageHarness.CashierId,
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2)
        });
        ctx.CartItems.Add(new CartItem
        {
            CartId = cartId,
            ProductId = productId,
            Quantity = 1,
            UnitPrice = 10m
        });
        ctx.Carts.Add(new Cart
        {
            CartId = "other-table",
            TableNumber = 2,
            UserId = PaymentServiceCoverageHarness.CashierId,
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2)
        });
        ctx.TableOrders.Add(new TableOrder
        {
            TableOrderId = "TO-SERVED-1",
            TableNumber = 1,
            UserId = PaymentServiceCoverageHarness.CashierId,
            Status = TableOrderStatus.Served,
            Subtotal = 9.09m,
            TaxAmount = 0.91m,
            TotalAmount = 10m,
            OrderStartTime = DateTime.UtcNow
        });
        await ctx.SaveChangesAsync();

        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);
        var result = await sut.CreatePaymentAsync(
            PaymentServiceCoverageHarness.SaleRequest(customerId, productId, registerId, total: 10m),
            PaymentServiceCoverageHarness.CashierId);

        Assert.True(result.Success, result.Message + ": " + string.Join("; ", result.Errors));
        Assert.NotNull(result.Payment);
        Assert.Equal(1, await ctx.PaymentDetails.CountAsync());

        var paidCart = await ctx.Carts.SingleAsync(cart => cart.CartId == cartId);
        Assert.Equal(CartStatus.Completed, paidCart.Status);
        Assert.Equal(0, await ctx.Carts.CountAsync(cart => cart.TableNumber == 1 && cart.Status == CartStatus.Active));
        Assert.Equal(CartStatus.Active, (await ctx.Carts.SingleAsync(cart => cart.TableNumber == 2)).Status);

        var closed = await ctx.TableOrders.SingleAsync(order => order.TableOrderId == "TO-SERVED-1");
        Assert.Equal(TableOrderStatus.Completed, closed.Status);
        Assert.NotNull(closed.CompletedTime);
    }

    [Fact]
    public async Task CreatePayment_CompletesLinkedKitchenOrder_AndLeavesCancelledAlone()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, productId, registerId, _) =
            await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx, unitPrice: 10m);
        var cartId = Guid.NewGuid().ToString("N")[..12];
        ctx.Carts.Add(new Cart
        {
            CartId = cartId,
            TableNumber = 1,
            UserId = PaymentServiceCoverageHarness.CashierId,
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2)
        });
        ctx.CartItems.Add(new CartItem
        {
            CartId = cartId,
            ProductId = productId,
            Quantity = 1,
            UnitPrice = 10m
        });
        await ctx.SaveChangesAsync();

        var cartRowId = (await ctx.Carts.SingleAsync(cart => cart.CartId == cartId)).Id;
        var servedId = Guid.NewGuid();
        var cancelledId = Guid.NewGuid();
        ctx.KitchenOrders.Add(new KitchenOrder
        {
            Id = servedId,
            TenantId = SystemTenantIds.Platform,
            CartId = cartRowId,
            TableNumber = "1",
            CashRegisterId = registerId,
            CreatedByUserId = PaymentServiceCoverageHarness.CashierId,
            Status = KitchenOrderStatus.Served,
            Items =
            {
                new KitchenOrderItem
                {
                    ProductName = "Schnitzel",
                    Quantity = 1,
                    Status = KitchenOrderItemStatus.Served
                }
            }
        });
        ctx.KitchenOrders.Add(new KitchenOrder
        {
            Id = cancelledId,
            TenantId = SystemTenantIds.Platform,
            CartId = cartRowId,
            TableNumber = "1",
            CashRegisterId = registerId,
            CreatedByUserId = PaymentServiceCoverageHarness.CashierId,
            Status = KitchenOrderStatus.Cancelled,
            Items =
            {
                new KitchenOrderItem
                {
                    ProductName = "Salat",
                    Quantity = 1,
                    Status = KitchenOrderItemStatus.Pending
                }
            }
        });
        await ctx.SaveChangesAsync();

        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);
        var result = await sut.CreatePaymentAsync(
            PaymentServiceCoverageHarness.SaleRequest(customerId, productId, registerId, total: 10m),
            PaymentServiceCoverageHarness.CashierId);

        Assert.True(result.Success, result.Message + ": " + string.Join("; ", result.Errors));
        Assert.Equal(KitchenOrderStatus.Completed, (await ctx.KitchenOrders.SingleAsync(order => order.Id == servedId)).Status);
        Assert.Equal(KitchenOrderStatus.Cancelled, (await ctx.KitchenOrders.SingleAsync(order => order.Id == cancelledId)).Status);
    }

    [Fact]
    public async Task CreatePayment_CompletesUnlinkedKitchenOrder_ByTableNumber()
    {
        await using var ctx = PaymentServiceCoverageHarness.CreateContext();
        var (customerId, productId, registerId, _) =
            await PaymentServiceCoverageHarness.SeedCatalogAsync(ctx, unitPrice: 10m);
        var cartId = Guid.NewGuid().ToString("N")[..12];
        ctx.Carts.Add(new Cart
        {
            CartId = cartId,
            TableNumber = 1,
            UserId = PaymentServiceCoverageHarness.CashierId,
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2)
        });
        ctx.CartItems.Add(new CartItem
        {
            CartId = cartId,
            ProductId = productId,
            Quantity = 1,
            UnitPrice = 10m
        });
        await ctx.SaveChangesAsync();

        var unlinkedId = Guid.NewGuid();
        var otherTableId = Guid.NewGuid();
        ctx.KitchenOrders.Add(new KitchenOrder
        {
            Id = unlinkedId,
            TenantId = SystemTenantIds.Platform,
            CartId = null,
            TableNumber = "1",
            CashRegisterId = registerId,
            CreatedByUserId = PaymentServiceCoverageHarness.CashierId,
            Status = KitchenOrderStatus.Served,
            Items =
            {
                new KitchenOrderItem
                {
                    ProductName = "Schnitzel",
                    Quantity = 1,
                    Status = KitchenOrderItemStatus.Served
                }
            }
        });
        ctx.KitchenOrders.Add(new KitchenOrder
        {
            Id = otherTableId,
            TenantId = SystemTenantIds.Platform,
            CartId = null,
            TableNumber = "2",
            CashRegisterId = registerId,
            CreatedByUserId = PaymentServiceCoverageHarness.CashierId,
            Status = KitchenOrderStatus.Served,
            Items =
            {
                new KitchenOrderItem
                {
                    ProductName = "Salat",
                    Quantity = 1,
                    Status = KitchenOrderItemStatus.Served
                }
            }
        });
        await ctx.SaveChangesAsync();

        var sut = PaymentServiceCoverageHarness.CreatePaymentService(ctx);
        var result = await sut.CreatePaymentAsync(
            PaymentServiceCoverageHarness.SaleRequest(customerId, productId, registerId, total: 10m),
            PaymentServiceCoverageHarness.CashierId);

        Assert.True(result.Success, result.Message + ": " + string.Join("; ", result.Errors));
        Assert.Equal(KitchenOrderStatus.Completed, (await ctx.KitchenOrders.SingleAsync(order => order.Id == unlinkedId)).Status);
        Assert.Equal(KitchenOrderStatus.Served, (await ctx.KitchenOrders.SingleAsync(order => order.Id == otherTableId)).Status);
    }
}
