using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace KasseAPI_Final.Services.PosPin;

public interface IPosPinService
{
    Task EnsureDefaultAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task<PosPinStatusDto> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task<PosPinAttemptStatusDto> GetAttemptStatusAsync(
        Guid tenantId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<(bool Ok, string? Error, string? Code)> SetPinAsync(
        Guid tenantId,
        string newPin,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default);

    Task ResetToDefaultAsync(
        Guid tenantId,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default);

    Task<(bool Ok, VerifyPosPinResponse? Response, string? Error, string? Code, int StatusCode)> VerifyAsync(
        Guid tenantId,
        string userId,
        string userRole,
        string pin,
        string? action,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetRequiredActionsAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task SetRequiredActionsAsync(
        Guid tenantId,
        IReadOnlyList<string> actions,
        string actorUserId,
        CancellationToken cancellationToken = default);

    Task<PosPinAttemptConfigDto> GetAttemptConfigAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<(bool Ok, string? Error, string? Code)> SetAttemptConfigAsync(
        Guid tenantId,
        int maxAttempts,
        int lockoutMinutes,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default);

    bool TryValidateOverrideToken(string token, Guid tenantId, string userId, out ClaimsPrincipal? principal);

    Task<IReadOnlyList<PosPinAuditEntryDto>> GetRecentAuditAsync(
        Guid tenantId,
        int take,
        CancellationToken cancellationToken = default);

    string? ResolveRequiredAction(string method, PathString path);
}
