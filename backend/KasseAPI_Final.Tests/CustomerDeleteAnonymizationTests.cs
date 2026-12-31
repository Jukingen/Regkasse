using System.Security.Claims;
using KasseAPI_Final.Authorization;
using Roles = KasseAPI_Final.Authorization.Roles;
using KasseAPI_Final.Controllers;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Repositories;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Loyalty;
using KasseAPI_Final.Services.Operations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class CustomerDeleteAnonymizationTests
{
    private static readonly Guid TestTenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"CustomerDeleteAnon_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(TestTenantId));
    }

    [Fact]
    public async Task Delete_AnonymizesPii_KeepsPayment_AndWritesOperationLog()
    {
        await using var db = CreateDb();
        var customerId = Guid.NewGuid();
        var registerId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        db.Customers.Add(new Customer
        {
            Id = customerId,
            TenantId = TestTenantId,
            Name = "Lena Mobil",
            CustomerNumber = "K-000042",
            Email = "lena@example.test",
            Phone = "+43999",
            Address = "Feldweg 4",
            TaxNumber = "ATU87654321",
            Notes = "VIP note",
            BirthDate = new DateTime(1988, 5, 6, 0, 0, 0, DateTimeKind.Utc),
            LoyaltyPoints = 9,
            TotalSpent = 120.50m,
            VisitCount = 4,
            LastVisit = new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc),
            Category = CustomerCategory.VIP,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        });
        db.CashRegisters.Add(new CashRegister
        {
            Id = registerId,
            TenantId = TestTenantId,
            RegisterNumber = "K1",
            Location = "Laden",
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Closed,
        });
        db.PaymentDetails.Add(new PaymentDetails
        {
            Id = paymentId,
            CustomerId = customerId,
            CustomerName = "Lena Mobil",
            CashierId = "cashier",
            CashRegisterId = registerId,
            TotalAmount = 120.50m,
            TaxAmount = 20.08m,
            ReceiptNumber = "AT-DEL-1",
            TseSignature = "sig",
        });
        await db.SaveChangesAsync();

        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "user-1"),
            new Claim(ClaimTypes.Role, Roles.Manager),
        ], "Test"));

        var controller = new CustomerController(
            db,
            new GenericRepository<Customer>(db, Mock.Of<ILogger<GenericRepository<Customer>>>()),
            Mock.Of<IPaymentService>(),
            new CustomerService(db),
            Mock.Of<ILoyaltyService>(),
            Mock.Of<ICustomerExportService>(),
            TenantTestDoubles.SettingsResolverReturning(TestTenantId),
            new OperationLogService(db, new HttpContextAccessor { HttpContext = http }),
            Mock.Of<ILogger<CustomerController>>())
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };

        var result = await controller.Delete(customerId);
        Assert.IsType<OkObjectResult>(result);

        var stored = await db.Customers.SingleAsync(c => c.Id == customerId);
        Assert.False(stored.IsActive);
        Assert.Equal("Anonymous", stored.Name);
        Assert.Equal(string.Empty, stored.Email);
        Assert.Equal(string.Empty, stored.Phone);
        Assert.Equal(string.Empty, stored.Address);
        Assert.Equal(string.Empty, stored.TaxNumber);
        Assert.Equal(string.Empty, stored.Notes);
        Assert.Null(stored.BirthDate);
        Assert.Equal("K-000042", stored.CustomerNumber);
        Assert.Equal(CustomerCategory.VIP, stored.Category);
        Assert.Equal(9, stored.LoyaltyPoints);
        Assert.Equal(120.50m, stored.TotalSpent);
        Assert.Equal(4, stored.VisitCount);

        var payment = await db.PaymentDetails.SingleAsync(p => p.Id == paymentId);
        Assert.Equal(customerId, payment.CustomerId);
        Assert.Equal(120.50m, payment.TotalAmount);
        Assert.Equal(20.08m, payment.TaxAmount);
        Assert.Equal("AT-DEL-1", payment.ReceiptNumber);
        Assert.Equal("Lena Mobil", payment.CustomerName);

        var log = await db.OperationLogs.SingleAsync(o => o.EntityId == customerId.ToString("D"));
        Assert.Equal(OperationTypes.DeleteCustomer, log.OperationType);
        Assert.Equal(OperationEntityTypes.Customer, log.EntityType);
        Assert.Contains("Lena Mobil", log.BeforeState);
        Assert.Contains("Anonymous", log.AfterState);
    }
}
