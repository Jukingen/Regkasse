using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Data;
using KasseAPI_Final.Security;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Time;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;

namespace KasseAPI_Final.Services.PosPin;

public sealed class PosPinService : IPosPinService
{
    public const string HashSettingsKey = "PosPin:Hash";
    public const string RequiredActionsSettingsKey = "PosPin:RequiredActions";
    public const string MaxAttemptsSettingsKey = "PosPin:MaxAttempts";
    public const string LockoutMinutesSettingsKey = "PosPin:LockoutMinutes";
    public const string DefaultPin = "1034";
    public const string OverrideScope = "pos:pin-override";
    public const string OverrideHeaderName = "X-Pos-Pin-Override";
    public const string PinRequiredCode = "POS_PIN_REQUIRED";
    public const string PinInvalidCode = "POS_PIN_INVALID";
    public const string PinWrongCode = "POS_PIN_WRONG";
    public const string PinLockedCode = "POS_PIN_LOCKED";
    public const string PinFormatCode = "POS_PIN_FORMAT";
    public const string PinConfigInvalidCode = "POS_PIN_CONFIG_INVALID";
    public const int MaxFailedAttempts = 5;
    public const int DefaultLockoutMinutes = 5;
    public const int MinMaxAttempts = 3;
    public const int MaxMaxAttempts = 10;
    public const int MinLockoutMinutes = 1;
    public const int MaxLockoutMinutes = 30;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(DefaultLockoutMinutes);
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(2);

    private static readonly Regex FourDigits = new("^[0-9]{4}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly PasswordHasher<string> Hasher = new();

    private readonly AppDbContext _db;
    private readonly IAuditLogService _auditLog;
    private readonly IJwtAccessTokenIssuer _tokenIssuer;
    private readonly IMemoryCache _cache;
    private readonly IConfiguration _configuration;
    private readonly ILogger<PosPinService> _logger;

    public PosPinService(
        AppDbContext db,
        IAuditLogService auditLog,
        IJwtAccessTokenIssuer tokenIssuer,
        IMemoryCache cache,
        IConfiguration configuration,
        ILogger<PosPinService> logger)
    {
        _db = db;
        _auditLog = auditLog;
        _tokenIssuer = tokenIssuer;
        _cache = cache;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task EnsureDefaultAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var existing = await FindSettingAsync(tenantId, HashSettingsKey, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return;

        _db.TenantSettings.Add(new TenantSetting
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Key = HashSettingsKey,
            Value = HashPin(DefaultPin),
            UpdatedAtUtc = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<PosPinStatusDto> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        await EnsureDefaultAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var hash = await ReadHashAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var required = await GetRequiredActionsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return new PosPinStatusDto
        {
            IsSet = !string.IsNullOrEmpty(hash),
            IsDefault = !string.IsNullOrEmpty(hash) && VerifyHash(hash, DefaultPin),
            RequiredActions = required,
        };
    }

    public async Task<PosPinAttemptStatusDto> GetAttemptStatusAsync(
        Guid tenantId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var config = await GetAttemptConfigAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var hash = await ReadHashAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(hash))
        {
            return UnlockedAttemptStatus(config.MaxAttempts, LockDurationFromMinutes(config.LockoutMinutes));
        }

        return ReadAttemptStatus(tenantId, userId, config);
    }

    public async Task<(bool Ok, string? Error, string? Code)> SetPinAsync(
        Guid tenantId,
        string newPin,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default)
    {
        if (!IsFourDigitPin(newPin))
            return (false, "PIN must be exactly 4 digits.", PinFormatCode);

        await EnsureDefaultAsync(tenantId, cancellationToken).ConfigureAwait(false);
        await UpsertSettingAsync(tenantId, HashSettingsKey, HashPin(newPin), actorUserId, cancellationToken)
            .ConfigureAwait(false);

        await _auditLog.LogSystemOperationAsync(
                action: "POS_PIN_CHANGED",
                entityType: "TenantSetting",
                userId: actorUserId,
                userRole: actorRole,
                description: "POS PIN changed",
                status: AuditLogStatus.Success,
                tenantId: tenantId)
            .ConfigureAwait(false);

        return (true, null, null);
    }

    public async Task ResetToDefaultAsync(
        Guid tenantId,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default)
    {
        await UpsertSettingAsync(tenantId, HashSettingsKey, HashPin(DefaultPin), actorUserId, cancellationToken)
            .ConfigureAwait(false);

        await _auditLog.LogSystemOperationAsync(
                action: "POS_PIN_RESET",
                entityType: "TenantSetting",
                userId: actorUserId,
                userRole: actorRole,
                description: "POS PIN reset to default",
                status: AuditLogStatus.Success,
                tenantId: tenantId)
            .ConfigureAwait(false);
    }

    public async Task<(bool Ok, VerifyPosPinResponse? Response, string? Error, string? Code, int StatusCode)> VerifyAsync(
        Guid tenantId,
        string userId,
        string userRole,
        string pin,
        string? action,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var config = await GetAttemptConfigAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var lockDuration = LockDurationFromMinutes(config.LockoutMinutes);

        if (IsLocked(tenantId, userId, lockDuration))
        {
            await WriteVerifyAuditAsync(tenantId, userId, userRole, action, ipAddress, success: false, cancellationToken)
                .ConfigureAwait(false);
            return (false, null, "Too many PIN attempts.", PinLockedCode, StatusCodes.Status429TooManyRequests);
        }

        if (!IsFourDigitPin(pin))
        {
            RegisterFailure(tenantId, userId, config.MaxAttempts, lockDuration);
            await WriteVerifyAuditAsync(tenantId, userId, userRole, action, ipAddress, success: false, cancellationToken)
                .ConfigureAwait(false);
            return (false, null, "Invalid PIN.", PinInvalidCode, StatusCodes.Status401Unauthorized);
        }

        await EnsureDefaultAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var hash = await ReadHashAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var matched = !string.IsNullOrEmpty(hash) && VerifyHash(hash, pin);
        if (!matched)
        {
            RegisterFailure(tenantId, userId, config.MaxAttempts, lockDuration);
            await WriteVerifyAuditAsync(tenantId, userId, userRole, action, ipAddress, success: false, cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation("POS PIN verification failed for user {UserId}", userId);
            return (false, null, "Invalid PIN.", PinInvalidCode, StatusCodes.Status401Unauthorized);
        }

        ClearFailures(tenantId, userId);
        await WriteVerifyAuditAsync(tenantId, userId, userRole, action, ipAddress, success: true, cancellationToken)
            .ConfigureAwait(false);

        var expires = DateTime.UtcNow.Add(TokenLifetime);
        var claims = new List<Claim>
        {
            new("userId", userId),
            new(JwtRegisteredClaimNames.Sub, userId),
            new(ScopeCheckService.TenantIdClaim, tenantId.ToString("D")),
            new("scope", OverrideScope),
            new(PermissionCatalog.PermissionClaimType, AppPermissions.PosPinOverride),
        };
        var token = _tokenIssuer.IssueToken(claims, Guid.NewGuid().ToString("N"), Guid.NewGuid(), expires);
        return (true, new VerifyPosPinResponse
        {
            Token = token,
            ExpiresAtUtc = expires,
            ExpiresInSeconds = (int)TokenLifetime.TotalSeconds,
        }, null, null, StatusCodes.Status200OK);
    }

    public async Task<IReadOnlyList<string>> GetRequiredActionsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var row = await FindSettingAsync(tenantId, RequiredActionsSettingsKey, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            // Integration-test hosts set REGKASSE_OPENAPI_EXPORT so existing POS flows stay ungated
            // until a PIN test writes PosPin:RequiredActions. Live hosts default to the full list.
            return OpenApiExportMode.IsEnabled ? [] : PosPinActions.All;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<List<string>>(row.Value, JsonOptions) ?? [];
            return parsed
                .Where(PosPinActions.IsKnown)
                .Select(PosPinActions.Normalize)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (JsonException)
        {
            return PosPinActions.All;
        }
    }

    public async Task SetRequiredActionsAsync(
        Guid tenantId,
        IReadOnlyList<string> actions,
        string actorUserId,
        CancellationToken cancellationToken = default)
    {
        var normalized = actions
            .Where(PosPinActions.IsKnown)
            .Select(PosPinActions.Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var json = JsonSerializer.Serialize(normalized, JsonOptions);
        await UpsertSettingAsync(tenantId, RequiredActionsSettingsKey, json, actorUserId, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<PosPinAttemptConfigDto> GetAttemptConfigAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var maxAttempts = await ReadIntSettingAsync(
                tenantId,
                MaxAttemptsSettingsKey,
                MaxFailedAttempts,
                MinMaxAttempts,
                MaxMaxAttempts,
                cancellationToken)
            .ConfigureAwait(false);
        var lockoutMinutes = await ReadIntSettingAsync(
                tenantId,
                LockoutMinutesSettingsKey,
                DefaultLockoutMinutes,
                MinLockoutMinutes,
                MaxLockoutMinutes,
                cancellationToken)
            .ConfigureAwait(false);
        return new PosPinAttemptConfigDto
        {
            MaxAttempts = maxAttempts,
            LockoutMinutes = lockoutMinutes,
        };
    }

    public async Task<(bool Ok, string? Error, string? Code)> SetAttemptConfigAsync(
        Guid tenantId,
        int maxAttempts,
        int lockoutMinutes,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default)
    {
        if (maxAttempts < MinMaxAttempts || maxAttempts > MaxMaxAttempts)
            return (false, "maxAttempts must be between 3 and 10.", PinConfigInvalidCode);
        if (lockoutMinutes < MinLockoutMinutes || lockoutMinutes > MaxLockoutMinutes)
            return (false, "lockoutMinutes must be between 1 and 30.", PinConfigInvalidCode);

        await UpsertSettingAsync(
                tenantId,
                MaxAttemptsSettingsKey,
                maxAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture),
                actorUserId,
                cancellationToken)
            .ConfigureAwait(false);
        await UpsertSettingAsync(
                tenantId,
                LockoutMinutesSettingsKey,
                lockoutMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                actorUserId,
                cancellationToken)
            .ConfigureAwait(false);

        await _auditLog.LogSystemOperationAsync(
                action: "POS_PIN_CONFIG_CHANGED",
                entityType: "TenantSetting",
                userId: actorUserId,
                userRole: actorRole,
                description: "POS PIN attempt limit and lockout duration changed",
                status: AuditLogStatus.Success,
                requestData: new { maxAttempts, lockoutMinutes },
                tenantId: tenantId)
            .ConfigureAwait(false);

        return (true, null, null);
    }

    public bool TryValidateOverrideToken(string token, Guid tenantId, string userId, out ClaimsPrincipal? principal)
    {
        principal = null;
        if (string.IsNullOrWhiteSpace(token))
            return false;

        try
        {
            var secret = _configuration["JwtSettings:SecretKey"];
            if (string.IsNullOrWhiteSpace(secret))
                return false;

            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            principal = handler.ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(secret)),
                ValidateIssuer = true,
                ValidIssuer = _configuration["JwtSettings:Issuer"],
                ValidateAudience = true,
                ValidAudience = _configuration["JwtSettings:Audience"],
                ValidateLifetime = true,
                RequireExpirationTime = true,
                ClockSkew = TimeSpan.Zero,
            }, out _);

            var scope = principal.FindFirst("scope")?.Value;
            var tokenUser = principal.GetActorUserId();
            var tokenTenant = principal.FindFirst(ScopeCheckService.TenantIdClaim)?.Value;
            if (!string.Equals(scope, OverrideScope, StringComparison.Ordinal)
                || !string.Equals(tokenUser, userId, StringComparison.Ordinal)
                || !Guid.TryParse(tokenTenant, out var parsedTenant)
                || parsedTenant != tenantId)
            {
                principal = null;
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            principal = null;
            return false;
        }
    }

    public async Task<PosPinAuditPageDto> QueryAuditAsync(
        Guid tenantId,
        PosPinAuditQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize < 1 ? 50 : Math.Min(query.PageSize, 100);

        var rows = _db.AuditLogs.AsNoTracking()
            .Where(a => a.TenantId == tenantId)
            .Where(a => a.ActionType == AuditEventType.PosPinVerified || a.ActionType == AuditEventType.PosPinFailed);

        var (lo, hi) = PostgreSqlUtcDateTime.CalendarHalfOpenInstantBounds(query.From, query.To);
        if (lo.HasValue)
            rows = rows.Where(a => a.Timestamp >= lo.Value);
        if (hi.HasValue)
            rows = rows.Where(a => a.Timestamp < hi.Value);

        if (!string.IsNullOrWhiteSpace(query.UserId))
        {
            var userId = query.UserId.Trim();
            rows = rows.Where(a => a.UserId == userId);
        }

        if (query.Success is true)
            rows = rows.Where(a => a.ActionType == AuditEventType.PosPinVerified);
        else if (query.Success is false)
            rows = rows.Where(a => a.ActionType == AuditEventType.PosPinFailed);

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            if (!PosPinActions.IsKnown(action) && !string.Equals(action, "unspecified", StringComparison.OrdinalIgnoreCase))
            {
                return new PosPinAuditPageDto
                {
                    Items = [],
                    TotalCount = 0,
                    Page = page,
                    PageSize = pageSize,
                };
            }

            var normalized = PosPinActions.IsKnown(action) ? PosPinActions.Normalize(action) : "unspecified";
            var compact = $"\"action\":\"{normalized}\"";
            var spaced = $"\"action\": \"{normalized}\"";
            rows = rows.Where(a =>
                a.RequestData != null
                && (a.RequestData.Contains(compact) || a.RequestData.Contains(spaced)));
        }

        var totalCount = await rows.CountAsync(cancellationToken).ConfigureAwait(false);
        var pageRows = await rows
            .OrderByDescending(a => a.Timestamp)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new PosPinAuditPageDto
        {
            Items = pageRows.Select(a => new PosPinAuditEntryDto
            {
                Id = a.Id,
                Timestamp = a.Timestamp,
                UserId = a.UserId,
                UserName = a.ActorDisplayName ?? a.UserEmail ?? a.UserId,
                Action = TryReadAction(a.RequestData) ?? a.Description ?? a.Action,
                Success = a.ActionType == AuditEventType.PosPinVerified,
                Ip = a.IpAddress,
                TenantId = a.TenantId,
            }).ToArray(),
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
        };
    }

    public string? ResolveRequiredAction(string method, PathString path)
    {
        var value = path.Value ?? string.Empty;
        var m = method.ToUpperInvariant();

        if (m == "POST" && PathEquals(value, "/api/rksv/special-receipts/nullbeleg"))
            return PosPinActions.Nullbeleg;
        if (m == "POST" && PathEquals(value, "/api/rksv/special-receipts/startbeleg"))
            return PosPinActions.Startbeleg;
        if (m == "POST" && PathEquals(value, "/api/rksv/special-receipts/monatsbeleg"))
            return PosPinActions.Monatsbeleg;
        if (m == "POST" && PathEquals(value, "/api/rksv/special-receipts/jahresbeleg"))
            return PosPinActions.Jahresbeleg;
        if (m == "GET" && value.StartsWith("/api/rksv/special-receipts", StringComparison.OrdinalIgnoreCase))
            return PosPinActions.SpecialReceiptsView;

        if (m == "POST" && PathEquals(value, "/api/pos/shift/daily-closing"))
            return PosPinActions.Tagesbeleg;

        // auto-open / auto-close stay ungated: POS login and logout call them without a cashier prompt.
        if (m == "POST" && PathEquals(value, "/api/pos/shift/start"))
            return PosPinActions.CashDrawerOpen;
        if (m == "POST" && PathEquals(value, "/api/pos/shift/end"))
            return PosPinActions.CashDrawerClose;
        if (m == "POST" && Regex.IsMatch(value, "^/api/CashRegister/[^/]+/open$", RegexOptions.IgnoreCase))
            return PosPinActions.CashDrawerOpen;
        if (m == "POST" && Regex.IsMatch(value, "^/api/CashRegister/[^/]+/close$", RegexOptions.IgnoreCase))
            return PosPinActions.CashDrawerClose;

        if (m == "POST" && (PathEquals(value, "/api/pos/storno") || PathEquals(value, "/api/pos/payment/storno")))
            return PosPinActions.Storno;
        if (m == "POST" && Regex.IsMatch(value, "^/api/pos/payment/[^/]+/refund$", RegexOptions.IgnoreCase))
            return PosPinActions.Refund;
        if (m == "POST" && Regex.IsMatch(value, "^/api/pos/payment/[^/]+/cancel$", RegexOptions.IgnoreCase))
            return PosPinActions.Storno;
        if (m == "POST" && PathEquals(value, "/api/pos/payment/discount"))
            return PosPinActions.DiscountAboveLimit;

        return null;
    }

    private async Task WriteVerifyAuditAsync(
        Guid tenantId,
        string userId,
        string userRole,
        string? action,
        string? ipAddress,
        bool success,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var eventType = success ? AuditEventType.PosPinVerified : AuditEventType.PosPinFailed;
        var actionName = success ? "POS_PIN_VERIFIED" : "POS_PIN_FAILED";
        await _auditLog.LogSystemOperationAsync(
                action: actionName,
                entityType: "PosPin",
                userId: userId,
                userRole: userRole,
                description: success ? "POS PIN verified" : "POS PIN verification failed",
                status: success ? AuditLogStatus.Success : AuditLogStatus.Failed,
                requestData: new { action = action ?? "unspecified", ipAddress },
                actionType: eventType,
                tenantId: tenantId)
            .ConfigureAwait(false);
    }

    private async Task<TenantSetting?> FindSettingAsync(Guid tenantId, string key, CancellationToken cancellationToken) =>
        await _db.TenantSettings
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Key == key, cancellationToken)
            .ConfigureAwait(false);

    private async Task<string?> ReadHashAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var row = await FindSettingAsync(tenantId, HashSettingsKey, cancellationToken).ConfigureAwait(false);
        return row?.Value;
    }

    private async Task UpsertSettingAsync(
        Guid tenantId,
        string key,
        string value,
        string? actorUserId,
        CancellationToken cancellationToken)
    {
        var row = await FindSettingAsync(tenantId, key, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            _db.TenantSettings.Add(new TenantSetting
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Key = key,
                Value = value,
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedByUserId = actorUserId,
            });
        }
        else
        {
            row.Value = value;
            row.UpdatedAtUtc = DateTime.UtcNow;
            row.UpdatedByUserId = actorUserId;
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private bool IsLocked(Guid tenantId, string userId, TimeSpan lockDuration) =>
        TryGetLockUntilUtc(tenantId, userId, lockDuration, out _);

    private PosPinAttemptStatusDto ReadAttemptStatus(Guid tenantId, string userId, PosPinAttemptConfigDto config)
    {
        var lockDuration = LockDurationFromMinutes(config.LockoutMinutes);
        if (TryGetLockUntilUtc(tenantId, userId, lockDuration, out var lockUntilUtc))
        {
            var remainingSeconds = (int)Math.Ceiling((lockUntilUtc - DateTime.UtcNow).TotalSeconds);
            return new PosPinAttemptStatusDto
            {
                IsLocked = true,
                RemainingAttempts = 0,
                LockoutRemainingSeconds = Math.Max(0, remainingSeconds),
                LockoutDurationSeconds = (int)lockDuration.TotalSeconds,
            };
        }

        var failCount = ReadFailCount(tenantId, userId);
        if (failCount >= config.MaxAttempts)
        {
            // Lock window elapsed while a stale fail counter remained; treat as a fresh window.
            ClearFailures(tenantId, userId);
            failCount = 0;
        }

        return UnlockedAttemptStatus(Math.Max(0, config.MaxAttempts - failCount), lockDuration);
    }

    private static PosPinAttemptStatusDto UnlockedAttemptStatus(int remainingAttempts, TimeSpan lockDuration) =>
        new()
        {
            IsLocked = false,
            RemainingAttempts = remainingAttempts,
            LockoutRemainingSeconds = 0,
            LockoutDurationSeconds = (int)lockDuration.TotalSeconds,
        };

    private int ReadFailCount(Guid tenantId, string userId) =>
        _cache.TryGetValue(FailKey(tenantId, userId), out int count) ? count : 0;

    private bool TryGetLockUntilUtc(Guid tenantId, string userId, TimeSpan lockDuration, out DateTime lockUntilUtc)
    {
        lockUntilUtc = default;
        if (!_cache.TryGetValue(LockKey(tenantId, userId), out object? raw) || raw is null)
            return false;

        if (raw is DateTime stored)
            lockUntilUtc = stored.Kind == DateTimeKind.Utc ? stored : DateTime.SpecifyKind(stored, DateTimeKind.Utc);
        else if (raw is DateTimeOffset offset)
            lockUntilUtc = offset.UtcDateTime;
        else
            lockUntilUtc = DateTime.UtcNow.Add(lockDuration);

        if (lockUntilUtc <= DateTime.UtcNow)
        {
            ClearFailures(tenantId, userId);
            return false;
        }

        return true;
    }

    private void RegisterFailure(Guid tenantId, string userId, int maxAttempts, TimeSpan lockDuration)
    {
        var failKey = FailKey(tenantId, userId);
        var count = _cache.GetOrCreate(failKey, e =>
        {
            e.AbsoluteExpirationRelativeToNow = lockDuration;
            return 0;
        });
        count++;
        _cache.Set(failKey, count, lockDuration);
        if (count >= maxAttempts)
        {
            var lockUntilUtc = DateTime.UtcNow.Add(lockDuration);
            _cache.Set(LockKey(tenantId, userId), lockUntilUtc, lockDuration);
        }
    }

    private async Task<int> ReadIntSettingAsync(
        Guid tenantId,
        string key,
        int fallback,
        int min,
        int max,
        CancellationToken cancellationToken)
    {
        var row = await FindSettingAsync(tenantId, key, cancellationToken).ConfigureAwait(false);
        if (row is null || !int.TryParse(row.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            return fallback;
        if (parsed < min || parsed > max)
            return fallback;
        return parsed;
    }

    private static TimeSpan LockDurationFromMinutes(int lockoutMinutes) =>
        TimeSpan.FromMinutes(lockoutMinutes);

    private void ClearFailures(Guid tenantId, string userId)
    {
        _cache.Remove(FailKey(tenantId, userId));
        _cache.Remove(LockKey(tenantId, userId));
    }

    private static string FailKey(Guid tenantId, string userId) => $"pospin:fail:{tenantId:D}:{userId}";
    private static string LockKey(Guid tenantId, string userId) => $"pospin:lock:{tenantId:D}:{userId}";

    public static bool IsFourDigitPin(string? pin) => pin is not null && FourDigits.IsMatch(pin);

    public static string HashPin(string pin) => Hasher.HashPassword("pos-pin", pin);

    public static bool VerifyHash(string hash, string pin) =>
        Hasher.VerifyHashedPassword("pos-pin", hash, pin) != PasswordVerificationResult.Failed;

    private static bool PathEquals(string actual, string expected) =>
        string.Equals(actual.TrimEnd('/'), expected, StringComparison.OrdinalIgnoreCase);

    private static string? TryReadAction(string? requestData)
    {
        if (string.IsNullOrWhiteSpace(requestData))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(requestData);
            if (doc.RootElement.TryGetProperty("action", out var action))
                return action.GetString();
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }
}
