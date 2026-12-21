using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// HTTP integration: POS payment validation through the real pipeline.
/// </summary>
[Collection("OpenApiExportWebHost")]
public sealed class PaymentHttpIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public PaymentHttpIntegrationTests(CustomWebApplicationFactory factory) =>
        _factory = factory;

    [Fact]
    public async Task PostPayment_InvalidData_Returns400()
    {
        var client = await CriticalFlowsHttp.LoginAsync(_factory, CustomWebApplicationFactory.CashierEmail);

        var response = await client.PostAsJsonAsync("/api/pos/payment", new
        {
            customerId = Guid.Empty,
            tableNumber = 1,
            totalAmount = 0,
            cashRegisterId = Guid.Empty,
            payment = new { method = "", tseRequired = true },
            items = Array.Empty<object>(),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
