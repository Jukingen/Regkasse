using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// HTTP integration: offline transaction replay through POST /api/offline-transactions/replay.
/// </summary>
[Collection("OpenApiExportWebHost")]
[Trait("Category", "PostgreSql")]
public sealed class OfflineReplayHttpIntegrationTests : IClassFixture<CriticalFlowsPostgresHttpFixture>
{
    private readonly CriticalFlowsPostgresHttpFixture _postgres;

    public OfflineReplayHttpIntegrationTests(CriticalFlowsPostgresHttpFixture postgres) =>
        _postgres = postgres;

    [SkippableFact]
    public async Task Replay_PendingTransaction_Returns200_CreatesReceipt()
    {
        Skip.IfNot(_postgres.HasDatabase, _postgres.SkipReason);

        var client = await CriticalFlowsHttp.LoginAsync(_postgres.Factory, CustomWebApplicationFactory.CashierEmail);
        var offlineId = Guid.NewGuid();
        var payload = JsonSerializer.SerializeToElement(CriticalFlowsHttp.CashPayment());

        var response = await client.PostAsJsonAsync("/api/offline-transactions/replay", new
        {
            transactions = new[]
            {
                new
                {
                    offlineTransactionId = offlineId,
                    createdAtUtc = DateTime.UtcNow,
                    cashRegisterId = CustomWebApplicationFactory.CashRegisterId,
                    payload,
                    deviceId = "pos-http-device",
                    clientSequenceNumber = 1,
                },
            },
        });
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}");

        using var json = JsonDocument.Parse(body);
        Assert.True(json.RootElement.GetProperty("success").GetBoolean());
        var item = json.RootElement.GetProperty("data")[0];
        Assert.Equal("Synced", item.GetProperty("status").GetString());
        var paymentId = item.GetProperty("syncedPaymentId").GetGuid();

        await using var scope = _postgres.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var receipt = await db.Receipts.IgnoreQueryFilters()
            .SingleOrDefaultAsync(r => r.PaymentId == paymentId);
        Assert.NotNull(receipt);
    }

    [SkippableFact]
    public async Task Replay_OrdersByClientSequenceNumber()
    {
        Skip.IfNot(_postgres.HasDatabase, _postgres.SkipReason);

        var client = await CriticalFlowsHttp.LoginAsync(_postgres.Factory, CustomWebApplicationFactory.CashierEmail);
        var laterId = Guid.NewGuid();
        var earlierId = Guid.NewGuid();
        var laterPayload = JsonSerializer.SerializeToElement(CriticalFlowsHttp.CashPayment());
        var earlierPayload = JsonSerializer.SerializeToElement(CriticalFlowsHttp.CashPayment());
        var createdAt = DateTime.UtcNow;

        var response = await client.PostAsJsonAsync("/api/offline-transactions/replay", new
        {
            transactions = new object[]
            {
                new
                {
                    offlineTransactionId = laterId,
                    createdAtUtc = createdAt.AddSeconds(2),
                    cashRegisterId = CustomWebApplicationFactory.CashRegisterId,
                    payload = laterPayload,
                    deviceId = "pos-http-device-order",
                    clientSequenceNumber = 12,
                },
                new
                {
                    offlineTransactionId = earlierId,
                    createdAtUtc = createdAt,
                    cashRegisterId = CustomWebApplicationFactory.CashRegisterId,
                    payload = earlierPayload,
                    deviceId = "pos-http-device-order",
                    clientSequenceNumber = 10,
                },
            },
        });
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}");

        using var json = JsonDocument.Parse(body);
        var data = json.RootElement.GetProperty("data");
        Assert.Equal(2, data.GetArrayLength());
        Assert.Equal(earlierId, data[0].GetProperty("requestedOfflineTransactionId").GetGuid());
        Assert.Equal(laterId, data[1].GetProperty("requestedOfflineTransactionId").GetGuid());
        Assert.Equal("Synced", data[0].GetProperty("status").GetString());
        Assert.Equal("Synced", data[1].GetProperty("status").GetString());
    }
}
