namespace KasseAPI_Final.Services.PosPin;

public sealed class PosPinStatusDto
{
    public bool IsSet { get; init; }
    public bool IsDefault { get; init; }
    public IReadOnlyList<string> RequiredActions { get; init; } = [];
}

/// <summary>Cashier PIN attempt / lockout snapshot for <c>GET /api/pos/pin/status</c>.</summary>
public sealed class PosPinAttemptStatusDto
{
    public bool IsLocked { get; init; }
    public int RemainingAttempts { get; init; }
    public int LockoutRemainingSeconds { get; init; }
    public int LockoutDurationSeconds { get; init; }
}

public sealed class PosPinVerifyFailureDto
{
    public string Message { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string ErrorCode { get; init; } = string.Empty;
    public int RemainingAttempts { get; init; }
    public bool IsLocked { get; init; }
    public int LockoutRemainingSeconds { get; init; }
}

public sealed class SetPosPinRequest
{
    public string? NewPin { get; set; }
}

public sealed class VerifyPosPinRequest
{
    public string? Pin { get; set; }
    public string? Action { get; set; }
}

public sealed class VerifyPosPinResponse
{
    public string Token { get; init; } = string.Empty;
    public DateTime ExpiresAtUtc { get; init; }
    public int ExpiresInSeconds { get; init; }
    public string Scope { get; init; } = PosPinService.OverrideScope;
}

public sealed class PosPinConfigDto
{
    public IReadOnlyList<string> RequiredActions { get; init; } = [];
}

/// <summary>Per-tenant PIN attempt limit and lockout duration for <c>GET/PUT /api/admin/pos-pin/config</c>.</summary>
public sealed class PosPinAttemptConfigDto
{
    public int MaxAttempts { get; init; }
    public int LockoutMinutes { get; init; }
}

public sealed class UpdatePosPinAttemptConfigRequest
{
    public int MaxAttempts { get; set; }
    public int LockoutMinutes { get; set; }
}

public sealed class UpdatePosPinRequiredActionsRequest
{
    public List<string>? RequiredActions { get; set; }
}

public sealed class PosPinAuditEntryDto
{
    public Guid Id { get; init; }
    public string UserId { get; init; } = string.Empty;
    public string? UserEmail { get; init; }
    public string Action { get; init; } = string.Empty;
    public bool Success { get; init; }
    public DateTime TimestampUtc { get; init; }
    public string? IpAddress { get; init; }
}
