using KasseAPI_Final.Authorization;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Localization;
using KasseAPI_Final.Models;
using KasseAPI_Final.Rksv;
using KasseAPI_Final.Security;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Activity;
using KasseAPI_Final.Services.Localization;
using KasseAPI_Final.Services.Tse;
using KasseAPI_Final.Tenancy;
using KasseAPI_Final.Tse.Fiskaly;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace KasseAPI_Final.Controllers;

/// <summary>
/// RKSV Sonderbelege (admin + authorized POS for Startbeleg / Monatsbeleg / Jahresbeleg). Not exposed on POS payment routes.
/// </summary>
[Authorize]
[ApiController]
[Route("api/rksv/special-receipts")]
public sealed class RksvSpecialReceiptsController : ControllerBase
{
    private readonly IRksvSpecialReceiptService _specialReceipts;
    private readonly IPosCriticalActionAuditService _posCriticalAudit;
    private readonly IAuditLogService _auditLogService;
    private readonly ICashRegisterPermissionService _permissions;
    private readonly IApiMessageLocalizer _messages;
    private readonly IActivityEventPublisher _activityEvents;
    private readonly ICurrentTenantAccessor _tenantAccessor;
    private readonly ILogger<RksvSpecialReceiptsController> _logger;

    public RksvSpecialReceiptsController(
        IRksvSpecialReceiptService specialReceipts,
        IPosCriticalActionAuditService posCriticalAudit,
        IAuditLogService auditLogService,
        ICashRegisterPermissionService permissions,
        IApiMessageLocalizer messages,
        IActivityEventPublisher activityEvents,
        ICurrentTenantAccessor tenantAccessor,
        ILogger<RksvSpecialReceiptsController> logger)
    {
        _specialReceipts = specialReceipts;
        _posCriticalAudit = posCriticalAudit;
        _auditLogService = auditLogService;
        _permissions = permissions;
        _messages = messages;
        _activityEvents = activityEvents;
        _tenantAccessor = tenantAccessor;
        _logger = logger;
    }

    /// <summary>
    /// Rejects the request when the actor may not sign a Sonderbeleg onto this register, and returns null otherwise.
    /// The route's <c>rksv.*.create</c> policy already decided the receipt kind; this adds the per-register rules
    /// (tenant reachability, and assignment for operational actors). Blocks are audited like any other refusal.
    /// </summary>
    private async Task<ActionResult?> RejectUnauthorizedRegisterAsync(
        Guid cashRegisterId,
        string receiptKind,
        string userId,
        CancellationToken cancellationToken)
    {
        var permission = await _permissions
            .CanCreateSonderbelegAsync(cashRegisterId, User, cancellationToken)
            .ConfigureAwait(false);
        if (permission.IsAllowed)
            return null;

        await AuditSpecialBlockedAsync(userId, cashRegisterId, receiptKind, permission.Code, cancellationToken);

        if (permission.Decision == CashRegisterPermissionDecision.NotFound)
            return NotFound(new { message = _messages.Get(ApiMessageKeys.RegisterNotFound), code = permission.Code });

        return StatusCode(
            StatusCodes.Status403Forbidden,
            new { message = _messages.Get(ApiMessageKeys.RegisterOperationNotPermitted), code = permission.Code });
    }

    private Task AuditSpecialSuccessAsync(string userId, Guid cashRegisterId, string receiptKind, Guid paymentId, CancellationToken ct) =>
        _posCriticalAudit.LogSpecialReceiptOutcomeAsync(userId, cashRegisterId, receiptKind, "success",
            AuditLogStatus.Success, null, paymentId, ct);

    private Task AuditSpecialBlockedAsync(string userId, Guid cashRegisterId, string receiptKind, string? errorCode, CancellationToken ct) =>
        _posCriticalAudit.LogSpecialReceiptOutcomeAsync(userId, cashRegisterId, receiptKind, "blocked",
            AuditLogStatus.ValidationError, errorCode, null, ct);

    private Task AuditSpecialFailedAsync(string userId, Guid cashRegisterId, string receiptKind, string? errorCode, CancellationToken ct) =>
        _posCriticalAudit.LogSpecialReceiptOutcomeAsync(userId, cashRegisterId, receiptKind, "failed",
            AuditLogStatus.Failed, errorCode ?? "SPECIAL_RECEIPT_FAILED", null, ct);

    private static bool IsRksvGuardConflict(string errorCode) =>
        errorCode is RksvGuardErrorCodes.DuplicateStartbeleg
            or RksvGuardErrorCodes.DuplicateMonatsbeleg
            or RksvGuardErrorCodes.DuplicateJahresbeleg
            or RksvGuardErrorCodes.DuplicateSchlussbeleg
            or RksvGuardErrorCodes.RegisterAlreadyDecommissioned;

    /// <summary>
    /// Maps Fiskaly/TSE failures to a structured body so FA/POS can show <c>code</c>, <c>message</c>, and <c>details</c>.
    /// <see cref="FiskalyApiException"/> extends <see cref="InvalidOperationException"/> — catch it first.
    /// </summary>
    private async Task<ActionResult> MapFiscalFailureAsync(
        Exception ex,
        string userId,
        Guid cashRegisterId,
        string receiptKind,
        CancellationToken cancellationToken)
    {
        if (ex is FiskalyApiException fiskaly)
        {
            var err = FiskalyReceiptErrorMapper.FromException(fiskaly);
            await AuditSpecialFailedAsync(userId, cashRegisterId, receiptKind, err.Code, cancellationToken);
            _logger.LogWarning(fiskaly, "{Kind} Fiskaly API error", receiptKind);
            return BadRequest(new
            {
                success = false,
                message = err.Message,
                code = err.Code,
                details = err.Details,
                error = err
            });
        }

        if (ex is TseUnavailableException tse)
        {
            var err = FiskalyReceiptErrorMapper.FromTseUnavailable(tse);
            await AuditSpecialFailedAsync(userId, cashRegisterId, receiptKind, err.Code, cancellationToken);
            _logger.LogWarning(tse, "{Kind} TSE unavailable", receiptKind);
            return BadRequest(new
            {
                success = false,
                message = err.Message,
                code = err.Code,
                details = err.Details,
                error = err
            });
        }

        throw new InvalidOperationException("Expected FiskalyApiException or TseUnavailableException.", ex);
    }

    /// <summary>Creates a Monats-Nullbeleg (zero TSE receipt in normal Beleg sequence) for year and optional month (defaults to current Vienna month).</summary>
    [HttpPost("nullbeleg")]
    [PosPinOverride(AppPermissions.RksvNullbelegCreate)]
    [ProducesResponseType(typeof(CreateNullbelegResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateNullbelegResponse>> CreateNullbeleg(
        [FromBody] CreateNullbelegRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        if (await RejectUnauthorizedRegisterAsync(request.CashRegisterId, "nullbeleg", userId, cancellationToken) is { } denied)
            return denied;

        try
        {
            var result = await _specialReceipts.CreateNullbelegAsync(request, userId, cancellationToken);
            await AuditSpecialSuccessAsync(userId, request.CashRegisterId, "nullbeleg", result.PaymentId, cancellationToken);
            return Ok(result);
        }
        catch (RksvOperationGuardException ex)
        {
            await AuditSpecialBlockedAsync(userId, request.CashRegisterId, "nullbeleg", ex.ErrorCode, cancellationToken);
            if (IsRksvGuardConflict(ex.ErrorCode))
                return Conflict(new { message = ex.Message, code = ex.ErrorCode });
            _logger.LogWarning(ex, "Nullbeleg rejected");
            return BadRequest(new { message = ex.Message, code = ex.ErrorCode });
        }
        catch (Exception ex) when (ex is FiskalyApiException or TseUnavailableException)
        {
            return await MapFiscalFailureAsync(ex, userId, request.CashRegisterId, "nullbeleg", cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                await AuditSpecialBlockedAsync(userId, request.CashRegisterId, "nullbeleg", "DUPLICATE_RECEIPT", cancellationToken);
                return Conflict(new { message = ex.Message });
            }
            await AuditSpecialFailedAsync(userId, request.CashRegisterId, "nullbeleg", null, cancellationToken);
            _logger.LogWarning(ex, "Nullbeleg rejected");
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Creates RKSV Startbeleg (first zero TSE receipt for the register).</summary>
    [HttpPost("startbeleg")]
    [PosPinOverride(AppPermissions.RksvStartbelegCreate)]
    [ProducesResponseType(typeof(CreateStartbelegResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateStartbelegResponse>> CreateStartbeleg(
        [FromBody] CreateStartbelegRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        if (await RejectUnauthorizedRegisterAsync(request.CashRegisterId, "startbeleg", userId, cancellationToken) is { } denied)
            return denied;

        try
        {
            var result = await _specialReceipts.CreateStartbelegAsync(request, userId, cancellationToken);
            await AuditSpecialSuccessAsync(userId, request.CashRegisterId, "startbeleg", result.PaymentId, cancellationToken);
            return Ok(result);
        }
        catch (RksvOperationGuardException ex)
        {
            await AuditSpecialBlockedAsync(userId, request.CashRegisterId, "startbeleg", ex.ErrorCode, cancellationToken);
            if (IsRksvGuardConflict(ex.ErrorCode))
                return Conflict(new { message = ex.Message, code = ex.ErrorCode });
            _logger.LogWarning(ex, "Startbeleg rejected");
            return BadRequest(new { message = ex.Message, code = ex.ErrorCode });
        }
        catch (Exception ex) when (ex is FiskalyApiException or TseUnavailableException)
        {
            return await MapFiscalFailureAsync(ex, userId, request.CashRegisterId, "startbeleg", cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                await AuditSpecialBlockedAsync(userId, request.CashRegisterId, "startbeleg", "DUPLICATE_RECEIPT", cancellationToken);
                return Conflict(new { message = ex.Message });
            }
            await AuditSpecialFailedAsync(userId, request.CashRegisterId, "startbeleg", null, cancellationToken);
            _logger.LogWarning(ex, "Startbeleg rejected");
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Creates RKSV Monatsbeleg (monthly zero TSE receipt for a Vienna calendar month).</summary>
    /// <param name="force">Admin override: allow creation for a past Vienna calendar month.</param>
    /// <param name="request">Request payload.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    [HttpPost("monatsbeleg")]
    [PosPinOverride(AppPermissions.RksvMonatsbelegCreate)]
    [ProducesResponseType(typeof(CreateMonatsbelegResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(MonatsbelegWarningResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateMonatsbelegResponse>> CreateMonatsbeleg(
        [FromBody] CreateMonatsbelegRequest request,
        [FromQuery] bool force = false,
        CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        if (await RejectUnauthorizedRegisterAsync(request.CashRegisterId, "monatsbeleg", userId, cancellationToken) is { } denied)
            return denied;

        var monthDiff = MonatsbelegPastMonthPolicy.ComputeMonthDiff(request.Year, request.Month);
        var isPastMonth = monthDiff > 0;

        if (monthDiff <= 0)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid Monatsbeleg period",
                Detail =
                    "Monatsbeleg can only be created for completed (past) Vienna calendar months. The current unfinished month is not allowed.",
                Status = StatusCodes.Status400BadRequest,
            });
        }

        if (isPastMonth && !force)
        {
            await AuditSpecialBlockedAsync(
                userId,
                request.CashRegisterId,
                "monatsbeleg",
                RksvGuardErrorCodes.MonatsbelegPastMonthRequiresForce,
                cancellationToken);
            return BadRequest(new MonatsbelegWarningResponse
            {
                RequiresForce = true,
                WarningMessage = MonatsbelegPastMonthPolicy.BuildWarningMessage(monthDiff),
                Severity = MonatsbelegPastMonthPolicy.ResolveSeverity(monthDiff),
                CanForce = true,
                MonthDiff = monthDiff,
            });
        }

        try
        {
            var result = await _specialReceipts.CreateMonatsbelegAsync(request, userId, force, cancellationToken);
            await AuditSpecialSuccessAsync(userId, request.CashRegisterId, "monatsbeleg", result.PaymentId, cancellationToken);
            if (isPastMonth)
            {
                var daysLate = MonatsbelegPastMonthPolicy.ComputeDaysLate(request.Year, request.Month);
                var isLateCreated = RksvSpecialReceiptLateCreation.IsMonatsbelegLateCreated(request.Year, request.Month);
                var intendedPeriodDate = RksvSpecialReceiptLateCreation.MonatsbelegIntendedPeriodEndDate(request.Year, request.Month);
                _logger.LogWarning(
                    "Monatsbeleg for past month {Year}-{Month} created with force=true. User: {UserId}, MonthDiff: {MonthDiff}, DaysLate: {DaysLate}",
                    request.Year,
                    request.Month,
                    userId,
                    monthDiff,
                    daysLate);
                await _auditLogService.LogSystemOperationAsync(
                    "MonatsbelegLateCreated",
                    AuditLogEntityTypes.POS_CRITICAL,
                    userId,
                    User.GetActorRole() ?? "Unknown",
                    description: $"Monatsbeleg für {request.Year}-{request.Month:00} nachträglich erstellt"
                        + (daysLate > 0 ? $" — verspätet ({daysLate} Tage nach Frist)" : " — innerhalb der Nachfrist"),
                    requestData: new
                    {
                        request.CashRegisterId,
                        request.Year,
                        request.Month,
                        MonthDiff = monthDiff,
                        DaysLate = daysLate,
                        IsLateCreated = isLateCreated,
                        IntendedPeriodDate = intendedPeriodDate,
                        Force = force,
                    },
                    responseData: new { result.PaymentId, result.ReceiptNumber },
                    entityId: result.PaymentId).ConfigureAwait(false);
            }

            if (result.Reissued)
            {
                await _auditLogService.LogSystemOperationAsync(
                    "MonatsbelegReissued",
                    AuditLogEntityTypes.POS_CRITICAL,
                    userId,
                    User.GetActorRole() ?? "Unknown",
                    description:
                        $"Monatsbeleg for {request.Year}-{request.Month:00} re-issued. Previous signed receipt {result.SupersededPaymentId} was kept; new receipt {result.ReceiptNumber} was signed.",
                    requestData: new
                    {
                        request.CashRegisterId,
                        request.Year,
                        request.Month,
                        Force = true,
                        result.SupersededPaymentId,
                    },
                    responseData: new
                    {
                        result.PaymentId,
                        result.ReceiptNumber,
                        result.Reissued,
                    },
                    entityId: result.PaymentId,
                    actionType: AuditEventType.MonatsbelegReissued,
                    tenantId: _tenantAccessor.TenantId).ConfigureAwait(false);

                if (_tenantAccessor.TenantId is Guid tenantId)
                {
                    await _activityEvents.TryPublishAsync(
                        tenantId,
                        ActivityEventType.MonatsbelegReissued,
                        new
                        {
                            request.CashRegisterId,
                            request.Year,
                            request.Month,
                            Force = true,
                            result.SupersededPaymentId,
                            NewPaymentId = result.PaymentId,
                            result.ReceiptNumber,
                        },
                        userId,
                        $"monatsbeleg-reissued:{result.PaymentId}",
                        cancellationToken).ConfigureAwait(false);
                }
            }

            return Ok(result);
        }
        catch (RksvOperationGuardException ex)
        {
            await AuditSpecialBlockedAsync(userId, request.CashRegisterId, "monatsbeleg", ex.ErrorCode, cancellationToken);
            if (IsRksvGuardConflict(ex.ErrorCode))
                return Conflict(new { message = ex.Message, code = ex.ErrorCode });
            _logger.LogWarning(ex, "Monatsbeleg rejected");
            return BadRequest(new { message = ex.Message, code = ex.ErrorCode });
        }
        catch (Exception ex) when (ex is FiskalyApiException or TseUnavailableException)
        {
            return await MapFiscalFailureAsync(ex, userId, request.CashRegisterId, "monatsbeleg", cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                await AuditSpecialBlockedAsync(userId, request.CashRegisterId, "monatsbeleg", "DUPLICATE_RECEIPT", cancellationToken);
                return Conflict(new { message = ex.Message });
            }
            await AuditSpecialFailedAsync(userId, request.CashRegisterId, "monatsbeleg", null, cancellationToken);
            _logger.LogWarning(ex, "Monatsbeleg rejected");
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Creates RKSV Jahresbeleg (annual zero TSE receipt for a Vienna calendar year).</summary>
    [HttpPost("jahresbeleg")]
    [PosPinOverride(AppPermissions.RksvJahresbelegCreate)]
    [ProducesResponseType(typeof(CreateJahresbelegResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateJahresbelegResponse>> CreateJahresbeleg(
        [FromBody] CreateJahresbelegRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        if (await RejectUnauthorizedRegisterAsync(request.CashRegisterId, "jahresbeleg", userId, cancellationToken) is { } denied)
            return denied;

        try
        {
            var result = await _specialReceipts.CreateJahresbelegAsync(request, userId, cancellationToken);
            await AuditSpecialSuccessAsync(userId, request.CashRegisterId, "jahresbeleg", result.PaymentId, cancellationToken);
            if (result.IsLateCreated)
            {
                await _auditLogService.LogSystemOperationAsync(
                    "JahresbelegLateCreated",
                    AuditLogEntityTypes.POS_CRITICAL,
                    userId,
                    User.GetActorRole() ?? "Unknown",
                    description: $"Jahresbeleg für {request.Year} nachträglich erstellt"
                        + (result.DaysLate > 0 ? $" — verspätet ({result.DaysLate} Tage nach Frist)" : ""),
                    requestData: new
                    {
                        request.CashRegisterId,
                        request.Year,
                        result.DaysLate,
                        result.IsLateCreated,
                        result.IntendedPeriodDate,
                    },
                    responseData: new { result.PaymentId, result.ReceiptNumber },
                    entityId: result.PaymentId).ConfigureAwait(false);
            }

            return Ok(result);
        }
        catch (RksvOperationGuardException ex)
        {
            await AuditSpecialBlockedAsync(userId, request.CashRegisterId, "jahresbeleg", ex.ErrorCode, cancellationToken);
            if (IsRksvGuardConflict(ex.ErrorCode))
                return Conflict(new { message = ex.Message, code = ex.ErrorCode });
            _logger.LogWarning(ex, "Jahresbeleg rejected");
            return BadRequest(new { message = ex.Message, code = ex.ErrorCode });
        }
        catch (Exception ex) when (ex is FiskalyApiException or TseUnavailableException)
        {
            return await MapFiscalFailureAsync(ex, userId, request.CashRegisterId, "jahresbeleg", cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                await AuditSpecialBlockedAsync(userId, request.CashRegisterId, "jahresbeleg", "DUPLICATE_RECEIPT", cancellationToken);
                return Conflict(new { message = ex.Message });
            }
            await AuditSpecialFailedAsync(userId, request.CashRegisterId, "jahresbeleg", null, cancellationToken);
            _logger.LogWarning(ex, "Jahresbeleg rejected");
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>Creates RKSV Schlussbeleg (Endbeleg) and permanently decommissions the cash register.</summary>
    [HttpPost("schlussbeleg")]
    [HasPermission(AppPermissions.RksvSchlussbelegCreate)]
    [ProducesResponseType(typeof(CreateSchlussbelegResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateSchlussbelegResponse>> CreateSchlussbeleg(
        [FromBody] CreateSchlussbelegRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var userId = User.GetActorUserId();
        if (string.IsNullOrEmpty(userId))
            return Unauthorized();

        if (await RejectUnauthorizedRegisterAsync(request.CashRegisterId, "schlussbeleg", userId, cancellationToken) is { } denied)
            return denied;

        try
        {
            var result = await _specialReceipts.CreateSchlussbelegAsync(request, userId, cancellationToken);
            await AuditSpecialSuccessAsync(userId, request.CashRegisterId, "schlussbeleg", result.PaymentId, cancellationToken);
            return Ok(result);
        }
        catch (RksvOperationGuardException ex)
        {
            await AuditSpecialBlockedAsync(userId, request.CashRegisterId, "schlussbeleg", ex.ErrorCode, cancellationToken);
            if (IsRksvGuardConflict(ex.ErrorCode))
                return Conflict(new { message = ex.Message, code = ex.ErrorCode });
            _logger.LogWarning(ex, "Schlussbeleg rejected");
            return BadRequest(new { message = ex.Message, code = ex.ErrorCode });
        }
        catch (Exception ex) when (ex is FiskalyApiException or TseUnavailableException)
        {
            return await MapFiscalFailureAsync(ex, userId, request.CashRegisterId, "schlussbeleg", cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            // Duplicate Schlussbeleg row, or register already decommissioned — deterministic conflicts (prefer 409).
            if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase)
                || ex.Message.Contains("already permanently decommissioned", StringComparison.OrdinalIgnoreCase))
            {
                await AuditSpecialBlockedAsync(userId, request.CashRegisterId, "schlussbeleg", "DUPLICATE_OR_DECOMMISSIONED", cancellationToken);
                return Conflict(new { message = ex.Message });
            }
            await AuditSpecialFailedAsync(userId, request.CashRegisterId, "schlussbeleg", null, cancellationToken);
            _logger.LogWarning(ex, "Schlussbeleg rejected");
            return BadRequest(new { message = ex.Message });
        }
    }
}
