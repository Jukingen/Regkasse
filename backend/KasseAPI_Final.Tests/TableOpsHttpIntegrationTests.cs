using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// HTTP integration: POS cart move-table and merge-tables.
/// </summary>
[Collection("OpenApiExportWebHost")]
public sealed class TableOpsHttpIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public TableOpsHttpIntegrationTests(CustomWebApplicationFactory factory) =>
        _factory = factory;

    [Fact]
    public async Task MoveTable_EmptyTarget_Returns200()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.CashierEmail);
        await AddItemAsync(cashier, tableNumber: 11);

        var response = await cashier.PostAsJsonAsync("/api/pos/cart/move-table", new
        {
            sourceTableNumber = 11,
            targetTableNumber = 12,
        });
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}");
    }

    [Fact]
    public async Task MoveTable_OccupiedTarget_Returns409()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.CashierEmail);
        await AddItemAsync(cashier, tableNumber: 21);
        await AddItemAsync(cashier, tableNumber: 22);

        var response = await cashier.PostAsJsonAsync("/api/pos/cart/move-table", new
        {
            sourceTableNumber = 21,
            targetTableNumber = 22,
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task MergeTables_Returns200()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.CashierEmail);
        await AddItemAsync(cashier, tableNumber: 31);
        await AddItemAsync(cashier, tableNumber: 32);

        var response = await cashier.PostAsJsonAsync("/api/pos/cart/merge-tables", new
        {
            sourceTableNumber = 31,
            targetTableNumber = 32,
        });
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}");
    }

    private static async Task AddItemAsync(HttpClient cashier, int tableNumber)
    {
        var response = await cashier.PostAsJsonAsync("/api/pos/cart/add-item", new
        {
            productId = CustomWebApplicationFactory.ProductId,
            quantity = 1,
            tableNumber,
        });
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);
        Assert.True(
            response.IsSuccessStatusCode,
            $"Add-item failed ({(int)response.StatusCode}): {body}");
    }
}
