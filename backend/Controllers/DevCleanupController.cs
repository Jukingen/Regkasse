using KasseAPI_Final.Authorization;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.DTOs;
using KasseAPI_Final.Security;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Dev;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Controllers;

/// <summary>
/// Development-only maintenance endpoints (no-op / hidden outside Development).
/// </summary>
[Authorize]
[ApiController]
[Route("api/dev/cleanup")]
[Produces("application/json")]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class DevCleanupController : ControllerBase
{
    private readonly IHostEnvironment _environment;
    private readonly AppDbContext _db;
    private readonly ISettingsTenantResolver _settingsTenantResolver;
    private readonly IAuditLogService _auditLogService;
    private readonly ILogger<DevCleanupController> _logger;

    public DevCleanupController(
        IHostEnvironment environment,
        AppDbContext db,
        ISettingsTenantResolver settingsTenantResolver,
        IAuditLogService auditLogService,
        ILogger<DevCleanupController> logger)
    {
        _environment = environment;
        _db = db;
        _settingsTenantResolver = settingsTenantResolver;
        _auditLogService = auditLogService;
        _logger = logger;
    }

    /// <summary>
    /// Removes test users (bar/cafe/test email patterns) and their tenant memberships.
    /// </summary>
    /// <summary>
    /// Hard-deletes all products (and optionally categories) for one tenant — Development only.
    /// Use before a fresh demo catalog import. Requires products.manage or SuperAdmin.
    /// </summary>
    [HttpPost("tenant-catalog")]
    [HasPermission(AppPermissions.ProductManage)]
    [ProducesResponseType(typeof(DevTenantCatalogCleanupResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DevTenantCatalogCleanupResult>> PurgeTenantCatalog(
        [FromBody] DevTenantCatalogCleanupRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!_environment.IsDevelopment())
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = "Dev catalog purge requires ASPNETCORE_ENVIRONMENT=Development. Prefer POST /api/admin/products/dev/purge-catalog." });
        }

        if (request.ConfirmPhrase != DevTenantCatalogCleanup.ConfirmPhrase
            && request.ConfirmPhrase != DevTenantCatalogCleanup.FiscalOverridePhrase)
        {
            return BadRequest(new
            {
                message = $"Invalid confirm phrase. Use {DevTenantCatalogCleanup.ConfirmPhrase}.",
            });
        }

        Guid tenantId;
        try
        {
            tenantId = await ResolveCleanupTenantIdAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }

        if (tenantId == Guid.Empty)
            return BadRequest(new { message = "Tenant could not be resolved." });

        try
        {
            var result = await DevTenantCatalogCleanup.ExecuteAsync(
                _db,
                tenantId,
                request.IncludeCategories,
                allowFiscalOverride: request.ConfirmPhrase == DevTenantCatalogCleanup.FiscalOverridePhrase,
                cancellationToken).ConfigureAwait(false);

            _logger.LogWarning(
                "Dev tenant catalog purge: tenant={TenantId} products={Products} categories={Categories} fiscalPayments={HasFiscal}",
                result.TenantId,
                result.ProductsDeleted,
                result.CategoriesDeleted,
                result.HasFiscalPayments);

            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("orphaned-users")]
    [Authorize(Roles = Roles.SuperAdmin)]
    [ProducesResponseType(typeof(DevOrphanedUserCleanupResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DevOrphanedUserCleanupResponse>> CleanupOrphanedUsers(
        CancellationToken cancellationToken = default)
    {
        if (!_environment.IsDevelopment())
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = "Dev catalog purge requires ASPNETCORE_ENVIRONMENT=Development. Prefer POST /api/admin/products/dev/purge-catalog." });
        }

        var users = await DevOrphanedUserCleanup
            .WhereOrphanedTestUserEmail(_db.Users)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (users.Count == 0)
        {
            return Ok(new DevOrphanedUserCleanupResponse(
                "Cleanup completed",
                DeletedMemberships: 0,
                DeletedUsers: 0));
        }

        var candidateIds = users.Select(u => u.Id).ToList();
        var restrictedIds = await _db.PaymentDetails
            .IgnoreQueryFilters()
            .Where(payment => candidateIds.Contains(payment.CashierId))
            .Select(payment => payment.CashierId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var blocked = restrictedIds.ToHashSet(StringComparer.Ordinal);
        users = users.Where(user => !blocked.Contains(user.Id)).ToList();
        if (users.Count == 0)
        {
            return Ok(new DevOrphanedUserCleanupResponse(
                "Cleanup completed",
                DeletedMemberships: 0,
                DeletedUsers: 0));
        }

        var userIds = users.Select(u => u.Id).ToList();
        var deletedMemberships = 0;

        if (_db.Database.IsRelational())
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);
            deletedMemberships = await DeleteOrphanedUsersAsync(userIds, users, cancellationToken)
                .ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            deletedMemberships = await DeleteOrphanedUsersAsync(userIds, users, cancellationToken)
                .ConfigureAwait(false);
        }

        return Ok(new DevOrphanedUserCleanupResponse(
            "Cleanup completed",
            deletedMemberships,
            users.Count));
    }

    private async Task<int> DeleteOrphanedUsersAsync(
        List<string> userIds,
        List<ApplicationUser> users,
        CancellationToken cancellationToken)
    {
        await DevUserCartCleanup.ClearSplitSessionsForUsersAsync(_db, userIds, cancellationToken)
            .ConfigureAwait(false);
        await DevUserShiftClosingCleanup.ClearForUsersAsync(_db, userIds, cancellationToken)
            .ConfigureAwait(false);
        await DevUserCartCleanup.DeleteCartsForUsersAsync(_db, userIds, cancellationToken)
            .ConfigureAwait(false);

        var memberships = await _db.UserTenantMemberships
            .IgnoreQueryFilters()
            .Where(m => userIds.Contains(m.UserId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (memberships.Count > 0)
            _db.UserTenantMemberships.RemoveRange(memberships);

        _db.Users.RemoveRange(users);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Dev orphaned-user cleanup removed {MembershipCount} memberships and {UserCount} users",
            memberships.Count,
            users.Count);

        return memberships.Count;
    }

    private async Task<Guid> ResolveCleanupTenantIdAsync(
        DevTenantCatalogCleanupRequest request,
        CancellationToken cancellationToken)
    {
        if (User.IsInRole(Roles.SuperAdmin)
            || User.Claims.Any(c =>
                (string.Equals(c.Type, "role", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(c.Type, System.Security.Claims.ClaimTypes.Role, StringComparison.OrdinalIgnoreCase))
                && string.Equals(c.Value, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase)))
        {
            if (request.TenantId.HasValue && request.TenantId.Value != Guid.Empty)
                return request.TenantId.Value;

            if (!string.IsNullOrWhiteSpace(request.TenantSlug))
            {
                var slug = request.TenantSlug.Trim();
                var tenant = await _db.Tenants.AsNoTracking()
                    .FirstOrDefaultAsync(
                        t => t.Slug.ToLower() == slug.ToLower(),
                        cancellationToken)
                    .ConfigureAwait(false);
                if (tenant != null)
                    return tenant.Id;

                throw new InvalidOperationException($"Tenant slug '{slug}' was not found.");
            }
        }

        return await _settingsTenantResolver.ResolveEffectiveTenantIdAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Counts load-test cashiers that can be removed. Does not delete anything.
    /// </summary>
    [HttpGet("load-test-users")]
    [Authorize(Roles = Roles.SuperAdmin)]
    [ProducesResponseType(typeof(DevLoadTestUserCleanupPreview), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DevLoadTestUserCleanupPreview>> PreviewLoadTestUsers(
        CancellationToken cancellationToken)
    {
        var denied = DenyUnlessDevelopmentSuperAdmin();
        if (denied != null)
            return denied;

        var preview = await DevLoadTestUserCleanup.PreviewAsync(_db, cancellationToken).ConfigureAwait(false);
        return Ok(preview);
    }

    /// <summary>
    /// Hard-deletes load-test cashiers that have no fiscal trace and no customer link.
    /// </summary>
    [HttpPost("load-test-users")]
    [Authorize(Roles = Roles.SuperAdmin)]
    [ProducesResponseType(typeof(DevLoadTestUserCleanupResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DevLoadTestUserCleanupResult>> DeleteLoadTestUsers(
        [FromBody] DevLoadTestUserCleanupRequest? request,
        CancellationToken cancellationToken)
    {
        var denied = DenyUnlessDevelopmentSuperAdmin();
        if (denied != null)
            return denied;

        if (!string.Equals(request?.Confirmation, DevLoadTestUserCleanup.ConfirmPhrase, StringComparison.Ordinal))
        {
            return BadRequest(new
            {
                message = "Confirmation phrase is required.",
            });
        }

        var actorId = User.GetActorUserId();
        if (string.IsNullOrWhiteSpace(actorId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Super Admin actor is required.",
            });
        }

        var result = await DevLoadTestUserCleanup.DeleteAsync(_db, cancellationToken).ConfigureAwait(false);

        await _auditLogService.LogSystemOperationAsync(
                action: "LOAD_TEST_USER_CLEANUP",
                entityType: "ApplicationUser",
                userId: actorId,
                userRole: Roles.SuperAdmin,
                description:
                    $"Deleted {result.Deleted} load-test users; skipped fiscal {result.SkippedFiscal}, customer link {result.SkippedCustomerLink}, restrict {result.SkippedRestrict}.",
                actionType: AuditEventType.UserDeleted,
                newValues: result)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Dev load-test user cleanup deleted {Deleted} users (skipped fiscal {SkippedFiscal}, customer link {SkippedCustomerLink}, restrict {SkippedRestrict}) by {ActorId}",
            result.Deleted,
            result.SkippedFiscal,
            result.SkippedCustomerLink,
            result.SkippedRestrict,
            actorId);

        return Ok(result);
    }

    /// <summary>
    /// Counts load-test cash registers (LT-* / K6-*) on the dev tenant and their dependent rows.
    /// Does not delete anything.
    /// </summary>
    [HttpGet("load-test-cash-registers")]
    [Authorize(Roles = Roles.SuperAdmin)]
    [ProducesResponseType(typeof(DevLoadTestCashRegisterCleanupPreview), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DevLoadTestCashRegisterCleanupPreview>> PreviewLoadTestCashRegisters(
        CancellationToken cancellationToken)
    {
        var denied = DenyUnlessDevelopmentSuperAdmin();
        if (denied != null)
            return denied;

        var preview = await DevLoadTestCashRegisterCleanup.PreviewAsync(_db, cancellationToken)
            .ConfigureAwait(false);
        return Ok(preview);
    }

    /// <summary>
    /// Hard-deletes load-test cash registers on the dev tenant and their fiscal dependents in one transaction.
    /// </summary>
    [HttpPost("load-test-cash-registers")]
    [Authorize(Roles = Roles.SuperAdmin)]
    [ProducesResponseType(typeof(DevLoadTestCashRegisterCleanupResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DevLoadTestCashRegisterCleanupResult>> DeleteLoadTestCashRegisters(
        [FromBody] DevLoadTestCashRegisterCleanupRequest? request,
        CancellationToken cancellationToken)
    {
        var denied = DenyUnlessDevelopmentSuperAdmin();
        if (denied != null)
            return denied;

        if (!string.Equals(
                request?.Confirmation,
                DevLoadTestCashRegisterCleanup.ConfirmPhrase,
                StringComparison.Ordinal))
        {
            return BadRequest(new { message = "Confirmation phrase is required." });
        }

        var actorId = User.GetActorUserId();
        if (string.IsNullOrWhiteSpace(actorId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Super Admin actor is required.",
            });
        }

        DevLoadTestCashRegisterCleanupResult result;
        try
        {
            result = await DevLoadTestCashRegisterCleanup.DeleteAsync(_db, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (LoadTestCashRegisterCleanupBlockedException ex)
        {
            return Conflict(new { message = ex.Message });
        }

        await _auditLogService.LogSystemOperationAsync(
                action: "LOAD_TEST_REGISTERS_DELETED",
                entityType: "CashRegister",
                userId: actorId,
                userRole: Roles.SuperAdmin,
                description:
                    $"Deleted {result.DeletedRegisters} load-test cash registers and {result.DeletedDependentRows} dependent rows.",
                newValues: result)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Dev load-test cash register cleanup deleted {Registers} registers and {Rows} dependent rows by {ActorId}",
            result.DeletedRegisters,
            result.DeletedDependentRows,
            actorId);

        return Ok(result);
    }

    /// <summary>
    /// Counts TSE devices whose cash-register link is gone and that have no fiscal trace.
    /// Does not delete anything.
    /// </summary>
    [HttpGet("orphaned-tse-devices")]
    [Authorize(Roles = Roles.SuperAdmin)]
    [ProducesResponseType(typeof(OrphanedTseDeviceCleanupPreview), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<OrphanedTseDeviceCleanupPreview>> PreviewOrphanedTseDevices(
        CancellationToken cancellationToken)
    {
        var denied = DenyUnlessDevelopmentSuperAdmin();
        if (denied != null)
            return denied;

        var preview = await DevOrphanedTseDeviceCleanup.PreviewAsync(_db, cancellationToken)
            .ConfigureAwait(false);
        return Ok(preview);
    }

    /// <summary>
    /// Hard-deletes orphaned TSE devices and their health samples in one transaction.
    /// </summary>
    [HttpPost("orphaned-tse-devices")]
    [Authorize(Roles = Roles.SuperAdmin)]
    [ProducesResponseType(typeof(OrphanedTseDeviceCleanupResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<OrphanedTseDeviceCleanupResult>> DeleteOrphanedTseDevices(
        [FromBody] OrphanedTseDeviceCleanupRequest? request,
        CancellationToken cancellationToken)
    {
        var denied = DenyUnlessDevelopmentSuperAdmin();
        if (denied != null)
            return denied;

        if (!string.Equals(
                request?.Confirmation,
                DevOrphanedTseDeviceCleanup.ConfirmPhrase,
                StringComparison.Ordinal))
        {
            return BadRequest(new { message = "Confirmation phrase is required." });
        }

        var actorId = User.GetActorUserId();
        if (string.IsNullOrWhiteSpace(actorId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Super Admin actor is required.",
            });
        }

        var result = await DevOrphanedTseDeviceCleanup.DeleteAsync(_db, cancellationToken)
            .ConfigureAwait(false);

        await _auditLogService.LogSystemOperationAsync(
                action: "ORPHANED_TSE_DEVICES_DELETED",
                entityType: "TseDevice",
                userId: actorId,
                userRole: Roles.SuperAdmin,
                description:
                    $"Deleted {result.DeletedDevices} orphaned TSE devices and {result.DeletedHealthSamples} health samples.",
                newValues: result)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Dev orphaned TSE cleanup deleted {Devices} devices and {Samples} health samples by {ActorId}",
            result.DeletedDevices,
            result.DeletedHealthSamples,
            actorId);

        return Ok(result);
    }

    /// <summary>
    /// Counts load-test mandants (<c>lt-tNNN</c>). Does not delete anything.
    /// </summary>
    [HttpGet("load-test-tenants")]
    [Authorize(Roles = Roles.SuperAdmin)]
    [ProducesResponseType(typeof(DevLoadTestTenantCleanupPreview), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DevLoadTestTenantCleanupPreview>> PreviewLoadTestTenants(
        CancellationToken cancellationToken)
    {
        var denied = DenyUnlessDevelopmentSuperAdmin();
        if (denied != null)
            return denied;

        var preview = await DevLoadTestTenantCleanup.PreviewAsync(_db, cancellationToken)
            .ConfigureAwait(false);
        return Ok(preview);
    }

    /// <summary>
    /// Hard-deletes load-test mandants and their rows in one transaction.
    /// Operational demo tenants are never selected.
    /// </summary>
    [HttpPost("load-test-tenants")]
    [Authorize(Roles = Roles.SuperAdmin)]
    [ProducesResponseType(typeof(DevLoadTestTenantCleanupResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DevLoadTestTenantCleanupResult>> DeleteLoadTestTenants(
        [FromBody] DevLoadTestTenantCleanupRequest? request,
        CancellationToken cancellationToken)
    {
        var denied = DenyUnlessDevelopmentSuperAdmin();
        if (denied != null)
            return denied;

        if (!string.Equals(
                request?.Confirmation,
                DevLoadTestTenantCleanup.ConfirmPhrase,
                StringComparison.Ordinal))
        {
            return BadRequest(new { message = "Confirmation phrase is required." });
        }

        var actorId = User.GetActorUserId();
        if (string.IsNullOrWhiteSpace(actorId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Super Admin actor is required.",
            });
        }

        DevLoadTestTenantCleanupResult result;
        try
        {
            result = await DevLoadTestTenantCleanup.DeleteAsync(_db, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (LoadTestTenantCleanupBlockedException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (LoadTestCashRegisterCleanupBlockedException ex)
        {
            return Conflict(new { message = ex.Message });
        }

        await _auditLogService.LogSystemOperationAsync(
                action: "LOAD_TEST_TENANTS_DELETED",
                entityType: "Tenant",
                userId: actorId,
                userRole: Roles.SuperAdmin,
                description:
                    $"Deleted {result.DeletedTenants} load-test tenants, {result.DeletedUsers} users, {result.DeletedRegisters} registers; skipped shared users {result.SkippedSharedUsers}.",
                newValues: result)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Dev load-test tenant cleanup deleted {Tenants} tenants, {Users} users, {Registers} registers by {ActorId}",
            result.DeletedTenants,
            result.DeletedUsers,
            result.DeletedRegisters,
            actorId);

        return Ok(result);
    }

    private ActionResult? DenyUnlessDevelopmentSuperAdmin()
    {
        if (!_environment.IsDevelopment())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "This cleanup is available only in Development.",
            });
        }

        if (!IsSuperAdminCaller())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Super Admin role is required.",
            });
        }

        return null;
    }

    private bool IsSuperAdminCaller()
    {
        if (User.IsInRole(Roles.SuperAdmin))
            return true;

        return string.Equals(User.GetActorRole(), Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record DevOrphanedUserCleanupResponse(
    string Message,
    int DeletedMemberships,
    int DeletedUsers);
