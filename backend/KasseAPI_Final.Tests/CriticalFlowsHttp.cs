using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;

namespace KasseAPI_Final.Tests;

internal static class CriticalFlowsHttp
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    internal static async Task<HttpClient> LoginAsync(
        CustomWebApplicationFactory factory,
        string email)
    {
        var client = factory.CreateTenantClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            loginIdentifier = email,
            password = CustomWebApplicationFactory.Password,
            clientApp = "pos",
        }).ConfigureAwait(false);

        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"POS login failed ({(int)response.StatusCode}): {body}");
        }

        using var json = JsonDocument.Parse(body);
        var token = json.RootElement.GetProperty("token").GetString()
            ?? throw new InvalidOperationException("Login response missing token.");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    internal static CreatePaymentRequest CashPayment(string? idempotencyKey = null) =>
        new()
        {
            CustomerId = CustomWebApplicationFactory.CustomerId,
            TableNumber = 1,
            TotalAmount = CustomWebApplicationFactory.ProductPrice,
            Steuernummer = "ATU12345678",
            CashRegisterId = CustomWebApplicationFactory.CashRegisterId,
            CashGiven = CustomWebApplicationFactory.ProductPrice,
            IdempotencyKey = idempotencyKey ?? Guid.NewGuid().ToString("N"),
            Payment = new PaymentMethodRequest { Method = "cash", TseRequired = true },
            Items =
            [
                new PaymentItemRequest
                {
                    ProductId = CustomWebApplicationFactory.ProductId,
                    Quantity = 1,
                    TaxType = TaxType.Reduced,
                },
            ],
        };

    internal static async Task<string> ReadBodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadAsStringAsync().ConfigureAwait(false);
}
