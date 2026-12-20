using System.Text.Json;
using KasseAPI_Final.DTOs;

namespace KasseAPI_Final.Services.Offline;

/// <summary>
/// POS offline payloads are stored as camelCase JSON. Default STJ deserialize is case-sensitive
/// and would leave <see cref="CreatePaymentRequest.CashRegisterId"/> empty.
/// </summary>
internal static class OfflinePaymentPayloadJson
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    internal static CreatePaymentRequest? Deserialize(string json) =>
        JsonSerializer.Deserialize<CreatePaymentRequest>(json, Options);
}
