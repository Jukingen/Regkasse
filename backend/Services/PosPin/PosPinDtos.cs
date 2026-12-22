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

/// <summary>One POS PIN verify row for <c>GET /api/admin/pos-pin/audit</c>.</summary>
public sealed class PosPinAuditEntryDto
{
    public Guid Id { get; init; }
    public DateTime Timestamp { get; init; }
    public string UserId { get; init; } = string.Empty;
    public string? UserName { get; init; }
    public string Action { get; init; } = string.Empty;
    public bool Success { get; init; }
    public string? Ip { get; init; }
    public Guid TenantId { get; init; }
}

public sealed class PosPinAuditQuery
{
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
    public string? UserId { get; init; }
    public string? Action { get; init; }
    public bool? Success { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

public sealed class PosPinAuditPageDto
{
    public IReadOnlyList<PosPinAuditEntryDto> Items { get; init; } = [];
    public int TotalCount { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
}
