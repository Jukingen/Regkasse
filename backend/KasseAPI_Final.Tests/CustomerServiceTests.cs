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

    [Fact]
    public async Task AnonymizeAndDeactivateAsync_RegularCustomer_ClearsPiiAndKeepsMetrics()
    {
        await using var db = CreateDb();
        var id = Guid.NewGuid();
        db.Customers.Add(new Customer
        {
            Id = id,
            TenantId = TestTenantId,
            Name = "Regular",
            CustomerNumber = "C-KEEP",
            Email = "keep@example.com",
            Phone = "+43111",
            Address = "Street 1",
            AddressData = new CustomerAddressData { Street = "Street 1", City = "Wien" },
            TaxNumber = "ATU12345678",
            Notes = "secret",
            BirthDate = new DateTime(1990, 1, 2, 0, 0, 0, DateTimeKind.Utc),
            PetData = new CustomerPetData { PetName = "Rex" },
            Category = CustomerCategory.Premium,
            LoyaltyPoints = 12,
            TotalSpent = 34.5m,
            VisitCount = 7,
            LastVisit = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var service = new CustomerService(db);
        Assert.True(await service.AnonymizeAndDeactivateAsync(id));

        var stored = await db.Customers.SingleAsync(c => c.Id == id);
        Assert.False(stored.IsActive);
        Assert.Equal("Anonymous", stored.Name);
        Assert.Equal(string.Empty, stored.Email);
        Assert.Equal(string.Empty, stored.Phone);
        Assert.Equal(string.Empty, stored.Address);
        Assert.Null(stored.AddressData);
        Assert.Equal(string.Empty, stored.TaxNumber);
        Assert.Equal(string.Empty, stored.Notes);
        Assert.Null(stored.BirthDate);
        Assert.Null(stored.PetData);
        Assert.Equal("C-KEEP", stored.CustomerNumber);
        Assert.Equal(TestTenantId, stored.TenantId);
        Assert.Equal(CustomerCategory.Premium, stored.Category);
        Assert.Equal(12, stored.LoyaltyPoints);
        Assert.Equal(34.5m, stored.TotalSpent);
        Assert.Equal(7, stored.VisitCount);
        Assert.Equal(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc), stored.LastVisit);
    }
}
