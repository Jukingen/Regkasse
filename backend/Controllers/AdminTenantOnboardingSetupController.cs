using KasseAPI_Final.Authorization;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Rksv;
using KasseAPI_Final.Security;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.AdminCashRegisters;
using KasseAPI_Final.Services.AdminTenants;
using KasseAPI_Final.Services.Limits;
using KasseAPI_Final.Services.Tse;
using KasseAPI_Final.Services.VerticalProfiles;
using KasseAPI_Final.Tse.Fiskaly;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KasseAPI_Final.Controllers;

/// <summary>
/// Super Admin POS-ready onboarding actions for one mandant.
/// Route <c>tenantId</c> is the target; ambient JWT tenant is not required.
/// Startbeleg reuses <see cref="IRksvSpecialReceiptService"/> — no new signing path.
/// </summary>
[ApiController]
[Route("api/admin/tenants/{tenantId:guid}")]
[Authorize(Roles = Roles.SuperAdmin)]
[Produces("application/json")]
public sealed class AdminTenantOnboardingSetupController : ControllerBase
{
    private readonly ITenantOnboardingSetupService _setup;
    private readonly ICashRegisterManagementService _registers;
    private readonly ICashRegisterShiftService _shifts;
    private readonly ICashRegisterPermissionService _permissions;
    private readonly IRksvSpecialReceiptService _specialReceipts;
    private readonly IVerticalProfileService _profiles;
    private readonly IFiskalyCredentialAdminService? _fiskaly;
    private readonly ILogger<AdminTenantOnboardingSetupController> _logger;

    public AdminTenantOnboardingSetupController(
        ITenantOnboardingSetupService setup,
        ICashRegisterManagementService registers,
        ICashRegisterShiftService shifts,
        ICashRegisterPermissionService permissions,
        IRksvSpecialReceiptService specialReceipts,
        IVerticalProfileService profiles,
        ILogger<AdminTenantOnboardingSetupController> logger,
        IFiskalyCredentialAdminService? fiskaly = null)
    {
        _setup = setup;
        _registers = registers;
        _shifts = shifts;
        _permissions = permissions;
        _specialReceipts = specialReceipts;
        _profiles = profiles;
        _logger = logger;
        _fiskaly = fiskaly;
    }

    [HttpGet("onboarding-setup")]
    [ProducesResponseType(typeof(TenantOnboardingSetupStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TenantOnboardingSetupStatusDto>> GetStatus(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var (status, error) = await _setup.GetStatusAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return error is null ? Ok(status) : ToError(error);
    }

    [HttpGet("company-settings")]
    [ProducesResponseType(typeof(TenantOnboardingCompanySettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TenantOnboardingCompanySettingsDto>> GetCompanySettings(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var (settings, error) = await _setup.GetCompanySettingsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return error is null ? Ok(settings) : ToError(error);
    }

    [HttpPut("company-settings")]
    [ProducesResponseType(typeof(TenantOnboardingCompanySettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TenantOnboardingCompanySettingsDto>> UpdateCompanySettings(
        Guid tenantId,
        [FromBody] UpdateTenantOnboardingCompanySettingsRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var (settings, error) = await _setup
            .UpdateCompanySettingsAsync(tenantId, request, ActorUserId, ActorRole, cancellationToken)
            .ConfigureAwait(false);
        return error is null ? Ok(settings) : ToError(error);
    }

    [HttpGet("receipt-settings")]
    [ProducesResponseType(typeof(ReceiptSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReceiptSettingsDto>> GetReceiptSettings(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var (settings, error) = await _setup.GetReceiptSettingsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return error is null ? Ok(settings) : ToError(error);
    }

    [HttpPost("receipt-settings")]
    [ProducesResponseType(typeof(ReceiptSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReceiptSettingsDto>> UpdateReceiptSettings(
        Guid tenantId,
        [FromBody] UpdateReceiptSettingsRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
            return BadRequest(new { message = "Request body is required." });
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var (settings, error) = await _setup
            .UpdateReceiptSettingsAsync(tenantId, request, ActorUserId, ActorRole, cancellationToken)
            .ConfigureAwait(false);
        return error is null ? Ok(settings) : ToError(error);
    }

    [HttpPost("cash-registers/{registerId:guid}/assign")]
    [ProducesResponseType(typeof(CashRegisterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CashRegisterDto>> AssignRegister(
        Guid tenantId,
        Guid registerId,
        [FromBody] AssignCashRegisterUserRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
            return BadRequest(new { message = "Request body is required." });

        if (!await EnsureTenantAndRegisterAsync(tenantId, registerId, cancellationToken).ConfigureAwait(false))
            return NotFound(new { message = "Tenant not found." });

        var permission = await _permissions
            .CanAssignUserAsync(registerId, request.UserId, User, cancellationToken)
            .ConfigureAwait(false);
        if (!permission.IsAllowed)
            return PermissionDenied(permission);

        try
        {
            var dto = await _registers.AssignUserAsync(
                    registerId,
                    request,
                    ActorUserId,
                    ActorRole,
                    actorIsSuperAdmin: true,
                    cancellationToken)
                .ConfigureAwait(false);
            return Ok(dto);
        }
        catch (CashRegisterAssignmentConflictException ex)
        {
            return Conflict(new { message = ex.Message, code = CashRegisterAssignmentConflictException.ErrorCode });
        }
        catch (LimitExceededException ex)
        {
            return Conflict(ex.ToConflictBody());
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("cash-registers/{registerId:guid}/open")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> OpenRegister(
        Guid tenantId,
        Guid registerId,
        [FromBody] TenantOnboardingOpenRegisterRequest? request,
        CancellationToken cancellationToken)
    {
        if (!await EnsureTenantAndRegisterAsync(tenantId, registerId, cancellationToken).ConfigureAwait(false))
            return NotFound(new { message = "Tenant not found." });

        await _setup.BindTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);

        var permission = await _permissions.CanOpenAsync(registerId, User, cancellationToken).ConfigureAwait(false);
        if (!permission.IsAllowed)
            return PermissionDenied(permission);

        var result = await _shifts.TryOpenCashRegisterAsync(
                registerId,
                ActorUserId,
                request?.OpeningBalance ?? 0m,
                "Kasa açılışı",
                allowIdempotentSameUser: true,
                cancellationToken)
            .ConfigureAwait(false);

        return result.Kind switch
        {
            CashRegisterOpenKind.SuccessOpened or CashRegisterOpenKind.SuccessIdempotentAlreadyOpen =>
                Ok(new { message = "Cash register opened." }),
            CashRegisterOpenKind.FailedNotFound =>
                NotFound(new { message = "Cash register not found." }),
            CashRegisterOpenKind.FailedAlreadyOpenSameUserNotIdempotent =>
                BadRequest(new { message = "Cash register is already open." }),
            CashRegisterOpenKind.FailedConflictOtherUser =>
                Conflict(new { message = "Cash register is open on another shift." }),
            CashRegisterOpenKind.FailedStartbelegRequired =>
                BadRequest(new { message = "Startbeleg muss erstellt werden.", code = "STARTBELEG_REQUIRED" }),
            CashRegisterOpenKind.FailedMonatsbelegRequired =>
                BadRequest(new { message = "Monatsbeleg is required.", code = "MONATSBELEG_REQUIRED" }),
            CashRegisterOpenKind.FailedActorAlreadyHasOtherOpenRegister =>
                Conflict(new { message = "The actor already has another open cash register." }),
            CashRegisterOpenKind.FailedInvalidState =>
                BadRequest(new { message = "Cash register cannot be opened in its current state." }),
            _ => StatusCode(StatusCodes.Status500InternalServerError, new { message = "Cash register open failed." }),
        };
    }

    [HttpPost("rksv/startbeleg")]
    [ProducesResponseType(typeof(CreateStartbelegResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateStartbelegResponse>> CreateStartbeleg(
        Guid tenantId,
        [FromBody] CreateStartbelegRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        if (!await EnsureTenantAndRegisterAsync(tenantId, request.CashRegisterId, cancellationToken).ConfigureAwait(false))
            return NotFound(new { message = "Tenant not found." });

        await _setup.BindTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);

        var permission = await _permissions
            .CanCreateSonderbelegAsync(request.CashRegisterId, User, cancellationToken)
            .ConfigureAwait(false);
        if (!permission.IsAllowed)
            return PermissionDenied(permission);

        try
        {
            var result = await _specialReceipts
                .CreateStartbelegAsync(request, ActorUserId, cancellationToken)
                .ConfigureAwait(false);
            return Ok(result);
        }
        catch (RksvOperationGuardException ex)
        {
            if (ex.ErrorCode is RksvGuardErrorCodes.DuplicateStartbeleg)
                return Conflict(new { message = ex.Message, code = ex.ErrorCode });
            return BadRequest(new { message = ex.Message, code = ex.ErrorCode });
        }
        catch (Exception ex) when (ex is FiskalyApiException or TseUnavailableException)
        {
            _logger.LogWarning(ex, "Onboarding Startbeleg failed for tenant {TenantId}", tenantId);
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
                return Conflict(new { message = ex.Message });
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("pos-ui")]
    [ProducesResponseType(typeof(PosUiConfigDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PosUiConfigDto>> GetPosUi(Guid tenantId, CancellationToken cancellationToken)
    {
        var (config, error) = await _setup.GetPosUiAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return error is null ? Ok(config) : ToError(error);
    }

    [HttpPut("pos-ui")]
    [ProducesResponseType(typeof(PosUiConfigDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PosUiConfigDto>> UpdatePosUi(
        Guid tenantId,
        [FromBody] UpdatePosUiConfigRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        var status = await _setup.GetStatusAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (status.Error is not null)
            return ToError(status.Error);

        await _setup.BindTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var (config, error) = await _profiles.UpdatePosUiForCurrentTenantAsync(
                request.Storno,
                request.Voucher,
                request.CartPosition,
                ActorUserId,
                ActorRole,
                request.HiddenCategories,
                request.QuickCashButtons,
                request.CategoryOrder,
                request.TableCount,
                request.TableNames,
                request.FavoriteProductIds,
                request.Tips,
                request.TipOptions,
                cancellationToken)
            .ConfigureAwait(false);

        if (error is null && config is not null)
            return Ok(config);

        return error?.Code switch
        {
            VerticalProfileUpdateErrorCodes.InvalidOverrides =>
                BadRequest(new { code = error.Code, message = error.Message }),
            _ => NotFound(new { code = error?.Code ?? VerticalProfileUpdateErrorCodes.TenantNotFound, message = error?.Message }),
        };
    }

    [HttpGet("fiskaly-credentials")]
    [ProducesResponseType(typeof(FiskalyTenantCredentialStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FiskalyTenantCredentialStatusDto>> GetFiskalyCredentials(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var status = await _setup.GetStatusAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (status.Error is not null)
            return ToError(status.Error);
        if (_fiskaly is null)
            return NotFound(new { message = "Tenant was not found." });

        await _setup.BindTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var credentials = await _fiskaly.GetAsync(cancellationToken).ConfigureAwait(false);
        return credentials is null ? NotFound(new { message = "Tenant was not found." }) : Ok(credentials);
    }

    [HttpPut("fiskaly-credentials")]
    [ProducesResponseType(typeof(FiskalyTenantCredentialStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FiskalyTenantCredentialStatusDto>> PutFiskalyCredentials(
        Guid tenantId,
        [FromBody] UpsertFiskalyTenantCredentialRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
            return BadRequest(new { message = "Request body is required." });

        var status = await _setup.GetStatusAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (status.Error is not null)
            return ToError(status.Error);
        if (_fiskaly is null)
            return NotFound(new { message = "Tenant was not found." });

        await _setup.BindTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var result = await _fiskaly.UpsertAsync(request, ActorUserId, cancellationToken).ConfigureAwait(false);
        if (result.StatusCode == StatusCodes.Status404NotFound)
            return NotFound(new { message = result.Error });
        if (result.StatusCode == StatusCodes.Status400BadRequest)
            return BadRequest(new { message = result.Error });
        return Ok(result.Body);
    }

    private string ActorUserId => User.GetActorUserId() ?? "unknown";

    private string ActorRole => User.GetActorRole() ?? Roles.SuperAdmin;

    private async Task<bool> EnsureTenantAndRegisterAsync(
        Guid tenantId,
        Guid registerId,
        CancellationToken cancellationToken)
    {
        var status = await _setup.GetStatusAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (status.Error is not null)
            return false;
        return await _setup.RegisterBelongsToTenantAsync(tenantId, registerId, cancellationToken).ConfigureAwait(false);
    }

    private ActionResult PermissionDenied(CashRegisterPermissionResult permission) =>
        permission.Decision == CashRegisterPermissionDecision.NotFound
            ? NotFound(new { message = "Cash register not found.", code = permission.Code })
            : StatusCode(StatusCodes.Status403Forbidden, new { message = "Register operation is not permitted.", code = permission.Code });

    private ActionResult ToError(TenantOnboardingSetupError error) =>
        error.StatusCode == StatusCodes.Status404NotFound
            ? NotFound(new { message = error.Message, code = error.Code })
            : StatusCode(error.StatusCode, new { message = error.Message, code = error.Code });
}
