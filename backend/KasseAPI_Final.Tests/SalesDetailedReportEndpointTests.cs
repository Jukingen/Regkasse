using System.Globalization;
using System.Text;
using System.Text.Json;
using KasseAPI_Final.Controllers;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.Reports;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Controller + service path for the sales report and the accounting export.
/// Uses the in-memory tenant database the services query in production code.
/// </summary>
public sealed class SalesDetailedReportEndpointTests
{
    private static readonly DateTime From = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime To = new(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task SalesDetailed_GroupByAndDateRange_FilterTheBody()
    {
        await using var db = CreateDb();
        var registerId = Guid.NewGuid();
        var coffeeId = Guid.NewGuid();
        var cakeId = Guid.NewGuid();
        db.CashRegisters.Add(Register(registerId));
        db.Categories.Add(Category(out var drinksId, "Getränke"));
        db.Categories.Add(Category(out var foodId, "Speisen"));
        db.Products.Add(Product(coffeeId, "Baguette", drinksId));
        db.Products.Add(Product(cakeId, "Kuchen", foodId));
        db.PaymentDetails.Add(Sale(registerId, new DateTime(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc), "R-1", coffeeId, "Baguette", 10, 75m, 12.50m, 62.50m));
        db.PaymentDetails.Add(Sale(registerId, new DateTime(2026, 6, 16, 10, 0, 0, DateTimeKind.Utc), "R-2", cakeId, "Kuchen", 1, 10m, 1m, 9m, TaxTypes.Reduced));
        db.PaymentDetails.Add(Sale(registerId, new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc), "R-OUT", coffeeId, "Baguette", 9, 100m, 0m, 100m));
        await db.SaveChangesAsync();

        var controller = SalesController(db);

        var product = await Ok(controller.Get(From, To, SalesReportGroupBy.Product));
        Assert.Equal(SalesReportGroupBy.Product, product.GroupBy);
        Assert.Equal(From, product.FromUtc);
        Assert.Equal(To, product.ToUtc);
        var baguette = Assert.Single(product.Rows, row => row.Name == "Baguette");
        Assert.Equal(10m, baguette.Quantity);
        Assert.Equal(75m, baguette.Gross);
        Assert.Equal(62.50m, baguette.Net);
        Assert.Equal(12.50m, baguette.Vat);
        Assert.Equal(20m, baguette.VatRate);
        Assert.Equal(85m, product.Totals.Gross);
        Assert.Equal(71.50m, product.Totals.Net);
        Assert.Equal(13.50m, product.Totals.Vat);
        Assert.DoesNotContain(product.Rows, row => row.Quantity == 9m);

        var category = await Ok(controller.Get(From, To, "category"));
        Assert.Equal(2, category.Rows.Count);
        Assert.Contains(category.Rows, row => row.Name == "Getränke" && row.Gross == 75m);
        Assert.Contains(category.Rows, row => row.Name == "Speisen" && row.VatRate == 10m);

        var day = await Ok(controller.Get(From, To, "DAY"));
        Assert.Equal(SalesReportGroupBy.Day, day.GroupBy);
        Assert.Equal(2, day.Rows.Count);
        Assert.Equal(new DateOnly(2026, 6, 15), day.Rows[0].Date);
        Assert.Equal(new DateOnly(2026, 6, 16), day.Rows[1].Date);

        var missing = new AdminSalesDetailedReportController(
            new SalesDetailedReportService(db),
            TenantTestDoubles.TenantAccessorReturning(null));
        var missingResult = await missing.Get(From, To, "product");
        Assert.IsType<NotFoundResult>(missingResult.Result);

        var invalid = await controller.Get(From, To, "cashier");
        var bad = Assert.IsType<BadRequestObjectResult>(invalid.Result);
        Assert.Equal("INVALID_GROUP", bad.Value!.GetType().GetProperty("code")!.GetValue(bad.Value));
    }

    [Fact]
    public async Task SalesExport_StreamsGermanCsvAndXlsxHeaders()
    {
        await using var db = CreateDb();
        var registerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        db.CashRegisters.Add(Register(registerId));
        db.Products.Add(Product(productId, "Baguette", Guid.Empty));
        db.PaymentDetails.Add(Sale(registerId, new DateTime(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc), "R-1", productId, "Baguette", 10, 75m, 12.50m, 62.50m));
        await db.SaveChangesAsync();

        var controller = SalesController(db);
        var csv = await Execute(await controller.Export(From, To, "product", "csv", registerId));
        Assert.StartsWith("text/csv", csv.ContentType, StringComparison.Ordinal);
        Assert.Contains("attachment;", csv.Disposition, StringComparison.Ordinal);
        Assert.Contains("Datum;Produkt;Menge;Brutto;Netto;MwSt;MwSt-Satz", csv.Body, StringComparison.Ordinal);
        Assert.Contains(";Baguette;10;75,00;62,50;12,50;20", csv.Body, StringComparison.Ordinal);

        var xlsx = await Execute(await controller.Export(From, To, "product", "xlsx"));
        Assert.Contains("spreadsheetml.sheet", xlsx.ContentType, StringComparison.Ordinal);
        var sheet = ExportFileProbe.ReadSheet(new MemoryStream(xlsx.Bytes));
        Assert.Contains("Datum", sheet, StringComparison.Ordinal);
        Assert.Contains("Produkt", sheet, StringComparison.Ordinal);
        Assert.Contains("MwSt-Satz", sheet, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AccountingExport_StreamsCsvAndXlsxHeaders()
    {
        await using var db = CreateDb();
        var registerId = Guid.NewGuid();
        db.CashRegisters.Add(Register(registerId));
        db.PaymentDetails.Add(Sale(registerId, new DateTime(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc), "AT-9", Guid.NewGuid(), "Tee", 1, 12m, 2m, 10m));
        await db.SaveChangesAsync();

        var controller = new AdminAccountingExportController(
            new AccountingExportService(db),
            TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));

        var csv = await Execute(await controller.Export(From, To, "csv"));
        Assert.StartsWith("text/csv", csv.ContentType, StringComparison.Ordinal);
        Assert.Contains(
            "Datum;Beleg-Nr.;Kassen-ID;Brutto;Netto;MwSt-Satz;MwSt-Betrag;Zahlungsart",
            csv.Body,
            StringComparison.Ordinal);
        Assert.Contains("AT-9", csv.Body, StringComparison.Ordinal);
        Assert.Contains(registerId.ToString("D"), csv.Body, StringComparison.Ordinal);

        var xlsx = await Execute(await controller.Export(From, To, "xlsx"));
        var sheet = ExportFileProbe.ReadSheet(new MemoryStream(xlsx.Bytes));
        Assert.Contains("Beleg-Nr.", sheet, StringComparison.Ordinal);
        Assert.Contains("Kassen-ID", sheet, StringComparison.Ordinal);
        Assert.Contains("Zahlungsart", sheet, StringComparison.Ordinal);

        var bad = Assert.IsType<BadRequestObjectResult>(await controller.Export(From, To, "pdf"));
        Assert.Equal("INVALID_FORMAT", bad.Value!.GetType().GetProperty("code")!.GetValue(bad.Value));
    }

    private static async Task<SalesDetailedReportDto> Ok(Task<ActionResult<SalesDetailedReportDto>> action)
    {
        var result = await action;
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        return Assert.IsType<SalesDetailedReportDto>(ok.Value);
    }

    private static AdminSalesDetailedReportController SalesController(AppDbContext db) =>
        new(
            new SalesDetailedReportService(db),
            TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));

    private static async Task<Download> Execute(IActionResult result)
    {
        var http = new DefaultHttpContext();
        http.Response.Body = new MemoryStream();
        await result.ExecuteResultAsync(new ActionContext(http, new RouteData(), new ActionDescriptor()));
        http.Response.Body.Position = 0;
        var bytes = ((MemoryStream)http.Response.Body).ToArray();
        return new Download(
            http.Response.ContentType ?? string.Empty,
            http.Response.Headers.ContentDisposition.ToString(),
            Encoding.UTF8.GetString(bytes),
            bytes);
    }

    private sealed record Download(string ContentType, string Disposition, string Body, byte[] Bytes);

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"SalesEndpoint_{Guid.NewGuid():N}")
            .Options;
        var db = new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
        TenantTestDoubles.EnsurePlatformTenant(db);
        return db;
    }

    private static CashRegister Register(Guid id) => new()
    {
        TenantId = SystemTenantIds.Platform,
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
            VatRate = 20m,
            FiscalCategory = RksvProductCategory.Food,
            IsActive = true,
        };
    }

    private static Product Product(Guid id, string name, Guid categoryId) => new()
    {
        Id = id,
        TenantId = SystemTenantIds.Platform,
        Name = name,
        Price = 1m,
        TaxType = TaxTypes.Standard,
        Category = "unused",
        CategoryId = categoryId,
        IsActive = true,
    };

    private static PaymentDetails Sale(
        Guid registerId,
        DateTime createdAtUtc,
        string receiptNumber,
        Guid productId,
        string name,
        int quantity,
        decimal gross,
        decimal vat,
        decimal net,
        int taxType = TaxTypes.Standard)
    {
        var items = JsonSerializer.Serialize(new[]
        {
            new PaymentItem
            {
                ProductId = productId,
                ProductName = name,
                Quantity = quantity,
                UnitPrice = gross / quantity,
                TotalPrice = gross,
                TaxType = taxType,
                TaxAmount = vat,
                LineNet = net,
            },
        });
        return new PaymentDetails
        {
            Id = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            CustomerName = "Gast",
            TableNumber = 1,
            CashierId = "cashier",
            TotalAmount = gross,
            TaxAmount = vat,
            PaymentMethod = PaymentMethod.Cash,
            Steuernummer = "ATU12345678",
            CashRegisterId = registerId,
            ReceiptNumber = receiptNumber,
            TseSignature = "sig",
            CreatedAt = createdAtUtc,
            IsActive = true,
            TaxDetails = JsonDocument.Parse(
                $$"""{"{{taxType}}":{{vat.ToString(CultureInfo.InvariantCulture)}}}"""),
            PaymentItems = JsonDocument.Parse(items),
        };
    }
}
