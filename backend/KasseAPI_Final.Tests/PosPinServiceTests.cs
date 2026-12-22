using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.PosPin;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class PosPinServiceTests
{
    private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private const string UserId = "cashier-pin";

    [Fact]
    public async Task EnsureDefault_sets_hash_of_1034_and_status_is_default()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);

        await svc.EnsureDefaultAsync(TenantId);
        var status = await svc.GetStatusAsync(TenantId);

        Assert.True(status.IsSet);
        Assert.True(status.IsDefault);
        var hash = await db.TenantSettings.SingleAsync(s => s.Key == PosPinService.HashSettingsKey);
        Assert.DoesNotContain("1034", hash.Value, StringComparison.Ordinal);
        Assert.True(PosPinService.VerifyHash(hash.Value, "1034"));
    }

    [Fact]
    public async Task SetPin_rejects_non_four_digit_and_accepts_new_pin()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);

        var bad = await svc.SetPinAsync(TenantId, "12", UserId, "Manager");
        Assert.False(bad.Ok);
        Assert.Equal(PosPinService.PinFormatCode, bad.Code);

        var ok = await svc.SetPinAsync(TenantId, "2468", UserId, "Manager");
        Assert.True(ok.Ok);
        var status = await svc.GetStatusAsync(TenantId);
        Assert.True(status.IsSet);
        Assert.False(status.IsDefault);
    }

    [Fact]
    public async Task Reset_restores_default_pin()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        await svc.SetPinAsync(TenantId, "2468", UserId, "Manager");

        await svc.ResetToDefaultAsync(TenantId, UserId, "Manager");
        var status = await svc.GetStatusAsync(TenantId);
        Assert.True(status.IsDefault);
    }

    [Fact]
    public async Task Verify_issues_token_and_wrong_pin_fails()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        await svc.EnsureDefaultAsync(TenantId);

        var fail = await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", "127.0.0.1");
        Assert.False(fail.Ok);
        Assert.Equal(401, fail.StatusCode);

        var ok = await svc.VerifyAsync(TenantId, UserId, "Cashier", "1034", "storno", "127.0.0.1");
        Assert.True(ok.Ok);
        Assert.False(string.IsNullOrWhiteSpace(ok.Response!.Token));
        Assert.True(svc.TryValidateOverrideToken(ok.Response.Token, TenantId, UserId, out _));
        Assert.False(svc.TryValidateOverrideToken(ok.Response.Token, TenantId, "other-user", out _));
        Assert.InRange(ok.Response.ExpiresInSeconds, 110, 120);
    }

    [Fact]
    public void Expired_override_token_is_rejected()
    {
        using var db = CreateDb();
        var svc = CreateService(db);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:SecretKey"] = "test-secret-key-at-least-32-characters-long!!",
                ["JwtSettings:Issuer"] = "KasseAPI-Test",
                ["JwtSettings:Audience"] = "KasseAPIUsers-Test",
            })
            .Build();
        var issuer = new JwtAccessTokenIssuer(config);
        var expired = issuer.IssueToken(
            [
                new System.Security.Claims.Claim("userId", UserId),
                new System.Security.Claims.Claim(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub, UserId),
                new System.Security.Claims.Claim("tenant_id", TenantId.ToString("D")),
                new System.Security.Claims.Claim("scope", PosPinService.OverrideScope),
            ],
            Guid.NewGuid().ToString("N"),
            Guid.NewGuid(),
            DateTime.UtcNow.AddMinutes(-1));

        Assert.False(svc.TryValidateOverrideToken(expired, TenantId, UserId, out _));
    }

    [Fact]
    public async Task Attempt_status_without_pin_is_unlocked_with_five_attempts()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);

        var status = await svc.GetAttemptStatusAsync(TenantId, UserId);
        Assert.False(status.IsLocked);
        Assert.Equal(5, status.RemainingAttempts);
        Assert.Equal(0, status.LockoutRemainingSeconds);
        Assert.Equal(300, status.LockoutDurationSeconds);
    }

    [Fact]
    public async Task Attempt_status_tracks_failures_and_lockout_remaining()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        await svc.EnsureDefaultAsync(TenantId);

        var fresh = await svc.GetAttemptStatusAsync(TenantId, UserId);
        Assert.Equal(5, fresh.RemainingAttempts);

        await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);
        var afterOne = await svc.GetAttemptStatusAsync(TenantId, UserId);
        Assert.False(afterOne.IsLocked);
        Assert.Equal(4, afterOne.RemainingAttempts);
        Assert.Equal(0, afterOne.LockoutRemainingSeconds);

        for (var i = 0; i < 4; i++)
            await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);

        var locked = await svc.GetAttemptStatusAsync(TenantId, UserId);
        Assert.True(locked.IsLocked);
        Assert.Equal(0, locked.RemainingAttempts);
        Assert.InRange(locked.LockoutRemainingSeconds, 1, 300);
        Assert.Equal(300, locked.LockoutDurationSeconds);
    }

    [Fact]
    public async Task Verify_locks_after_five_failures()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        await svc.EnsureDefaultAsync(TenantId);

        for (var i = 0; i < 5; i++)
        {
            var fail = await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);
            Assert.False(fail.Ok);
        }

        var locked = await svc.VerifyAsync(TenantId, UserId, "Cashier", "1034", "storno", null);
        Assert.False(locked.Ok);
        Assert.Equal(429, locked.StatusCode);
        Assert.Equal(PosPinService.PinLockedCode, locked.Code);
    }

    [Fact]
    public async Task Attempt_config_defaults_to_five_and_five()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);

        var config = await svc.GetAttemptConfigAsync(TenantId);
        Assert.Equal(5, config.MaxAttempts);
        Assert.Equal(5, config.LockoutMinutes);
    }

    [Fact]
    public async Task Attempt_config_rejects_out_of_range_and_persists_valid_values()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);

        var tooLow = await svc.SetAttemptConfigAsync(TenantId, 2, 5, UserId, "Manager");
        Assert.False(tooLow.Ok);
        Assert.Equal(PosPinService.PinConfigInvalidCode, tooLow.Code);

        var tooHighAttempts = await svc.SetAttemptConfigAsync(TenantId, 11, 5, UserId, "Manager");
        Assert.False(tooHighAttempts.Ok);

        var tooLowLock = await svc.SetAttemptConfigAsync(TenantId, 5, 0, UserId, "Manager");
        Assert.False(tooLowLock.Ok);

        var tooHighLock = await svc.SetAttemptConfigAsync(TenantId, 5, 31, UserId, "Manager");
        Assert.False(tooHighLock.Ok);

        var ok = await svc.SetAttemptConfigAsync(TenantId, 3, 10, UserId, "Manager");
        Assert.True(ok.Ok);
        var config = await svc.GetAttemptConfigAsync(TenantId);
        Assert.Equal(3, config.MaxAttempts);
        Assert.Equal(10, config.LockoutMinutes);

        var storedAttempts = await db.TenantSettings.SingleAsync(s => s.Key == PosPinService.MaxAttemptsSettingsKey);
        var storedLock = await db.TenantSettings.SingleAsync(s => s.Key == PosPinService.LockoutMinutesSettingsKey);
        Assert.Equal("3", storedAttempts.Value);
        Assert.Equal("10", storedLock.Value);
    }

    [Fact]
    public async Task Attempt_tracking_uses_tenant_max_attempts_and_lockout_minutes()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        await svc.EnsureDefaultAsync(TenantId);
        var set = await svc.SetAttemptConfigAsync(TenantId, 3, 2, UserId, "Manager");
        Assert.True(set.Ok);

        var fresh = await svc.GetAttemptStatusAsync(TenantId, UserId);
        Assert.Equal(3, fresh.RemainingAttempts);
        Assert.Equal(120, fresh.LockoutDurationSeconds);

        await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);
        var afterOne = await svc.GetAttemptStatusAsync(TenantId, UserId);
        Assert.False(afterOne.IsLocked);
        Assert.Equal(2, afterOne.RemainingAttempts);

        await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);
        await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);

        var locked = await svc.GetAttemptStatusAsync(TenantId, UserId);
        Assert.True(locked.IsLocked);
        Assert.Equal(0, locked.RemainingAttempts);
        Assert.InRange(locked.LockoutRemainingSeconds, 1, 120);
        Assert.Equal(120, locked.LockoutDurationSeconds);

        var lockedVerify = await svc.VerifyAsync(TenantId, UserId, "Cashier", "1034", "storno", null);
        Assert.False(lockedVerify.Ok);
        Assert.Equal(429, lockedVerify.StatusCode);
        Assert.Equal(PosPinService.PinLockedCode, lockedVerify.Code);
    }

    [Fact]
    public async Task Failed_attempt_increments_db_row_and_lockout_sets_locked_until()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        await svc.EnsureDefaultAsync(TenantId);

        var fail = await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);
        Assert.False(fail.Ok);

        var afterOne = await db.PosPinAttempts.SingleAsync(a => a.TenantId == TenantId && a.UserId == UserId);
        Assert.Equal(1, afterOne.FailedCount);
        Assert.Null(afterOne.LockedUntilUtc);
        Assert.NotNull(afterOne.LastFailedAtUtc);

        for (var i = 0; i < 4; i++)
            await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);

        var locked = await db.PosPinAttempts.SingleAsync(a => a.TenantId == TenantId && a.UserId == UserId);
        Assert.Equal(5, locked.FailedCount);
        Assert.NotNull(locked.LockedUntilUtc);
        Assert.True(locked.LockedUntilUtc > DateTime.UtcNow);
    }

    [Fact]
    public async Task Successful_verify_resets_failed_count()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        await svc.EnsureDefaultAsync(TenantId);

        await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);
        var ok = await svc.VerifyAsync(TenantId, UserId, "Cashier", "1034", "storno", null);
        Assert.True(ok.Ok);

        var row = await db.PosPinAttempts.SingleAsync(a => a.TenantId == TenantId && a.UserId == UserId);
        Assert.Equal(0, row.FailedCount);
        Assert.Null(row.LockedUntilUtc);
        Assert.Null(row.LastFailedAtUtc);

        var status = await svc.GetAttemptStatusAsync(TenantId, UserId);
        Assert.False(status.IsLocked);
        Assert.Equal(5, status.RemainingAttempts);
    }

    [Fact]
    public async Task Verify_after_lockout_expiry_resets_count()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        await svc.EnsureDefaultAsync(TenantId);

        for (var i = 0; i < 5; i++)
            await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);

        var row = await db.PosPinAttempts.SingleAsync(a => a.TenantId == TenantId && a.UserId == UserId);
        row.LockedUntilUtc = DateTime.UtcNow.AddMinutes(-1);
        row.LastFailedAtUtc = DateTime.UtcNow.AddMinutes(-6);
        await db.SaveChangesAsync();

        var status = await svc.GetAttemptStatusAsync(TenantId, UserId);
        Assert.False(status.IsLocked);
        Assert.Equal(5, status.RemainingAttempts);

        var ok = await svc.VerifyAsync(TenantId, UserId, "Cashier", "1034", "storno", null);
        Assert.True(ok.Ok);
        var reset = await db.PosPinAttempts.SingleAsync(a => a.TenantId == TenantId && a.UserId == UserId);
        Assert.Equal(0, reset.FailedCount);
        Assert.Null(reset.LockedUntilUtc);
    }

    [Fact]
    public async Task Status_reads_db_lockout_state()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        await svc.EnsureDefaultAsync(TenantId);

        db.PosPinAttempts.Add(new PosPinAttempt
        {
            TenantId = TenantId,
            UserId = UserId,
            FailedCount = 5,
            LastFailedAtUtc = DateTime.UtcNow,
            LockedUntilUtc = DateTime.UtcNow.AddMinutes(5),
        });
        await db.SaveChangesAsync();

        var status = await svc.GetAttemptStatusAsync(TenantId, UserId);
        Assert.True(status.IsLocked);
        Assert.Equal(0, status.RemainingAttempts);
        Assert.InRange(status.LockoutRemainingSeconds, 1, 300);
    }

    [Fact]
    public async Task Lockout_survives_new_service_instance()
    {
        await using var db = CreateDb();
        var first = CreateService(db);
        await first.EnsureDefaultAsync(TenantId);
        for (var i = 0; i < 5; i++)
            await first.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);

        var restarted = CreateService(db);
        var status = await restarted.GetAttemptStatusAsync(TenantId, UserId);
        Assert.True(status.IsLocked);
        Assert.Equal(0, status.RemainingAttempts);

        var locked = await restarted.VerifyAsync(TenantId, UserId, "Cashier", "1034", "storno", null);
        Assert.False(locked.Ok);
        Assert.Equal(429, locked.StatusCode);
        Assert.Equal(PosPinService.PinLockedCode, locked.Code);
    }

    [Fact]
    public async Task Concurrent_verify_does_not_double_increment_or_double_lock()
    {
        var dbName = $"PosPin_{Guid.NewGuid():N}";
        await using var db1 = CreateDb(dbName);
        var svc1 = CreateService(db1);
        await svc1.EnsureDefaultAsync(TenantId);

        await using var db2 = CreateDb(dbName, seedTenant: false);
        var svc2 = CreateService(db2);

        var first = svc1.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);
        var second = svc2.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);
        await Task.WhenAll(first, second);

        await using var read = CreateDb(dbName, seedTenant: false);
        var row = await read.PosPinAttempts.SingleAsync(a => a.TenantId == TenantId && a.UserId == UserId);
        Assert.Equal(2, row.FailedCount);
        Assert.Null(row.LockedUntilUtc);

        await using (var dbSeq = CreateDb(dbName, seedTenant: false))
        {
            var seq = CreateService(dbSeq);
            for (var i = 0; i < 3; i++)
                await seq.VerifyAsync(TenantId, UserId, "Cashier", "0000", "storno", null);
        }

        await using var db3 = CreateDb(dbName, seedTenant: false);
        await using var db4 = CreateDb(dbName, seedTenant: false);
        var lockedA = CreateService(db3).VerifyAsync(TenantId, UserId, "Cashier", "1034", "storno", null);
        var lockedB = CreateService(db4).VerifyAsync(TenantId, UserId, "Cashier", "1034", "storno", null);
        var lockedResults = await Task.WhenAll(lockedA, lockedB);
        Assert.All(lockedResults, result =>
        {
            Assert.False(result.Ok);
            Assert.Equal(429, result.StatusCode);
            Assert.Equal(PosPinService.PinLockedCode, result.Code);
        });

        await using var lockedRead = CreateDb(dbName, seedTenant: false);
        var locked = await lockedRead.PosPinAttempts.SingleAsync(a => a.TenantId == TenantId && a.UserId == UserId);
        Assert.Equal(5, locked.FailedCount);
        Assert.NotNull(locked.LockedUntilUtc);
        Assert.True(locked.LockedUntilUtc > DateTime.UtcNow);
    }

    [Fact]
    public async Task Failed_verify_writes_audit_with_cashier_user_id_and_action()
    {
        await using var db = CreateDb();
        var svc = CreatePersistingService(db);
        await svc.EnsureDefaultAsync(TenantId);

        var fail = await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "Nullbeleg", "127.0.0.1");
        Assert.False(fail.Ok);

        var row = await db.AuditLogs.SingleAsync(a => a.ActionType == AuditEventType.PosPinFailed);
        Assert.Equal(UserId, row.UserId);
        Assert.Equal("POS_PIN_FAILED", row.Action);
        Assert.Equal("nullbeleg", row.EntityName);
        Assert.Contains("\"action\":\"nullbeleg\"", row.RequestData ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(AuditLogStatus.Failed, row.Status);
    }

    [Fact]
    public async Task Successful_verify_writes_audit_with_cashier_user_id_and_action()
    {
        await using var db = CreateDb();
        var svc = CreatePersistingService(db);
        await svc.EnsureDefaultAsync(TenantId);

        var ok = await svc.VerifyAsync(TenantId, UserId, "Cashier", "1034", "Monatsbeleg", "127.0.0.1");
        Assert.True(ok.Ok);

        var row = await db.AuditLogs.SingleAsync(a => a.ActionType == AuditEventType.PosPinVerified);
        Assert.Equal(UserId, row.UserId);
        Assert.Equal("POS_PIN_VERIFIED", row.Action);
        Assert.Equal("monatsbeleg", row.EntityName);
        Assert.Contains("\"action\":\"monatsbeleg\"", row.RequestData ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(AuditLogStatus.Success, row.Status);
    }

    [Fact]
    public async Task Query_audit_returns_user_id_and_action_after_verify()
    {
        await using var db = CreateDb();
        var svc = CreatePersistingService(db);
        await svc.EnsureDefaultAsync(TenantId);

        await svc.VerifyAsync(TenantId, UserId, "Cashier", "0000", "cashDrawerOpen", "10.0.0.8");
        await svc.VerifyAsync(TenantId, UserId, "Cashier", "1034", "cashDrawerOpen", "10.0.0.8");

        var page = await svc.QueryAuditAsync(
            TenantId,
            new PosPinAuditQuery { UserId = UserId, Action = "cashDrawerOpen", Page = 1, PageSize = 50 });
        Assert.Equal(2, page.TotalCount);
        Assert.All(page.Items, item =>
        {
            Assert.Equal(UserId, item.UserId);
            Assert.Equal("cashDrawerOpen", item.Action);
            Assert.False(string.IsNullOrWhiteSpace(item.UserName));
        });
        Assert.Contains(page.Items, item => item.Success);
        Assert.Contains(page.Items, item => !item.Success);
    }

    [Fact]
    public async Task Query_audit_filters_by_user_action_success_date_and_pages()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        var otherTenant = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        SeedAudit(db, TenantId, "cashier-a", "Ada Cashier", "storno", success: true, new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc), "10.0.0.1");
        SeedAudit(db, TenantId, "cashier-b", "Ben Cashier", "refund", success: false, new DateTime(2026, 12, 21, 11, 0, 0, DateTimeKind.Utc), "10.0.0.2");
        SeedAudit(db, TenantId, "cashier-a", "Ada Cashier", "storno", success: false, new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc), "10.0.0.1");
        SeedAudit(db, otherTenant, "cashier-a", "Other Tenant", "storno", success: true, new DateTime(2026, 12, 22, 13, 0, 0, DateTimeKind.Utc), "10.0.0.9");
        db.SaveChanges();

        var all = await svc.QueryAuditAsync(TenantId, new PosPinAuditQuery { Page = 1, PageSize = 50 });
        Assert.Equal(3, all.TotalCount);
        Assert.Equal(3, all.Items.Count);
        Assert.All(all.Items, item => Assert.Equal(TenantId, item.TenantId));
        Assert.Equal("cashier-a", all.Items[0].UserId);
        Assert.False(all.Items[0].Success);

        var byUser = await svc.QueryAuditAsync(TenantId, new PosPinAuditQuery { UserId = "cashier-b", Page = 1, PageSize = 50 });
        Assert.Equal(1, byUser.TotalCount);
        Assert.Equal("refund", byUser.Items[0].Action);
        Assert.Equal("Ben Cashier", byUser.Items[0].UserName);
        Assert.Equal("10.0.0.2", byUser.Items[0].Ip);

        var failures = await svc.QueryAuditAsync(TenantId, new PosPinAuditQuery { Success = false, Page = 1, PageSize = 50 });
        Assert.Equal(2, failures.TotalCount);
        Assert.All(failures.Items, item => Assert.False(item.Success));

        var storno = await svc.QueryAuditAsync(TenantId, new PosPinAuditQuery { Action = "storno", Page = 1, PageSize = 50 });
        Assert.Equal(2, storno.TotalCount);
        Assert.All(storno.Items, item => Assert.Equal("storno", item.Action));

        var day = await svc.QueryAuditAsync(
            TenantId,
            new PosPinAuditQuery
            {
                From = new DateTime(2026, 12, 21),
                To = new DateTime(2026, 12, 21),
                Page = 1,
                PageSize = 50,
            });
        Assert.Equal(1, day.TotalCount);
        Assert.Equal("refund", day.Items[0].Action);

        var page1 = await svc.QueryAuditAsync(TenantId, new PosPinAuditQuery { Page = 1, PageSize = 2 });
        var page2 = await svc.QueryAuditAsync(TenantId, new PosPinAuditQuery { Page = 2, PageSize = 2 });
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.Items.Count);
        Assert.Single(page2.Items);
        Assert.Equal(2, page2.Page);
        Assert.Equal(2, page1.PageSize);
    }

    [Fact]
    public async Task Required_actions_roundtrip()
    {
        await using var db = CreateDb();
        var svc = CreateService(db);
        await svc.SetRequiredActionsAsync(TenantId, ["storno", "refund", "unknown"], UserId);
        var actions = await svc.GetRequiredActionsAsync(TenantId);
        Assert.Equal(new[] { "storno", "refund" }, actions);
    }

    [Fact]
    public void ResolveRequiredAction_maps_live_pos_routes()
    {
        using var db = CreateDb();
        var svc = CreateService(db);
        Assert.Equal(PosPinActions.Nullbeleg, svc.ResolveRequiredAction("POST", "/api/rksv/special-receipts/nullbeleg"));
        Assert.Equal(PosPinActions.Storno, svc.ResolveRequiredAction("POST", "/api/pos/storno"));
        Assert.Equal(PosPinActions.Refund, svc.ResolveRequiredAction("POST", "/api/pos/payment/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/refund"));
        Assert.Equal(PosPinActions.Tagesbeleg, svc.ResolveRequiredAction("POST", "/api/pos/shift/daily-closing"));
        Assert.Null(svc.ResolveRequiredAction("POST", "/api/pos/shift/auto-close"));
    }

    private static void SeedAudit(
        AppDbContext db,
        Guid tenantId,
        string userId,
        string userName,
        string action,
        bool success,
        DateTime timestampUtc,
        string ip)
    {
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            SessionId = "pin-audit-test",
            UserId = userId,
            UserEmail = $"{userId}@example.com",
            UserRole = "Cashier",
            ActorDisplayName = userName,
            Action = success ? "POS_PIN_VERIFIED" : "POS_PIN_FAILED",
            ActionType = success ? AuditEventType.PosPinVerified : AuditEventType.PosPinFailed,
            EntityType = "PosPin",
            Status = success ? AuditLogStatus.Success : AuditLogStatus.Failed,
            Timestamp = timestampUtc,
            IpAddress = ip,
            RequestData = $"{{\"action\":\"{action}\",\"ipAddress\":\"{ip}\"}}",
            Description = success ? "POS PIN verified" : "POS PIN verification failed",
        });
    }

    private static AppDbContext CreateDb(string? databaseName = null, bool seedTenant = true)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName ?? $"PosPin_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var db = new AppDbContext(options, new FixedTenantAccessor(TenantId));
        if (seedTenant)
        {
            db.Tenants.Add(new Tenant
            {
                Id = TenantId,
                Name = "PIN Tenant",
                Slug = "pin-tenant",
                CreatedAt = DateTime.UtcNow,
                IsActive = true,
            });
            db.SaveChanges();
        }

        return db;
    }

    private static PosPinService CreateService(AppDbContext db)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:SecretKey"] = "test-secret-key-at-least-32-characters-long!!",
                ["JwtSettings:Issuer"] = "KasseAPI-Test",
                ["JwtSettings:Audience"] = "KasseAPIUsers-Test",
            })
            .Build();
        var audit = new Mock<IAuditLogService>();
        audit.Setup(a => a.LogSystemOperationAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()))
            .ReturnsAsync(new AuditLog());

        return new PosPinService(
            db,
            audit.Object,
            new JwtAccessTokenIssuer(config),
            config,
            NullLogger<PosPinService>.Instance);
    }

    private static PosPinService CreatePersistingService(AppDbContext db)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:SecretKey"] = "test-secret-key-at-least-32-characters-long!!",
                ["JwtSettings:Issuer"] = "KasseAPI-Test",
                ["JwtSettings:Audience"] = "KasseAPIUsers-Test",
            })
            .Build();
        var httpContextAccessor = new Mock<IHttpContextAccessor>();
        httpContextAccessor.Setup(x => x.HttpContext).Returns((HttpContext?)null);
        var actorResolver = new Mock<IActorDisplayNameResolver>();
        actorResolver.Setup(x => x.ResolveAsync(It.IsAny<IList<string>>()))
            .ReturnsAsync(new Dictionary<string, string>());
        actorResolver.Setup(x => x.ResolveLoginLabelsAsync(It.IsAny<IList<string>>()))
            .ReturnsAsync(new Dictionary<string, string>());
        var retentionOptions = new Mock<IOptions<AuditRetentionOptions>>();
        retentionOptions.Setup(x => x.Value).Returns(new AuditRetentionOptions());
        var audit = new AuditLogService(
            db,
            NullLogger<AuditLogService>.Instance,
            httpContextAccessor.Object,
            new FixedTenantAccessor(TenantId),
            actorResolver.Object,
            retentionOptions.Object);

        return new PosPinService(
            db,
            audit,
            new JwtAccessTokenIssuer(config),
            config,
            NullLogger<PosPinService>.Instance);
    }

    private sealed class FixedTenantAccessor(Guid? tenantId) : ICurrentTenantAccessor
    {
        public Guid? TenantId { get; set; } = tenantId;
        public string? TenantSlug { get; set; }
    }
}
