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
/// HTTP integration: signed POS payment create on PostgreSQL (TSE signature_chain_state SQL).
/// </summary>
[Collection("OpenApiExportWebHost")]
[Trait("Category", "PostgreSql")]
public sealed class PaymentPostgresHttpIntegrationTests : IClassFixture<CriticalFlowsPostgresHttpFixture>
{
    private readonly CriticalFlowsPostgresHttpFixture _postgres;

    public PaymentPostgresHttpIntegrationTests(CriticalFlowsPostgresHttpFixture postgres) =>
        _postgres = postgres;

    [SkippableFact]
    public async Task PostPayment_ValidCash_Returns201_CreatesReceipt_WithTseSignature()
    {
        Skip.IfNot(_postgres.HasDatabase, _postgres.SkipReason);

        var client = await CriticalFlowsHttp.LoginAsync(_postgres.Factory, CustomWebApplicationFactory.CashierEmail);
        var response = await client.PostAsJsonAsync("/api/pos/payment", CriticalFlowsHttp.CashPayment());
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"Expected 201, got {(int)response.StatusCode}: {body}");

        using var json = JsonDocument.Parse(body);
        var paymentId = ReadPaymentId(json.RootElement);
        Assert.NotEqual(Guid.Empty, paymentId);

        await using var scope = _postgres.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var payment = await db.PaymentDetails.IgnoreQueryFilters()
            .SingleAsync(p => p.Id == paymentId);
        Assert.False(string.IsNullOrWhiteSpace(payment.TseSignature));
        Assert.False(string.IsNullOrWhiteSpace(payment.ReceiptNumber));

        var receipt = await db.Receipts.IgnoreQueryFilters()
            .SingleOrDefaultAsync(r => r.PaymentId == paymentId);
        Assert.NotNull(receipt);
        Assert.Equal(payment.ReceiptNumber, receipt!.ReceiptNumber);
    }

    [SkippableFact]
    public async Task PostPayment_SplitPaymentsArray_Returns201()
    {
        Skip.IfNot(_postgres.HasDatabase, _postgres.SkipReason);

        var client = await CriticalFlowsHttp.LoginAsync(_postgres.Factory, CustomWebApplicationFactory.CashierEmail);
        var request = CriticalFlowsHttp.CashPayment();
        request.CashGiven = 3.00m;
        request.Payments =
        [
            new PaymentMethodRequest { Method = "cash", Amount = 3.00m, Tendered = 3.00m, TseRequired = true },
            new PaymentMethodRequest { Method = "transfer", Amount = 3.90m, TseRequired = true },
        ];

        var response = await client.PostAsJsonAsync("/api/pos/payment", request);
        var body = await CriticalFlowsHttp.ReadBodyAsync(response);

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"Expected 201, got {(int)response.StatusCode}: {body}");
    }

    private static Guid ReadPaymentId(JsonElement root)
    {
        if (root.TryGetProperty("paymentId", out var paymentId) && paymentId.TryGetGuid(out var id))
            return id;
        if (root.TryGetProperty("data", out var data)
            && data.TryGetProperty("paymentId", out var nested)
            && nested.TryGetGuid(out var nestedId))
        {
            return nestedId;
        }

        throw new InvalidOperationException("Payment response missing paymentId: " + root);
    }
}
