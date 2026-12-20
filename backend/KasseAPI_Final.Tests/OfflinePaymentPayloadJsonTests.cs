using System.Text.Json;
using FluentAssertions;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.Offline;
using Xunit;

namespace KasseAPI_Final.Tests;

public class OfflinePaymentPayloadJsonTests
{
    [Fact]
    public void Deserialize_CamelCasePosPayload_BindsCashRegisterId()
    {
        var cashRegisterId = Guid.Parse("e49ce016-1d18-42c8-8af6-d6501e90293b");
        var customerId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var productId = Guid.Parse("6da8e154-826c-4d89-8b69-5087ae2216c7");

        var json = $$"""
            {
              "customerId": "{{customerId}}",
              "cashRegisterId": "{{cashRegisterId}}",
              "tableNumber": 3,
              "totalAmount": 26.3,
              "cashGiven": 26.3,
              "idempotencyKey": "dd38933c-e1e3-4cc1-84eb-0f889fd3f0a2",
              "items": [
                { "productId": "{{productId}}", "quantity": 1, "taxType": "standard" }
              ],
              "payment": { "method": "cash", "tseRequired": true, "amount": 26.3 }
            }
            """;

        var parsed = OfflinePaymentPayloadJson.Deserialize(json);

        parsed.Should().NotBeNull();
        parsed!.CashRegisterId.Should().Be(cashRegisterId);
        parsed.CustomerId.Should().Be(customerId);
        parsed.TableNumber.Should().Be(3);
        parsed.TotalAmount.Should().Be(26.3m);
        parsed.Items.Should().ContainSingle();
        parsed.Items[0].ProductId.Should().Be(productId);
        parsed.Payment.Method.Should().Be("cash");
    }

    [Fact]
    public void Deserialize_PascalCasePayload_StillBindsCashRegisterId()
    {
        var cashRegisterId = Guid.NewGuid();
        var request = new CreatePaymentRequest
        {
            CustomerId = Guid.NewGuid(),
            CashRegisterId = cashRegisterId,
            TableNumber = 1,
            TotalAmount = 10m,
            Items =
            [
                new PaymentItemRequest
                {
                    ProductId = Guid.NewGuid(),
                    Quantity = 1,
                    TaxType = TaxType.Standard,
                },
            ],
            Payment = new PaymentMethodRequest { Method = "cash", Amount = 10m },
        };

        var json = JsonSerializer.Serialize(request);
        var parsed = OfflinePaymentPayloadJson.Deserialize(json);

        parsed.Should().NotBeNull();
        parsed!.CashRegisterId.Should().Be(cashRegisterId);
    }
}
