using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.Kitchen;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// HTTP integration: kitchen order create, status transitions, serve permission, and cancel.
/// </summary>
[Collection("OpenApiExportWebHost")]
public sealed class KitchenHttpIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public KitchenHttpIntegrationTests(CustomWebApplicationFactory factory) =>
        _factory = factory;

    [Fact]
    public async Task PostKitchenOrder_Returns201()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.CashierEmail);
        var created = await CreateOrderAsync(cashier);
        Assert.Equal(KitchenOrderStatus.Pending, created.Status);
    }

    [Fact]
    public async Task PatchKitchenOrder_PendingToPreparing_WithKitchenUpdate_Returns200()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.CashierEmail);
        var kitchen = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.KitchenEmail);
        var created = await CreateOrderAsync(cashier);

        var response = await kitchen.PatchAsJsonAsync(
            $"/api/pos/kitchen-orders/{created.Id}/status",
            new { status = "InPreparation" });
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}");
        var updated = JsonSerializer.Deserialize<KitchenOrderDto>(body, CriticalFlowsHttp.JsonOptions);
        Assert.Equal(KitchenOrderStatus.InPreparation, updated!.Status);
    }

    [Fact]
    public async Task PatchKitchenOrder_ReadyToServed_WithKitchenServe_Returns200()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.CashierEmail);
        var kitchen = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.KitchenEmail);
        var created = await CreateOrderAsync(cashier);
        await PatchStatusAsync(kitchen, created.Id, "InPreparation");
        await PatchStatusAsync(kitchen, created.Id, "Ready");

        var response = await kitchen.PatchAsJsonAsync(
            $"/api/pos/kitchen-orders/{created.Id}/status",
            new { status = "Served" });
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}");
        var updated = JsonSerializer.Deserialize<KitchenOrderDto>(body, CriticalFlowsHttp.JsonOptions);
        Assert.Equal(KitchenOrderStatus.Served, updated!.Status);
    }

    [Fact]
    public async Task PatchKitchenOrder_ReadyToServed_AsCashierWithoutKitchenServe_Returns403()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.CashierEmail);
        var kitchen = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.KitchenEmail);
        var created = await CreateOrderAsync(cashier);
        await PatchStatusAsync(kitchen, created.Id, "InPreparation");
        await PatchStatusAsync(kitchen, created.Id, "Ready");

        var response = await cashier.PatchAsJsonAsync(
            $"/api/pos/kitchen-orders/{created.Id}/status",
            new { status = "Served" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeleteKitchenOrder_WithPaymentCancel_Returns200()
    {
        var cashier = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.CashierEmail);
        var created = await CreateOrderAsync(cashier);

        var response = await cashier.DeleteAsync($"/api/pos/kitchen-orders/{created.Id}");
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}");
        var cancelled = JsonSerializer.Deserialize<KitchenOrderDto>(body, CriticalFlowsHttp.JsonOptions);
        Assert.Equal(KitchenOrderStatus.Cancelled, cancelled!.Status);
    }

    private static async Task<KitchenOrderDto> CreateOrderAsync(HttpClient cashier)
    {
        var response = await cashier.PostAsJsonAsync("/api/pos/kitchen-orders", new
        {
            cashRegisterId = CustomWebApplicationFactory.CashRegisterId,
            tableNumber = "1",
            items = new[]
            {
                new
                {
                    productId = CustomWebApplicationFactory.ProductId,
                    productName = "Doener",
                    quantity = 1,
                },
            },
        });
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);
        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"Expected 201, got {(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<KitchenOrderDto>(body, CriticalFlowsHttp.JsonOptions)
            ?? throw new InvalidOperationException("Kitchen create response was empty.");
    }

    private static async Task PatchStatusAsync(HttpClient kitchen, Guid orderId, string status)
    {
        var response = await kitchen.PatchAsJsonAsync(
            $"/api/pos/kitchen-orders/{orderId}/status",
            new { status });
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200 for {status}, got {(int)response.StatusCode}: {body}");
    }
}
