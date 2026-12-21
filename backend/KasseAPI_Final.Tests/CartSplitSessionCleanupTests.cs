using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class CartSplitSessionCleanupTests
{
    [Fact]
    public async Task RemoveSessionsForCartsAsync_DeletesSessionsAndItems_ThenCartCanBeRemoved()
    {
        await using var context = CreateContext();
        var cart = new Cart
        {
            CartId = "cart-split-clear",
            UserId = "cashier-1",
            TableNumber = 1,
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2),
        };
        context.Carts.Add(cart);
        await context.SaveChangesAsync();

        var session = new SplitSession
        {
            TenantId = SystemTenantIds.Platform,
            OriginalCartId = cart.Id,
            CashierId = "cashier-1",
            IsCompleted = false,
        };
        context.SplitSessions.Add(session);
        await context.SaveChangesAsync();

        context.SplitItems.Add(new SplitItem
        {
            SplitSessionId = session.Id,
            ProductId = Guid.NewGuid(),
            Quantity = 1,
            Price = 3.60m,
            CustomerName = "Gast 1",
            SeatNumber = 1,
        });
        await context.SaveChangesAsync();

        await CartSplitSessionCleanup.RemoveSessionsForCartsAsync(context, new[] { cart.Id });
        context.Carts.Remove(cart);
        await context.SaveChangesAsync();

        Assert.Empty(await context.SplitSessions.ToListAsync());
        Assert.Empty(await context.SplitItems.ToListAsync());
        Assert.Empty(await context.Carts.ToListAsync());
    }

    [Fact]
    public async Task RemoveSessionsForCartsAsync_LeavesOtherCartSessions()
    {
        await using var context = CreateContext();
        var keep = new Cart
        {
            CartId = "cart-keep",
            UserId = "cashier-1",
            TableNumber = 2,
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2),
        };
        var drop = new Cart
        {
            CartId = "cart-drop",
            UserId = "cashier-1",
            TableNumber = 1,
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2),
        };
        context.Carts.AddRange(keep, drop);
        await context.SaveChangesAsync();

        context.SplitSessions.AddRange(
            new SplitSession
            {
                TenantId = SystemTenantIds.Platform,
                OriginalCartId = keep.Id,
                CashierId = "cashier-1",
            },
            new SplitSession
            {
                TenantId = SystemTenantIds.Platform,
                OriginalCartId = drop.Id,
                CashierId = "cashier-1",
            });
        await context.SaveChangesAsync();

        await CartSplitSessionCleanup.RemoveSessionsForCartsAsync(context, new[] { drop.Id });
        context.Carts.Remove(drop);
        await context.SaveChangesAsync();

        var remaining = Assert.Single(await context.SplitSessions.ToListAsync());
        Assert.Equal(keep.Id, remaining.OriginalCartId);
        Assert.Equal(keep.Id, Assert.Single(await context.Carts.ToListAsync()).Id);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: $"CartSplitCleanup_{Guid.NewGuid()}")
            .Options;
        var context = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
        TenantTestDoubles.EnsurePlatformTenant(context);
        return context;
    }
}
