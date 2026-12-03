using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Controllers;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.Reports;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>Kestrel's response stream throws on <see cref="Stream.Write"/>.</summary>
file sealed class SyncRejectingStream : Stream
{
    private readonly MemoryStream _inner = new();

    public byte[] ToArray() => _inner.ToArray();

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => _inner.Length;
    public override long Position
    {
        get => _inner.Position;
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new InvalidOperationException("Synchronous operations are disallowed.");

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        _inner.Write(buffer, offset, count);
        return Task.CompletedTask;
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        _inner.Write(buffer.Span);
        return ValueTask.CompletedTask;
    }
}

public sealed class SalesDetailedReportServiceTests
{
    [Fact]
    public async Task ProductGroup_SumsLines_AndSkipsStornoSpecialAndOutOfRange()
    {
        await using var db = CreateDb();
        var registerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        db.CashRegisters.Add(Register(registerId));
        db.Products.Add(Product(productId, "Kaffee", "Getränke"));
        var inRange = new DateTime(2026, 6, 2, 10, 0, 0, DateTimeKind.Utc);
        db.PaymentDetails.Add(Sale(registerId, inRange, "R-1", 12m, 2m, PaymentMethod.Cash, TaxTypes.Standard, Items(productId, "Kaffee", 2, 12m, 2m, 10m)));
        db.PaymentDetails.Add(Sale(registerId, inRange.AddHours(1), "R-2", 6m, 1m, PaymentMethod.Card, TaxTypes.Standard, Items(productId, "Kaffee", 1, 6m, 1m, 5m)));
        db.PaymentDetails.Add(Sale(registerId, inRange, "R-STORNO", -12m, -2m, PaymentMethod.Cash, TaxTypes.Standard, Items(productId, "Kaffee", -2, -12m, -2m, -10m), storno: true));
        db.PaymentDetails.Add(Special(registerId, inRange));
        db.PaymentDetails.Add(Sale(
            registerId,
            new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc),
            "R-OUT",
            100m,
            0m,
            PaymentMethod.Cash,
            TaxTypes.ZeroRate,
            Items(productId, "Kaffee", 9, 100m, 0m, 100m)));
        await db.SaveChangesAsync();

        var report = await new SalesDetailedReportService(db).GetAsync(
            new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc),
            SalesReportGroupBy.Product,
            registerId,
            FiscalPaymentReportQuery.MaxJsonGroups);

        var row = Assert.Single(report.Rows);
        Assert.Equal("Kaffee", row.Name);
        Assert.Equal("Kaffee", row.ProductName);
        Assert.Equal(3m, row.Quantity);
        Assert.Equal(18m, row.Gross);
        Assert.Equal(15m, row.Net);
        Assert.Equal(3m, row.Vat);
        Assert.Null(row.Date);
        Assert.Equal(2, report.Totals.ReceiptCount);
        Assert.Equal(18m, report.Totals.Gross);
    }

    [Fact]
    public async Task CategoryGroup_UsesCatalogCategory_AndDayGroup_UsesViennaDate()
    {
        await using var db = CreateDb();
        var registerId = Guid.NewGuid();
        var coffeeId = Guid.NewGuid();
        var cakeId = Guid.NewGuid();
        db.CashRegisters.Add(Register(registerId));
        db.Categories.Add(Category(out var drinksId, "Getränke"));
        db.Categories.Add(Category(out var foodId, "Speisen"));
        db.Products.Add(Product(coffeeId, "Kaffee", "ignored", drinksId));
        db.Products.Add(Product(cakeId, "Kuchen", "ignored", foodId));
        db.PaymentDetails.Add(Sale(
            registerId,
            new DateTime(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc),
            "R-DAY",
            11m,
            1m,
            PaymentMethod.Cash,
            TaxTypes.Reduced,
            Items(coffeeId, "Kaffee", 1, 11m, 1m, 10m, TaxTypes.Reduced)));
        db.PaymentDetails.Add(Sale(
            registerId,
            new DateTime(2026, 1, 15, 23, 30, 0, DateTimeKind.Utc),
            "R-NIGHT",
            20m,
            2m,
            PaymentMethod.Card,
            TaxTypes.Reduced,
            Items(cakeId, "Kuchen", 2, 20m, 2m, 18m, TaxTypes.Reduced)));
        await db.SaveChangesAsync();

        var service = new SalesDetailedReportService(db);
        var from = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
        var byCategory = await service.GetAsync(from, to, "category", null, 100);
        Assert.Equal(2, byCategory.Rows.Count);
        Assert.Contains(byCategory.Rows, row => row.Name == "Getränke" && row.Quantity == 1m && row.Gross == 11m);
        Assert.Contains(byCategory.Rows, row => row.Name == "Speisen" && row.Quantity == 2m && row.Gross == 20m);

        var byDay = await service.GetAsync(from, to, "day", registerId, 100);
        Assert.Equal(2, byDay.Rows.Count);
        Assert.Equal(new DateOnly(2026, 1, 15), byDay.Rows[0].Date);
        Assert.Equal("2026-01-15", byDay.Rows[0].Name);
        Assert.Equal(11m, byDay.Rows[0].Gross);
        Assert.Equal(new DateOnly(2026, 1, 16), byDay.Rows[1].Date);
        Assert.Equal("2026-01-16", byDay.Rows[1].Name);
        Assert.Equal(20m, byDay.Rows[1].Gross);
    }

    [Fact]
    public async Task MissingItems_AreReportedAsUnitemized_AndForeignRegisterIsHidden()
    {
        await using var db = CreateDb();
        var own = Guid.NewGuid();
        var foreign = Guid.NewGuid();
        db.CashRegisters.Add(Register(own));
        db.CashRegisters.Add(Register(foreign, Guid.NewGuid()));
        db.PaymentDetails.Add(Sale(own, new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc), "R-OWN", 10m, 0m, PaymentMethod.Cash, TaxTypes.ZeroRate, "[]"));
        db.PaymentDetails.Add(Sale(foreign, new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc), "R-FOREIGN", 99m, 0m, PaymentMethod.Cash, TaxTypes.ZeroRate, "[]"));
        await db.SaveChangesAsync();

        var report = await new SalesDetailedReportService(db).GetAsync(
            new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc),
            SalesReportGroupBy.Product,
            null,
            100);

        var row = Assert.Single(report.Rows);
        Assert.Equal(SalesDetailedReportService.UnitemizedName, row.Name);
        Assert.Equal(10m, row.Gross);
        Assert.Equal(1, report.Totals.ReceiptCount);
    }

    [Fact]
    public async Task Export_WritesCsvAndXlsx()
    {
        await using var db = CreateDb();
        var registerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        db.CashRegisters.Add(Register(registerId));
        db.Products.Add(Product(productId, "Tee", "Getränke"));
        db.PaymentDetails.Add(Sale(
            registerId,
            new DateTime(2026, 4, 4, 9, 0, 0, DateTimeKind.Utc),
            "R-TEE",
            5m,
            0.83m,
            PaymentMethod.Cash,
            TaxTypes.Standard,
            Items(productId, "Tee", 1, 5m, 0.83m, 4.17m)));
        await db.SaveChangesAsync();

        var service = new SalesDetailedReportService(db);
        var from = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 4, 30, 0, 0, 0, DateTimeKind.Utc);

        await using var csv = new MemoryStream();
        await service.WriteExportAsync(csv, from, to, "product", "csv", registerId);
        var text = Encoding.UTF8.GetString(csv.ToArray());
        Assert.StartsWith("\uFEFF", text, StringComparison.Ordinal);
        Assert.Contains("name;quantity;gross;net;vat;date", text, StringComparison.Ordinal);
        Assert.Contains("Tee;1;5.00;4.17;0.83;", text, StringComparison.Ordinal);

        await using var xlsx = new MemoryStream();
        await service.WriteExportAsync(xlsx, from, to, "product", "xlsx", null);
        Assert.Equal((byte)'P', xlsx.ToArray()[0]);
        Assert.Equal((byte)'K', xlsx.ToArray()[1]);

        using var asyncOnly = new SyncRejectingStream();
        await service.WriteExportAsync(asyncOnly, from, to, "product", "xlsx", null);
        var asyncBytes = asyncOnly.ToArray();
        Assert.Equal((byte)'P', asyncBytes[0]);
        Assert.Equal((byte)'K', asyncBytes[1]);
    }

    [Fact]
    public async Task DailySummary_ReturnsHeaderTotalTopProductsAndVat()
    {
        await using var db = CreateDb();
        var registerId = Guid.NewGuid();
        db.CashRegisters.Add(Register(registerId));
        var day = new DateTime(2026, 5, 5, 11, 0, 0, DateTimeKind.Utc);
        for (var i = 1; i <= 6; i++)
        {
            var productId = Guid.NewGuid();
            db.Products.Add(Product(productId, "P" + i, "Bar"));
            var gross = i * 10m;
            var vat = i * 1m;
            db.PaymentDetails.Add(Sale(
                registerId,
                day,
                "R-" + i,
                gross,
                vat,
                PaymentMethod.Cash,
                TaxTypes.Reduced,
                Items(productId, "P" + i, i, gross, vat, gross - vat, TaxTypes.Reduced)));
        }

        await db.SaveChangesAsync();

        var summary = await new SalesDetailedReportService(db).GetDailyAsync(new DateOnly(2026, 5, 5), registerId);
        Assert.Equal(6, summary.ReceiptCount);
        Assert.Equal(210m, summary.TotalSales);
        Assert.Equal(5, summary.TopProducts.Count);
        Assert.Equal("P6", summary.TopProducts[0].Name);
        Assert.DoesNotContain(summary.TopProducts, row => row.Name == "P1");
        Assert.Contains(summary.VatBreakdown, row => row.RateLabel == "10%" && row.Vat == 21m);
    }

    [Fact]
    public async Task InvalidGroupAndOversizedRange_Throw()
    {
        await using var db = CreateDb();
        var service = new SalesDetailedReportService(db);
        var from = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var group = await Assert.ThrowsAsync<SalesReportValidationException>(() =>
            service.GetAsync(from, from.AddDays(2), "cashier", null, 10));
        Assert.Equal("INVALID_GROUP", group.Code);

        var range = await Assert.ThrowsAsync<SalesReportValidationException>(() =>
            service.GetAsync(from, from.AddDays(400), "product", null, 10));
        Assert.Equal("RANGE_TOO_LARGE", range.Code);

        var format = Assert.Throws<SalesReportValidationException>(() =>
            SalesDetailedReportService.NormalizeFormat("pdf"));
        Assert.Equal("INVALID_FORMAT", format.Code);
    }

    [Fact]
    public void Endpoints_DeclareRoutesAndPermissions()
    {
        AssertPermission(typeof(AdminSalesDetailedReportController), "Get", AppPermissions.ReportView, "sales-detailed");
        AssertPermission(typeof(AdminSalesDetailedReportController), "Export", AppPermissions.ReportExport, "sales-detailed/export");
        AssertPermission(typeof(AdminAccountingExportController), "Export", AppPermissions.ReportExport, "export");
        AssertPermission(typeof(PosDailySalesController), nameof(PosDailySalesController.GetTagesumsatz), AppPermissions.ReportView, "tagesumsatz");

        Assert.Equal("api/admin/reports", Route(typeof(AdminSalesDetailedReportController)));
        Assert.Equal("api/admin/accounting", Route(typeof(AdminAccountingExportController)));
        Assert.Equal("api/pos/reports", Route(typeof(PosDailySalesController)));
    }

    private static void AssertPermission(Type controller, string methodName, string permission, string template)
    {
        var method = controller.GetMethod(methodName);
        Assert.NotNull(method);
        var auth = method!.GetCustomAttribute<HasPermissionAttribute>();
        Assert.NotNull(auth);
        Assert.Equal(permission, auth!.Permission);
        var get = method.GetCustomAttribute<HttpGetAttribute>();
        Assert.Equal(template, get?.Template);
    }

    private static string? Route(Type controller) =>
        controller.GetCustomAttribute<RouteAttribute>()?.Template;

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"SalesDetailed_{Guid.NewGuid():N}")
            .Options;
        var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
        TenantTestDoubles.EnsurePlatformTenant(db);
        return db;
    }

    private static CashRegister Register(Guid id, Guid? tenantId = null) => new()
    {
        TenantId = tenantId ?? SystemTenantIds.Platform,
        Id = id,
        RegisterNumber = "KASSE-01",
        Location = "Test",
        StartingBalance = 0,
        CurrentBalance = 0,
        LastBalanceUpdate = DateTime.UtcNow,
        Status = RegisterStatus.Open,
        CreatedAt = DateTime.UtcNow,
        IsActive = true,
    };

    private static Category Category(out Guid id, string name)
    {
        id = Guid.NewGuid();
        return new Category
        {
            Id = id,
            TenantId = SystemTenantIds.Platform,
            Key = "cat-" + id.ToString("N")[..8],
            Name = name,
            VatRate = 10m,
            FiscalCategory = RksvProductCategory.Food,
            IsActive = true,
        };
    }

    private static Product Product(Guid id, string name, string category, Guid? categoryId = null) => new()
    {
        Id = id,
        TenantId = SystemTenantIds.Platform,
        Name = name,
        Price = 1m,
        TaxType = TaxTypes.Standard,
        Category = category,
        CategoryId = categoryId ?? Guid.Empty,
        IsActive = true,
    };

    private static string Items(
        Guid productId,
        string name,
        int quantity,
        decimal gross,
        decimal vat,
        decimal net,
        int taxType = TaxTypes.Standard)
    {
        var items = new List<PaymentItem>
        {
            new()
            {
                ProductId = productId,
                ProductName = name,
                Quantity = quantity,
                UnitPrice = quantity == 0 ? gross : gross / quantity,
                TotalPrice = gross,
                TaxType = taxType,
                TaxRate = 0.20m,
                TaxAmount = vat,
                LineNet = net,
            },
        };
        return JsonSerializer.Serialize(items);
    }

    private static PaymentDetails Sale(
        Guid registerId,
        DateTime createdAtUtc,
        string receiptNumber,
        decimal gross,
        decimal tax,
        PaymentMethod method,
        int taxType,
        string paymentItemsJson,
        bool storno = false) => new()
    {
        Id = Guid.NewGuid(),
        CustomerId = Guid.NewGuid(),
        CustomerName = "Gast",
        TableNumber = 1,
        CashierId = "cashier",
        TotalAmount = gross,
        TaxAmount = tax,
        PaymentMethod = method,
        Steuernummer = "ATU12345678",
        CashRegisterId = registerId,
        ReceiptNumber = receiptNumber,
        TseSignature = "sale-sig",
        CreatedAt = createdAtUtc,
        IsActive = true,
        IsStorno = storno,
        TaxDetails = JsonDocument.Parse(
            $$"""{"{{taxType}}":{{tax.ToString(CultureInfo.InvariantCulture)}}}"""),
        PaymentItems = JsonDocument.Parse(paymentItemsJson),
    };

    private static PaymentDetails Special(Guid registerId, DateTime createdAtUtc) => new()
    {
        Id = Guid.NewGuid(),
        CustomerId = Guid.NewGuid(),
        CustomerName = "Sonder",
        TableNumber = 0,
        CashierId = "cashier",
        TotalAmount = 0m,
        TaxAmount = 0m,
        PaymentMethodRaw = "0",
        Steuernummer = "ATU12345678",
        CashRegisterId = registerId,
        ReceiptNumber = "MB-1",
        TseSignature = "sig",
        RksvSpecialReceiptKind = RksvSpecialReceiptKinds.Monatsbeleg,
        CreatedAt = createdAtUtc,
        IsActive = true,
        TaxDetails = JsonDocument.Parse("{}"),
        PaymentItems = JsonDocument.Parse("[]"),
    };
}
