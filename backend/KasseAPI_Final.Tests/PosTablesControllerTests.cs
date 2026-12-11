using System.Security.Claims;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Controllers;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs.PosTables;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.PosTables;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class EffectiveTableLayoutServiceTests
{
    [Fact]
    public async Task Get_EmptyPosTables_ReturnsEmpty()
    {
        await using var db = CreateContext(Guid.NewGuid());
        var service = new EffectiveTableLayoutService(db);

        var items = await service.GetEffectiveLayoutAsync(db.CurrentTenant(), "user-1");

        Assert.Empty(items);
    }

    [Fact]
    public async Task Get_NameFallback_UserThenTenantThenChromeThenTisch()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);
        var userTile = AddTable(db, tenantId, 1, "Saal");
        var tenantTile = AddTable(db, tenantId, 2, "Bar");
        var chromeTile = AddTable(db, tenantId, 3, null);
        var fallbackTile = AddTable(db, tenantId, 4, null);
        db.UserTableLayouts.Add(new UserTableLayout
        {
            TenantId = tenantId,
            UserId = "cashier",
            PosTableId = userTile.Id,
            Name = "Mein Tisch",
        });
        db.TenantVerticalOverrides.Add(new TenantVerticalOverride
        {
            TenantId = tenantId,
            OverridesJson = """{"posChrome":{"tableNames":["","", "Terrasse"]}}""",
        });
        await db.SaveChangesAsync();

        var items = await new EffectiveTableLayoutService(db).GetEffectiveLayoutAsync(tenantId, "cashier");

        Assert.Equal(4, items.Count);
        Assert.Equal(("Mein Tisch", "user", "tenant"), (items[0].Name, items[0].NameFrom, items[0].GeometryFrom));
        Assert.Equal(userTile.Id, items[0].Id);
        Assert.Equal(("Bar", "tenant"), (items[1].Name, items[1].NameFrom));
        Assert.Equal(tenantTile.Number, items[1].Number);
        Assert.Equal(("Terrasse", "chrome"), (items[2].Name, items[2].NameFrom));
        Assert.Equal(chromeTile.Number, items[2].Number);
        Assert.Equal(($"Tisch {fallbackTile.Number}", "fallback"), (items[3].Name, items[3].NameFrom));
    }

    [Fact]
    public async Task Get_UserGeometry_OverridesTenantPosition()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);
        var tile = AddTable(db, tenantId, 1, "Saal");
        tile.X = 10;
        tile.Y = 20;
        db.UserTableLayouts.Add(new UserTableLayout
        {
            TenantId = tenantId,
            UserId = "cashier",
            PosTableId = tile.Id,
            X = 5,
            Y = 6,
            Width = 44,
            Height = 80,
        });
        await db.SaveChangesAsync();

        var item = Assert.Single(await new EffectiveTableLayoutService(db).GetEffectiveLayoutAsync(tenantId, "cashier"));

        Assert.Equal("user", item.GeometryFrom);
        Assert.Equal("tenant", item.NameFrom);
        Assert.Equal((5, 6, 44, 80), (item.X, item.Y, item.Width, item.Height));
    }

    private static PosTable AddTable(AppDbContext db, Guid tenantId, int number, string? name)
    {
        var table = new PosTable
        {
            TenantId = tenantId,
            Number = number,
            Name = name,
            Width = 120,
            Height = 80,
            IsActive = true,
        };
        db.PosTables.Add(table);
        return table;
    }

    private static AppDbContext CreateContext(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"Layout_{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(tenantId));
    }
}

public sealed class PosTablesControllerTests
{
    [Fact]
    public async Task Get_WithoutOverride_ReturnsTenantName()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);
        db.PosTables.Add(new PosTable { TenantId = tenantId, Number = 1, Name = "Bar", Width = 120, Height = 80, IsActive = true });
        await db.SaveChangesAsync();
        var controller = Controller(db, "cashier");

        var result = await controller.Get(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var body = Assert.IsType<EffectiveTableLayoutResponse>(ok.Value);
        var item = Assert.Single(body.Items);
        Assert.Equal("Bar", item.Name);
        Assert.Equal("tenant", item.NameFrom);
    }

    [Fact]
    public async Task Get_WithOverride_ReturnsUserName()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);
        var tile = new PosTable { TenantId = tenantId, Number = 1, Name = "Bar", Width = 120, Height = 80, IsActive = true };
        db.PosTables.Add(tile);
        await db.SaveChangesAsync();
        db.UserTableLayouts.Add(new UserTableLayout
        {
            TenantId = tenantId,
            UserId = "cashier",
            PosTableId = tile.Id,
            Name = "Mein",
        });
        await db.SaveChangesAsync();

        var result = await Controller(db, "cashier").Get(CancellationToken.None);

        var body = Assert.IsType<EffectiveTableLayoutResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(("Mein", "user"), (body.Items[0].Name, body.Items[0].NameFrom));
    }

    [Fact]
    public async Task Put_ValidItem_UpsertsAndReturnsEffectiveLayout()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);
        var tile = new PosTable { TenantId = tenantId, Number = 1, Name = "Bar", Width = 120, Height = 80, IsActive = true };
        db.PosTables.Add(tile);
        await db.SaveChangesAsync();

        var result = await Controller(db, "cashier").Replace(new UpdateUserTableLayoutRequest
        {
            Items =
            [
                new UserTableLayoutItemRequest
                {
                    PosTableId = tile.Id,
                    Name = "Fenster",
                    X = 1,
                    Y = 2,
                    Width = 44,
                    Height = 80,
                },
            ],
        }, CancellationToken.None);

        var body = Assert.IsType<EffectiveTableLayoutResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("Fenster", body.Items[0].Name);
        Assert.Equal(1, await db.UserTableLayouts.CountAsync());
    }

    [Fact]
    public async Task Put_HalfGeometry_Returns400()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);
        var tile = new PosTable { TenantId = tenantId, Number = 1, Name = "Bar", IsActive = true };
        db.PosTables.Add(tile);
        await db.SaveChangesAsync();

        var result = await Controller(db, "cashier").Replace(Request(tile.Id, x: 1), CancellationToken.None);

        var bad = Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal("TABLE_LAYOUT_GEOMETRY", Assert.IsType<TableLayoutErrorDto>(bad.Value).Code);
    }

    [Fact]
    public async Task Put_Width43_Returns400()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);
        var tile = new PosTable { TenantId = tenantId, Number = 1, Name = "Bar", IsActive = true };
        db.PosTables.Add(tile);
        await db.SaveChangesAsync();

        var result = await Controller(db, "cashier").Replace(
            Request(tile.Id, x: 0, y: 0, width: 43, height: 80),
            CancellationToken.None);

        var bad = Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal("TABLE_LAYOUT_SIZE", Assert.IsType<TableLayoutErrorDto>(bad.Value).Code);
    }

    [Fact]
    public async Task Put_CrossTenantTable_Returns404()
    {
        var tenantId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"LayoutCtl_{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var foreignTile = new PosTable { TenantId = otherId, Number = 1, Name = "Fremd", IsActive = true };
        await using (var seed = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(otherId)))
        {
            seed.PosTables.Add(foreignTile);
            await seed.SaveChangesAsync();
        }

        await using var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(tenantId));
        var result = await Controller(db, "cashier").Replace(Request(foreignTile.Id, name: "Nein"), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task Put_AllNullItem_DeletesOverride()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);
        var tile = new PosTable { TenantId = tenantId, Number = 1, Name = "Bar", IsActive = true };
        db.PosTables.Add(tile);
        await db.SaveChangesAsync();
        db.UserTableLayouts.Add(new UserTableLayout
        {
            TenantId = tenantId,
            UserId = "cashier",
            PosTableId = tile.Id,
            Name = "Alt",
        });
        await db.SaveChangesAsync();

        var result = await Controller(db, "cashier").Replace(Request(tile.Id), CancellationToken.None);

        var body = Assert.IsType<EffectiveTableLayoutResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("tenant", body.Items[0].NameFrom);
        Assert.Equal(0, await db.UserTableLayouts.CountAsync());
    }

    [Fact]
    public async Task DeleteLayout_RemovesUserRows()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);
        var tile = new PosTable { TenantId = tenantId, Number = 1, Name = "Bar", IsActive = true };
        db.PosTables.Add(tile);
        await db.SaveChangesAsync();
        db.UserTableLayouts.Add(new UserTableLayout
        {
            TenantId = tenantId,
            UserId = "cashier",
            PosTableId = tile.Id,
            Name = "Alt",
        });
        await db.SaveChangesAsync();

        var result = await Controller(db, "cashier").Clear(CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal(0, await db.UserTableLayouts.CountAsync());
    }

    [Fact]
    public void Endpoints_UseTableViewAndTableManage()
    {
        Assert.Equal(AppPermissions.TableView, Permission(nameof(PosTablesController.Get)));
        Assert.Equal(AppPermissions.TableManage, Permission(nameof(PosTablesController.Replace)));
        Assert.Equal(AppPermissions.TableManage, Permission(nameof(PosTablesController.Clear)));
    }

    private static string Permission(string method) =>
        typeof(PosTablesController).GetMethod(method)!
            .GetCustomAttributes(typeof(HasPermissionAttribute), inherit: false)
            .Cast<HasPermissionAttribute>()
            .Single()
            .Permission;

    private static PosTablesController Controller(AppDbContext db, string userId)
    {
        var controller = new PosTablesController(new EffectiveTableLayoutService(db), db.CurrentAccessor());
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim("userId", userId)],
                    "test")),
            },
        };
        return controller;
    }

    private static UpdateUserTableLayoutRequest Request(
        Guid posTableId,
        string? name = null,
        int? x = null,
        int? y = null,
        int? width = null,
        int? height = null) =>
        new()
        {
            Items =
            [
                new UserTableLayoutItemRequest
                {
                    PosTableId = posTableId,
                    Name = name,
                    X = x,
                    Y = y,
                    Width = width,
                    Height = height,
                },
            ],
        };

    private static AppDbContext CreateContext(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"LayoutCtl_{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(tenantId));
    }
}

public sealed class AdminUserTableLayoutControllerTests
{
    [Fact]
    public async Task Delete_Member_RemovesRows()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);
        var tile = new PosTable { TenantId = tenantId, Number = 1, Name = "Bar", IsActive = true };
        db.PosTables.Add(tile);
        db.UserTenantMemberships.Add(new UserTenantMembership
        {
            TenantId = tenantId,
            UserId = "cashier",
            IsActive = true,
        });
        await db.SaveChangesAsync();
        db.UserTableLayouts.Add(new UserTableLayout
        {
            TenantId = tenantId,
            UserId = "cashier",
            PosTableId = tile.Id,
            Name = "Alt",
        });
        await db.SaveChangesAsync();

        var result = await Controller(db).Clear("cashier", CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal(0, await db.UserTableLayouts.CountAsync());
    }

    [Fact]
    public async Task Delete_UnknownUser_Returns404()
    {
        var tenantId = Guid.NewGuid();
        await using var db = CreateContext(tenantId);

        var result = await Controller(db).Clear("missing", CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public void Endpoint_RequiresPosUiManage()
    {
        var permission = typeof(AdminUserTableLayoutController).GetMethod(nameof(AdminUserTableLayoutController.Clear))!
            .GetCustomAttributes(typeof(HasPermissionAttribute), inherit: false)
            .Cast<HasPermissionAttribute>()
            .Single()
            .Permission;
        Assert.Equal(AppPermissions.PosUiManage, permission);
    }

    private static AdminUserTableLayoutController Controller(AppDbContext db) =>
        new(new EffectiveTableLayoutService(db), db.CurrentAccessor());

    private static AppDbContext CreateContext(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"LayoutAdmin_{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(tenantId));
    }
}

file static class LayoutTestContext
{
    public static Guid CurrentTenant(this AppDbContext db) =>
        db.CurrentAccessor().TenantId ?? throw new InvalidOperationException("Tenant accessor was empty.");

    public static ICurrentTenantAccessor CurrentAccessor(this AppDbContext db)
    {
        var field = typeof(AppDbContext).GetField("_tenantAccessor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        return (ICurrentTenantAccessor)field!.GetValue(db)!;
    }
}
