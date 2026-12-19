using System.Runtime.CompilerServices;
using System.Security.Claims;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Controllers;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Kitchen;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class PosKitchenOrdersApiTests
{
    private static readonly ConditionalWeakTable<AppDbContext, ICurrentTenantAccessor> Accessors = new();

    [Fact]
    public async Task Create_ThenList_UpdateStatus_WritesAuditAndHubEvents()
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantId);
        var registerId = SeedRegister(db, tenantId);
        await db.SaveChangesAsync();

        var audit = CreateAuditMock();
        var hub = new KitchenHubTestClient();
        var controller = CreateController(db, "cashier-1", tenantId, audit.Object, hub);

        var created = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                TableNumber = "12",
                Items =
                [
                    new CreateKitchenOrderItemRequest { ProductName = "Schnitzel", Quantity = 2 },
                ],
            },
            CancellationToken.None);

        var createdResult = Assert.IsType<CreatedResult>(created.Result);
        var dto = Assert.IsType<KitchenOrderDto>(createdResult.Value);
        Assert.Equal(KitchenOrderStatus.Pending, dto.Status);
        Assert.Equal("12", dto.TableNumber);
        Assert.Single(dto.Items);
        Assert.Single(hub.Created);
        Assert.Equal(dto.Id, hub.Created[0].Id);

        var list = await controller.List(status: null, from: null, to: null, CancellationToken.None);
        var listOk = Assert.IsType<OkObjectResult>(list.Result);
        var items = Assert.IsAssignableFrom<IReadOnlyList<KitchenOrderDto>>(listOk.Value);
        Assert.Single(items);

        var patched = await controller.UpdateStatus(
            dto.Id,
            new UpdateKitchenOrderStatusRequest { Status = KitchenOrderStatus.Ready },
            CancellationToken.None);
        var patchedOk = Assert.IsType<OkObjectResult>(patched.Result);
        var ready = Assert.IsType<KitchenOrderDto>(patchedOk.Value);
        Assert.Equal(KitchenOrderStatus.Ready, ready.Status);
        Assert.NotNull(ready.ReadyAtUtc);
        Assert.Single(hub.StatusChanged);

        VerifyAudit(audit, AuditEventType.KitchenOrderCreated, Times.Once());
        VerifyAudit(audit, AuditEventType.KitchenOrderStatusChanged, Times.Once());
        Assert.Equal(126, (int)AuditEventType.KitchenOrderCreated);
        Assert.Equal(127, (int)AuditEventType.KitchenOrderStatusChanged);
        Assert.Equal(128, (int)AuditEventType.KitchenOrderCancelled);
    }

    [Fact]
    public async Task UpdateItemStatus_BroadcastsItemEvent()
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantId);
        var registerId = SeedRegister(db, tenantId);
        await db.SaveChangesAsync();

        var hub = new KitchenHubTestClient();
        var controller = CreateController(db, "cashier-1", tenantId, hub: hub);
        var created = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Salat", Quantity = 1 }],
            },
            CancellationToken.None);
        var dto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(created.Result).Value);
        var itemId = Assert.Single(dto.Items).Id;

        var patched = await controller.UpdateItemStatus(
            dto.Id,
            itemId,
            new UpdateKitchenOrderItemStatusRequest { Status = KitchenOrderItemStatus.Preparing },
            CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(patched.Result);
        var updated = Assert.IsType<KitchenOrderDto>(ok.Value);
        Assert.Equal(KitchenOrderItemStatus.Preparing, Assert.Single(updated.Items).Status);
        Assert.Single(hub.ItemChanged);
        Assert.Equal(itemId, hub.ItemChanged[0].ItemId);
    }

    [Fact]
    public async Task CrossTenant_ListUpdateDelete_Return404()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantA);
        SeedTenant(db, tenantB);
        var registerId = SeedRegister(db, tenantA);
        await db.SaveChangesAsync();

        var actorA = CreateController(db, "cashier-a", tenantA);
        var created = await actorA.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Suppe", Quantity = 1 }],
            },
            CancellationToken.None);
        var dto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(created.Result).Value);

        var actorB = CreateController(db, "cashier-b", tenantB);
        var list = await actorB.List(null, null, null, CancellationToken.None);
        var listOk = Assert.IsType<OkObjectResult>(list.Result);
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<KitchenOrderDto>>(listOk.Value));

        var patch = await actorB.UpdateStatus(
            dto.Id,
            new UpdateKitchenOrderStatusRequest { Status = KitchenOrderStatus.Ready },
            CancellationToken.None);
        Assert.IsType<NotFoundResult>(patch.Result);

        var delete = await actorB.Cancel(dto.Id, CancellationToken.None);
        Assert.IsType<NotFoundResult>(delete.Result);
    }

    [Fact]
    public async Task Cancel_WritesCancelledAudit_AndRejectsServed()
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantId);
        var registerId = SeedRegister(db, tenantId);
        await db.SaveChangesAsync();

        var audit = CreateAuditMock();
        var controller = CreateController(db, "cashier-1", tenantId, audit.Object, role: Roles.Manager);
        var created = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Pizza", Quantity = 1 }],
            },
            CancellationToken.None);
        var dto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(created.Result).Value);

        var cancelled = await controller.Cancel(dto.Id, CancellationToken.None);
        var cancelledOk = Assert.IsType<OkObjectResult>(cancelled.Result);
        Assert.Equal(KitchenOrderStatus.Cancelled, Assert.IsType<KitchenOrderDto>(cancelledOk.Value).Status);
        VerifyAudit(audit, AuditEventType.KitchenOrderCancelled, Times.Once());

        var servedCreate = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Pasta", Quantity = 1 }],
            },
            CancellationToken.None);
        var servedDto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(servedCreate.Result).Value);
        await controller.UpdateStatus(
            servedDto.Id,
            new UpdateKitchenOrderStatusRequest { Status = KitchenOrderStatus.Ready },
            CancellationToken.None);
        await controller.UpdateStatus(
            servedDto.Id,
            new UpdateKitchenOrderStatusRequest { Status = KitchenOrderStatus.Served },
            CancellationToken.None);
        var reject = await controller.Cancel(servedDto.Id, CancellationToken.None);
        var bad = Assert.IsType<ObjectResult>(reject.Result);
        Assert.Equal(StatusCodes.Status400BadRequest, bad.StatusCode);
        Assert.Equal(KitchenOrderErrorCodes.AlreadyServed, Assert.IsType<KitchenOrderErrorDto>(bad.Value).Code);
    }

    [Fact]
    public async Task List_OmitsCompletedAndCancelled_UnlessStatusIsRequested()
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantId);
        var registerId = SeedRegister(db, tenantId);
        await db.SaveChangesAsync();

        var controller = CreateController(db, "cashier-1", tenantId, role: Roles.Manager);
        var open = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                TableNumber = "3",
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Suppe", Quantity = 1 }],
            },
            CancellationToken.None);
        var openDto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(open.Result).Value);

        var cancelled = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Pizza", Quantity = 1 }],
            },
            CancellationToken.None);
        var cancelledDto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(cancelled.Result).Value);
        await controller.Cancel(cancelledDto.Id, CancellationToken.None);

        var paid = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                TableNumber = "4",
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Salat", Quantity = 1 }],
            },
            CancellationToken.None);
        var paidDto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(paid.Result).Value);
        var paidRow = await db.KitchenOrders.SingleAsync(row => row.Id == paidDto.Id);
        paidRow.Status = KitchenOrderStatus.Completed;
        await db.SaveChangesAsync();

        var rejectCompleted = await controller.UpdateStatus(
            openDto.Id,
            new UpdateKitchenOrderStatusRequest { Status = KitchenOrderStatus.Completed },
            CancellationToken.None);
        var bad = Assert.IsType<ObjectResult>(rejectCompleted.Result);
        Assert.Equal(StatusCodes.Status400BadRequest, bad.StatusCode);
        Assert.Equal(KitchenOrderErrorCodes.InvalidStatus, Assert.IsType<KitchenOrderErrorDto>(bad.Value).Code);

        var list = await controller.List(status: null, from: null, to: null, CancellationToken.None);
        var items = Assert.IsAssignableFrom<IReadOnlyList<KitchenOrderDto>>(Assert.IsType<OkObjectResult>(list.Result).Value);
        Assert.Single(items);
        Assert.Equal(openDto.Id, items[0].Id);

        var completedOnly = await controller.List(status: "Completed", from: null, to: null, CancellationToken.None);
        var completedItems = Assert.IsAssignableFrom<IReadOnlyList<KitchenOrderDto>>(
            Assert.IsType<OkObjectResult>(completedOnly.Result).Value);
        Assert.Single(completedItems);
        Assert.Equal(paidDto.Id, completedItems[0].Id);
    }

    [Fact]
    public async Task List_OmitsOrdersOlderThanAutoClearMinutes()
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantId);
        var registerId = SeedRegister(db, tenantId);
        db.CompanySettings.Add(new CompanySettings
        {
            TenantId = tenantId,
            CompanyName = "Cafe Wien GmbH",
            CompanyAddress = "Hauptstraße 1, 1010 Wien",
            CompanyTaxNumber = "ATU12345678",
            BusinessHours = new Dictionary<string, string>(),
            Currency = "EUR",
            Language = "de-DE",
            TimeZone = "Europe/Vienna",
            DateFormat = "dd.MM.yyyy",
            TimeFormat = "HH:mm:ss",
            TaxCalculationMethod = "Standard",
            InvoiceNumbering = "Sequential",
            ReceiptNumbering = "Sequential",
            DefaultPaymentMethod = "Cash",
            KitchenOrderAutoClearMinutes = 30,
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, "cashier-1", tenantId, role: Roles.Cashier);
        var fresh = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                TableNumber = "1",
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Suppe", Quantity = 1 }],
            },
            CancellationToken.None);
        var freshDto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(fresh.Result).Value);

        var stale = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                TableNumber = "2",
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Salat", Quantity = 1 }],
            },
            CancellationToken.None);
        var staleDto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(stale.Result).Value);
        var staleRow = await db.KitchenOrders.SingleAsync(row => row.Id == staleDto.Id);
        staleRow.CreatedAtUtc = DateTime.UtcNow.AddMinutes(-31);
        await db.SaveChangesAsync();

        var list = await controller.List(status: null, from: null, to: null, CancellationToken.None);
        var items = Assert.IsAssignableFrom<IReadOnlyList<KitchenOrderDto>>(
            Assert.IsType<OkObjectResult>(list.Result).Value);
        Assert.Single(items);
        Assert.Equal(freshDto.Id, items[0].Id);

        var settings = await controller.GetSettings(CancellationToken.None);
        var settingsDto = Assert.IsType<KitchenSettingsDto>(Assert.IsType<OkObjectResult>(settings.Result).Value);
        Assert.Equal(30, settingsDto.AutoClearMinutes);
    }

    [Fact]
    public async Task List_OmitsOrdersOlderThanDateWindow_BeforeRowLimit()
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantId);
        var registerId = SeedRegister(db, tenantId);
        db.CompanySettings.Add(new CompanySettings
        {
            TenantId = tenantId,
            CompanyName = "Cafe Wien GmbH",
            CompanyAddress = "Hauptstraße 1, 1010 Wien",
            CompanyTaxNumber = "ATU12345678",
            BusinessHours = new Dictionary<string, string>(),
            Currency = "EUR",
            Language = "de-DE",
            TimeZone = "Europe/Vienna",
            DateFormat = "dd.MM.yyyy",
            TimeFormat = "HH:mm:ss",
            TaxCalculationMethod = "Standard",
            InvoiceNumbering = "Sequential",
            ReceiptNumbering = "Sequential",
            DefaultPaymentMethod = "Cash",
            // Keep auto-clear wider than the list window so this test isolates the date window.
            KitchenOrderAutoClearMinutes = 8 * 24 * 60,
        });
        await db.SaveChangesAsync();

        var controller = CreateController(
            db,
            "cashier-1",
            tenantId,
            role: Roles.Cashier,
            listOptions: new KitchenListOptions { ListWindowDays = 7 });

        var recent = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                TableNumber = "1",
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Suppe", Quantity = 1 }],
            },
            CancellationToken.None);
        var recentDto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(recent.Result).Value);
        var recentRow = await db.KitchenOrders.SingleAsync(row => row.Id == recentDto.Id);
        recentRow.CreatedAtUtc = DateTime.UtcNow.AddDays(-6);
        await db.SaveChangesAsync();

        var stale = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                TableNumber = "2",
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Salat", Quantity = 1 }],
            },
            CancellationToken.None);
        var staleDto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(stale.Result).Value);
        var staleRow = await db.KitchenOrders.SingleAsync(row => row.Id == staleDto.Id);
        staleRow.CreatedAtUtc = DateTime.UtcNow.AddDays(-8);
        await db.SaveChangesAsync();

        var list = await controller.List(status: null, from: null, to: null, CancellationToken.None);
        var items = Assert.IsAssignableFrom<IReadOnlyList<KitchenOrderDto>>(
            Assert.IsType<OkObjectResult>(list.Result).Value);
        Assert.Single(items);
        Assert.Equal(recentDto.Id, items[0].Id);
    }

    [Fact]
    public async Task MissingTenant_Returns404()
    {
        await using var db = await CreateDbAsync(null);
        var controller = CreateController(db, "cashier-1", tenantId: null);
        var list = await controller.List(null, null, null, CancellationToken.None);
        Assert.IsType<NotFoundResult>(list.Result);
    }

    [Fact]
    public async Task Create_WithoutCartId_LinksActiveCartByTableNumber()
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantId);
        var registerId = SeedRegister(db, tenantId);
        var productId = Guid.NewGuid();
        var cart = new Cart
        {
            CartId = "cart-table-9",
            TableNumber = 9,
            UserId = "cashier-1",
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2),
        };
        db.Carts.Add(cart);
        db.CartItems.Add(new CartItem
        {
            CartId = cart.CartId,
            ProductId = productId,
            Quantity = 1,
            UnitPrice = 12m,
        });
        await db.SaveChangesAsync();

        var controller = CreateController(db, "cashier-1", tenantId, role: Roles.Cashier);
        var created = await controller.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                TableNumber = "9",
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Schnitzel", Quantity = 1, ProductId = productId }],
            },
            CancellationToken.None);

        var dto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(created.Result).Value);
        Assert.Equal(cart.Id, dto.CartId);
        Assert.Equal(cart.Id, (await db.KitchenOrders.SingleAsync(row => row.Id == dto.Id)).CartId);
    }

    [Fact]
    public async Task Served_LeavesTableCartActive_SoRechnungCanLoadItems()
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantId);
        var registerId = SeedRegister(db, tenantId);
        var productId = Guid.NewGuid();
        var cart = new Cart
        {
            CartId = "cart-served-1",
            TableNumber = 7,
            UserId = "cashier-1",
            Status = CartStatus.Active,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddHours(2),
        };
        db.Carts.Add(cart);
        db.CartItems.Add(new CartItem
        {
            CartId = cart.CartId,
            ProductId = productId,
            Quantity = 2,
            UnitPrice = 10m,
        });
        await db.SaveChangesAsync();

        var kitchen = CreateController(db, "chef-1", tenantId, role: Roles.Kitchen);
        var created = await kitchen.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                CartId = cart.Id,
                TableNumber = "7",
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Schnitzel", Quantity = 2, ProductId = productId }],
            },
            CancellationToken.None);
        var dto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(created.Result).Value);

        Assert.Equal(StatusCodes.Status200OK, await OrderStatusCode(kitchen, dto.Id, KitchenOrderStatus.InPreparation));
        Assert.Equal(StatusCodes.Status200OK, await OrderStatusCode(kitchen, dto.Id, KitchenOrderStatus.Ready));

        var waiter = CreateController(db, "waiter-1", tenantId, role: Roles.Waiter);
        var served = await waiter.UpdateStatus(
            dto.Id,
            new UpdateKitchenOrderStatusRequest { Status = KitchenOrderStatus.Served },
            CancellationToken.None);
        Assert.Equal(
            KitchenOrderStatus.Served,
            Assert.IsType<KitchenOrderDto>(Assert.IsType<OkObjectResult>(served.Result).Value).Status);

        var stored = await db.Carts.Include(row => row.Items).SingleAsync(row => row.CartId == cart.CartId);
        Assert.Equal(CartStatus.Active, stored.Status);
        Assert.Equal(2, Assert.Single(stored.Items).Quantity);
    }

    private static async Task<int> OrderStatusCode(
        PosKitchenOrdersController controller,
        Guid orderId,
        KitchenOrderStatus status)
    {
        var result = await controller.UpdateStatus(
            orderId,
            new UpdateKitchenOrderStatusRequest { Status = status },
            CancellationToken.None);
        return result.Result switch
        {
            OkObjectResult ok => ok.StatusCode ?? StatusCodes.Status200OK,
            ObjectResult problem => problem.StatusCode ?? 0,
            _ => 0,
        };
    }

    [Fact]
    public void CreateRequiresCartView_ListRequiresKitchenView()
    {
        var create = typeof(PosKitchenOrdersController)
            .GetMethod(nameof(PosKitchenOrdersController.Create))!
            .GetCustomAttributes(typeof(HasPermissionAttribute), inherit: true)
            .Cast<HasPermissionAttribute>()
            .Single();
        Assert.Equal(AppPermissions.CartView, create.Permission);

        var list = typeof(PosKitchenOrdersController)
            .GetMethod(nameof(PosKitchenOrdersController.List))!
            .GetCustomAttributes(typeof(HasPermissionAttribute), inherit: true)
            .Cast<HasPermissionAttribute>()
            .Single();
        Assert.Equal(AppPermissions.KitchenView, list.Permission);

        var cancel = typeof(PosKitchenOrdersController)
            .GetMethod(nameof(PosKitchenOrdersController.Cancel))!
            .GetCustomAttributes(typeof(HasPermissionAttribute), inherit: true)
            .Cast<HasPermissionAttribute>()
            .Single();
        Assert.Equal(AppPermissions.CartView, cancel.Permission);
    }

    [Fact]
    public async Task Cancel_RequiresPaymentCancelOrOrderCancel()
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantId);
        var registerId = SeedRegister(db, tenantId);
        await db.SaveChangesAsync();

        var creator = CreateController(db, "cashier-1", tenantId, role: Roles.Cashier);
        var created = await creator.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Suppe", Quantity = 1 }],
            },
            CancellationToken.None);
        var dto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(created.Result).Value);

        var cartViewOnly = CreateController(
            db,
            "viewer-1",
            tenantId,
            role: Roles.Cashier,
            permissions: [AppPermissions.CartView]);
        var denied = await cartViewOnly.Cancel(dto.Id, CancellationToken.None);
        var forbidden = Assert.IsType<ObjectResult>(denied.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
        Assert.Equal(KitchenOrderErrorCodes.Forbidden, Assert.IsType<KitchenOrderErrorDto>(forbidden.Value).Code);

        var stillOpen = await db.KitchenOrders.SingleAsync(row => row.Id == dto.Id);
        Assert.Equal(KitchenOrderStatus.Pending, stillOpen.Status);

        var canceller = CreateController(
            db,
            "cashier-2",
            tenantId,
            role: Roles.Cashier,
            permissions: [AppPermissions.CartView, AppPermissions.PaymentCancel]);
        var cancelled = await canceller.Cancel(dto.Id, CancellationToken.None);
        var cancelledOk = Assert.IsType<OkObjectResult>(cancelled.Result);
        Assert.Equal(KitchenOrderStatus.Cancelled, Assert.IsType<KitchenOrderDto>(cancelledOk.Value).Status);
    }

    [Fact]
    public void KitchenHub_IsTenantGroupOnly()
    {
        var tenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        Assert.Equal("/hubs/kitchen", KasseAPI_Final.Hubs.KitchenHub.HubPath);
        Assert.Equal($"kitchen:{tenantId:D}", KasseAPI_Final.Hubs.KitchenHub.TenantGroup(tenantId));
    }

    private static async Task<AppDbContext> CreateDbAsync(Guid? tenantId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"KitchenOrders_{Guid.NewGuid():N}")
            .Options;
        var accessor = TenantTestDoubles.TenantAccessorReturning(tenantId);
        var db = new AppDbContext(options, accessor);
        Accessors.Add(db, accessor);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    [Fact]
    public async Task ItemTransitions_WaiterServes_KitchenRecalls_CashierForbidden()
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbAsync(tenantId);
        var registerId = SeedRegister(db, tenantId);
        await db.SaveChangesAsync();

        var kitchen = CreateController(db, "chef-1", tenantId, role: Roles.Kitchen);
        var created = await kitchen.Create(
            new CreateKitchenOrderRequest
            {
                CashRegisterId = registerId,
                Items = [new CreateKitchenOrderItemRequest { ProductName = "Salat", Quantity = 1 }],
            },
            CancellationToken.None);
        var dto = Assert.IsType<KitchenOrderDto>(Assert.IsType<CreatedResult>(created.Result).Value);
        var itemId = Assert.Single(dto.Items).Id;

        Assert.Equal(StatusCodes.Status200OK, await ItemStatusCode(kitchen, dto.Id, itemId, KitchenOrderItemStatus.Preparing));
        Assert.Equal(StatusCodes.Status200OK, await ItemStatusCode(kitchen, dto.Id, itemId, KitchenOrderItemStatus.Ready));
        Assert.Equal(StatusCodes.Status403Forbidden, await ItemStatusCode(kitchen, dto.Id, itemId, KitchenOrderItemStatus.Served));
        Assert.Equal(StatusCodes.Status200OK, await ItemStatusCode(kitchen, dto.Id, itemId, KitchenOrderItemStatus.Preparing));
        Assert.Equal(StatusCodes.Status200OK, await ItemStatusCode(kitchen, dto.Id, itemId, KitchenOrderItemStatus.Ready));

        var waiter = CreateController(db, "waiter-1", tenantId, role: Roles.Waiter);
        Assert.Equal(StatusCodes.Status403Forbidden, await ItemStatusCode(waiter, dto.Id, itemId, KitchenOrderItemStatus.Preparing));
        Assert.Equal(StatusCodes.Status200OK, await ItemStatusCode(waiter, dto.Id, itemId, KitchenOrderItemStatus.Served));
        Assert.Equal(StatusCodes.Status403Forbidden, await ItemStatusCode(waiter, dto.Id, itemId, KitchenOrderItemStatus.Ready));

        Assert.Equal(StatusCodes.Status200OK, await ItemStatusCode(kitchen, dto.Id, itemId, KitchenOrderItemStatus.Ready));

        var cashier = CreateController(db, "cashier-1", tenantId, role: Roles.Cashier);
        Assert.Equal(StatusCodes.Status403Forbidden, await ItemStatusCode(cashier, dto.Id, itemId, KitchenOrderItemStatus.Preparing));
        Assert.Equal(StatusCodes.Status403Forbidden, await ItemStatusCode(cashier, dto.Id, itemId, KitchenOrderItemStatus.Served));
    }

    private static async Task<int> ItemStatusCode(
        PosKitchenOrdersController controller,
        Guid orderId,
        Guid itemId,
        KitchenOrderItemStatus status)
    {
        var result = await controller.UpdateItemStatus(
            orderId,
            itemId,
            new UpdateKitchenOrderItemStatusRequest { Status = status },
            CancellationToken.None);
        return result.Result switch
        {
            OkObjectResult ok => ok.StatusCode ?? StatusCodes.Status200OK,
            ObjectResult problem => problem.StatusCode ?? 0,
            _ => 0,
        };
    }

    private static PosKitchenOrdersController CreateController(
        AppDbContext db,
        string actorId,
        Guid? tenantId = null,
        IAuditLogService? audit = null,
        IKitchenOrderBroadcaster? hub = null,
        string role = Roles.Kitchen,
        string[]? permissions = null,
        KitchenListOptions? listOptions = null)
    {
        var accessor = Accessors.GetValue(
            db,
            _ => throw new InvalidOperationException("Tenant accessor was not registered for the test context."));
        if (accessor is TenantTestDoubles.MutableTenantAccessor mutable)
            mutable.TenantId = tenantId ?? mutable.TenantId;

        var service = new KitchenOrderService(
            db,
            accessor,
            audit ?? CreateAuditMock().Object,
            hub ?? new KitchenHubTestClient(),
            Mock.Of<ILogger<KitchenOrderService>>(),
            listOptions is null ? null : Options.Create(listOptions));
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, actorId),
            new(ClaimTypes.Role, role),
        };
        if (permissions is not null)
        {
            foreach (var permission in permissions)
                claims.Add(new Claim(PermissionCatalog.PermissionClaimType, permission));
        }

        return new PosKitchenOrdersController(service, accessor)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "test")),
                },
            },
        };
    }

    private static Guid SeedRegister(AppDbContext db, Guid tenantId)
    {
        SeedTenant(db, tenantId);
        var registerId = Guid.NewGuid();
        db.CashRegisters.Add(new CashRegister
        {
            Id = registerId,
            TenantId = tenantId,
            RegisterNumber = $"K-{registerId:N}"[..8],
            Location = "Wien",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Open,
            CreatedAt = DateTime.UtcNow,
            IsActive = true,
        });
        return registerId;
    }

    private static void SeedTenant(AppDbContext db, Guid tenantId)
    {
        if (db.Tenants.Local.Any(tenant => tenant.Id == tenantId)
            || db.Tenants.IgnoreQueryFilters().Any(tenant => tenant.Id == tenantId))
            return;
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Name = $"Tenant {tenantId:N}",
            Slug = $"t-{tenantId:N}"[..20],
            Status = TenantStatuses.Active,
            IsActive = true,
        });
    }

    private static Mock<IAuditLogService> CreateAuditMock()
    {
        var audit = new Mock<IAuditLogService>();
        audit.Setup(logger => logger.LogSystemOperationAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()))
            .ReturnsAsync(new AuditLog());
        return audit;
    }

    private static void VerifyAudit(Mock<IAuditLogService> audit, AuditEventType actionType, Times times)
    {
        audit.Verify(
            logger => logger.LogSystemOperationAsync(
                It.IsAny<string>(),
                nameof(KitchenOrder),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                AuditLogStatus.Success,
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                actionType,
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()),
            times);
    }
}

public sealed class KitchenHubTestClient : IKitchenOrderBroadcaster
{
    public List<KitchenOrderDto> Created { get; } = [];
    public List<KitchenOrderDto> StatusChanged { get; } = [];
    public List<(KitchenOrderDto Order, Guid ItemId)> ItemChanged { get; } = [];

    public Task OrderCreatedAsync(KitchenOrderDto order, CancellationToken cancellationToken)
    {
        Created.Add(order);
        return Task.CompletedTask;
    }

    public Task OrderStatusChangedAsync(KitchenOrderDto order, CancellationToken cancellationToken)
    {
        StatusChanged.Add(order);
        return Task.CompletedTask;
    }

    public Task ItemStatusChangedAsync(KitchenOrderDto order, Guid itemId, CancellationToken cancellationToken)
    {
        ItemChanged.Add((order, itemId));
        return Task.CompletedTask;
    }
}
