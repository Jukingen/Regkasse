using KasseAPI_Final.Constants;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class CustomerServiceTests
{
    private static readonly Guid TestTenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"CustomerService_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        // Customer is tenant-scoped; operate under an ambient tenant (StampTenantIdsOnInsert assigns it on save).
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(TestTenantId));
    }

    [Fact]
    public async Task CanDeleteCustomerAsync_SystemCustomer_ReturnsFalse()
    {
        await using var db = CreateDb();
        db.Customers.Add(new Customer
        {
            Id = WalkInCustomerConstants.GuestCustomerId,
            Name = "Walk-in Customer",
            CustomerNumber = "GUEST-000",
            Email = "walkin@system.local",
            IsSystem = true,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var service = new CustomerService(db);
        var canDelete = await service.CanDeleteCustomerAsync(WalkInCustomerConstants.GuestCustomerId);

        Assert.False(canDelete);
    }

    [Fact]
    public async Task CanDeleteCustomerAsync_RegularCustomer_ReturnsTrue()
    {
        await using var db = CreateDb();
        var id = Guid.NewGuid();
        db.Customers.Add(new Customer
        {
            Id = id,
            Name = "Regular",
            CustomerNumber = "C-1",
            Email = "a@example.com",
            IsSystem = false,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var service = new CustomerService(db);
        Assert.True(await service.CanDeleteCustomerAsync(id));
    }

    [Fact]
    public async Task AssignCustomerNumberIfEmptyAsync_EmptyNumber_AssignsNextGeneratedValue()
    {
        await using var db = CreateDb();
        db.Customers.AddRange(
            new Customer
            {
                Id = Guid.NewGuid(),
                TenantId = TestTenantId,
                Name = "Seeded",
                CustomerNumber = "D-vet-1",
                Email = "",
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
            },
            new Customer
            {
                Id = Guid.NewGuid(),
                TenantId = TestTenantId,
                Name = "Generated",
                CustomerNumber = "K-000003",
                Email = "",
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
            });
        await db.SaveChangesAsync();

        var customer = new Customer { Name = "New", CustomerNumber = "", Email = "" };
        var service = new CustomerService(db);
        await service.AssignCustomerNumberIfEmptyAsync(customer, TestTenantId);

        Assert.Equal("K-000004", customer.CustomerNumber);
    }

    [Fact]
    public async Task AssignCustomerNumberIfEmptyAsync_ExistingNumber_IsPreserved()
    {
        await using var db = CreateDb();
        var customer = new Customer { Name = "Manual", CustomerNumber = "CUST-9", Email = "" };
        var service = new CustomerService(db);
        await service.AssignCustomerNumberIfEmptyAsync(customer, TestTenantId);

        Assert.Equal("CUST-9", customer.CustomerNumber);
    }
}
