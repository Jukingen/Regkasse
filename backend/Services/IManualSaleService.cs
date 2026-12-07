using KasseAPI_Final.DTOs;

namespace KasseAPI_Final.Services;

public interface IManualSaleService
{
    Task<ManualSaleOutcome> CreateAsync(CreateManualSaleRequest request, string userId, CancellationToken cancellationToken);
}

public sealed class ManualSaleOutcome
{
    public ManualSaleResponse? Response { get; init; }
    public string? ErrorCode { get; init; }
    public string? Message { get; init; }
    public int StatusCode { get; init; } = 200;

    public static ManualSaleOutcome Ok(ManualSaleResponse response) => new() { Response = response };

    public static ManualSaleOutcome Fail(int statusCode, string code, string message) =>
        new() { StatusCode = statusCode, ErrorCode = code, Message = message };
}
