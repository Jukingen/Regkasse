using KasseAPI_Final.Authorization;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.VerticalProfiles;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.AdminTenants;

/// <summary>
/// Super Admin POS-ready setup for one mandant. Binds the route tenant onto
/// <see cref="ICurrentTenantAccessor"/> so existing ambient-tenant services can run
/// without impersonation. Does not change RKSV signing.
/// </summary>
public sealed class TenantOnboardingSetupService : ITenantOnboardingSetupService
{
    private readonly AppDbContext _db;
    private readonly IAdminTenantService _tenants;
    private readonly ITenantUserService _users;
    private readonly ICurrentTenantAccessor _tenantAccessor;
    private readonly IVerticalProfileService _profiles;
    private readonly IAuditLogService _auditLog;
    private readonly ILogger<TenantOnboardingSetupService> _logger;

    public TenantOnboardingSetupService(
        AppDbContext db,
        IAdminTenantService tenants,
        ITenantUserService users,
        ICurrentTenantAccessor tenantAccessor,
        IVerticalProfileService profiles,
        IAuditLogService auditLog,
        ILogger<TenantOnboardingSetupService> logger)
    {
        _db = db;
        _tenants = tenants;
        _users = users;
        _tenantAccessor = tenantAccessor;
        _profiles = profiles;
        _auditLog = auditLog;
        _logger = logger;
    }

    public async Task BindTenantAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var tenant = await _tenants.GetByIdAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return;

        _tenantAccessor.TenantId = tenantId;
        _tenantAccessor.TenantSlug = tenant.Slug;
    }

    public async Task<bool> RegisterBelongsToTenantAsync(
        Guid tenantId,
        Guid registerId,
        CancellationToken cancellationToken = default)
    {
        return await _db.CashRegisters
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(r => r.Id == registerId && r.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<(TenantOnboardingSetupStatusDto? Status, TenantOnboardingSetupError? Error)> GetStatusAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var tenant = await _tenants.GetByIdAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return (null, NotFound());

        var settings = await LoadSettingsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var register = await _db.CashRegisters
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.IsActive)
            .OrderByDescending(r => r.IsDefaultForTenant)
            .ThenBy(r => r.RegisterNumber)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var users = await _users.ListAsync(tenantId, 1, 100, cancellationToken).ConfigureAwait(false);
        var cashiers = (users?.Items ?? [])
            .Where(u => string.Equals(u.Role, Roles.Cashier, StringComparison.OrdinalIgnoreCase))
            .Select(u => new TenantOnboardingCashierDto(u.UserId, u.Email, u.UserName))
            .ToList();

        var country = settings?.Country ?? tenant.Country ?? "AT";
        var companyComplete = settings is not null
            && !string.IsNullOrWhiteSpace(settings.CompanyName)
            && !string.IsNullOrWhiteSpace(settings.CompanyAddress)
            && !string.IsNullOrWhiteSpace(settings.CompanyTaxNumber);

        return (new TenantOnboardingSetupStatusDto(
            tenant.Id,
            tenant.Name,
            tenant.Slug,
            country,
            settings?.VerticalProfileId,
            companyComplete,
            settings?.CompanyName ?? string.Empty,
            settings?.CompanyAddress ?? string.Empty,
            settings?.CompanyTaxNumber ?? string.Empty,
            settings?.CompanyVatNumber,
            settings?.ThankYouMessage,
            register?.Id,
            register?.RegisterNumber,
            register?.Status.ToString(),
            register?.AssignedUserId,
            register?.StartbelegCreatedAt,
            string.Equals(country, "AT", StringComparison.OrdinalIgnoreCase),
            cashiers), null);
    }

    public async Task<(TenantOnboardingCompanySettingsDto? Settings, TenantOnboardingSetupError? Error)> GetCompanySettingsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        if (await _tenants.GetByIdAsync(tenantId, cancellationToken).ConfigureAwait(false) is null)
            return (null, NotFound());

        var settings = await LoadSettingsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return (MapCompany(settings, tenantId), null);
    }

    public async Task<(TenantOnboardingCompanySettingsDto? Settings, TenantOnboardingSetupError? Error)> UpdateCompanySettingsAsync(
        Guid tenantId,
        UpdateTenantOnboardingCompanySettingsRequest request,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default)
    {
        if (await _tenants.GetByIdAsync(tenantId, cancellationToken).ConfigureAwait(false) is null)
            return (null, NotFound());

        var settings = await LoadSettingsTrackedAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var created = false;
        if (settings is null)
        {
            settings = CreateShell(tenantId);
            _db.CompanySettings.Add(settings);
            created = true;
        }

        var oldSnapshot = created
            ? null
            : new { settings.CompanyName, settings.CompanyAddress, settings.CompanyTaxNumber };

        settings.CompanyName = request.CompanyName.Trim();
        settings.CompanyAddress = request.CompanyAddress.Trim();
        settings.CompanyTaxNumber = request.CompanyTaxNumber.Trim();
        settings.CompanyVatNumber = string.IsNullOrWhiteSpace(request.CompanyVatNumber)
            ? settings.CompanyVatNumber
            : request.CompanyVatNumber.Trim();
        if (request.CompanyPhone != null)
            settings.CompanyPhone = request.CompanyPhone.Trim();
        if (request.CompanyEmail != null)
            settings.CompanyEmail = request.CompanyEmail.Trim();
        if (request.ThankYouMessage != null)
            settings.ThankYouMessage = ReceiptThankYouMessage.NormalizeStored(request.ThankYouMessage);
        if (request.FinanzOnlineUsername != null)
            settings.FinanzOnlineUsername = request.FinanzOnlineUsername.Trim();
        if (!string.IsNullOrWhiteSpace(request.FinanzOnlinePassword))
            settings.FinanzOnlinePassword = request.FinanzOnlinePassword;
        settings.UpdatedAt = DateTime.UtcNow;
        settings.UpdatedBy = actorUserId;

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await _auditLog.LogEntityChangeAsync(
                    AuditLogActions.COMPANY_SETTINGS_UPDATE,
                    AuditLogEntityTypes.COMPANY_SETTINGS,
                    settings.Id,
                    actorUserId,
                    actorRole,
                    oldValues: oldSnapshot,
                    newValues: new { settings.CompanyName, settings.CompanyAddress, settings.CompanyTaxNumber },
                    description: "Company settings updated during tenant onboarding.")
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Onboarding company settings saved but audit failed for tenant {TenantId}", tenantId);
        }

        return (MapCompany(settings, tenantId), null);
    }

    public async Task<(ReceiptSettingsDto? Settings, TenantOnboardingSetupError? Error)> GetReceiptSettingsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        if (await _tenants.GetByIdAsync(tenantId, cancellationToken).ConfigureAwait(false) is null)
            return (null, NotFound());

        var settings = await LoadSettingsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return (MapReceipt(settings), null);
    }

    public async Task<(ReceiptSettingsDto? Settings, TenantOnboardingSetupError? Error)> UpdateReceiptSettingsAsync(
        Guid tenantId,
        UpdateReceiptSettingsRequest request,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default)
    {
        if (await _tenants.GetByIdAsync(tenantId, cancellationToken).ConfigureAwait(false) is null)
            return (null, NotFound());

        var settings = await LoadSettingsTrackedAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (settings is null)
        {
            settings = CreateShell(tenantId);
            _db.CompanySettings.Add(settings);
        }

        var oldMessage = settings.ThankYouMessage;
        settings.ThankYouMessage = ReceiptThankYouMessage.NormalizeStored(request.ThankYouMessage);
        settings.UpdatedAt = DateTime.UtcNow;
        settings.UpdatedBy = actorUserId;
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await _auditLog.LogEntityChangeAsync(
                    AuditLogActions.COMPANY_SETTINGS_UPDATE,
                    AuditLogEntityTypes.COMPANY_SETTINGS,
                    settings.Id,
                    actorUserId,
                    actorRole,
                    oldValues: new { ThankYouMessage = oldMessage },
                    newValues: new { settings.ThankYouMessage },
                    description: "Receipt thank-you message updated during tenant onboarding.")
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Onboarding receipt settings saved but audit failed for tenant {TenantId}", tenantId);
        }

        return (MapReceipt(settings), null);
    }

    public async Task<(PosUiConfigDto? Config, TenantOnboardingSetupError? Error)> GetPosUiAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        if (await _tenants.GetByIdAsync(tenantId, cancellationToken).ConfigureAwait(false) is null)
            return (null, NotFound());

        await BindTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var profile = await _profiles.GetForCurrentTenantAsync(cancellationToken).ConfigureAwait(false);
        return profile is null
            ? (null, new TenantOnboardingSetupError(StatusCodes.Status404NotFound, "Vertical profile was not found."))
            : (PosUiConfigMapper.FromEffective(profile), null);
    }

    private Task<CompanySettings?> LoadSettingsAsync(Guid tenantId, CancellationToken cancellationToken) =>
        _db.CompanySettings
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);

    private Task<CompanySettings?> LoadSettingsTrackedAsync(Guid tenantId, CancellationToken cancellationToken) =>
        _db.CompanySettings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);

    private static TenantOnboardingCompanySettingsDto MapCompany(CompanySettings? settings, Guid tenantId) => new()
    {
        CompanyName = settings?.CompanyName ?? string.Empty,
        CompanyAddress = settings?.CompanyAddress ?? string.Empty,
        CompanyTaxNumber = settings?.CompanyTaxNumber ?? string.Empty,
        CompanyVatNumber = settings?.CompanyVatNumber,
        CompanyPhone = settings?.CompanyPhone,
        CompanyEmail = settings?.CompanyEmail,
        ThankYouMessage = settings?.ThankYouMessage,
        Country = settings?.Country ?? "AT",
        Currency = settings?.Currency ?? "EUR",
        Language = settings?.Language ?? "de-DE",
        TimeZone = settings?.TimeZone ?? "Europe/Vienna",
        FinanzOnlineUsername = settings?.FinanzOnlineUsername,
        FinanzOnlineConfigured = !string.IsNullOrWhiteSpace(settings?.FinanzOnlineUsername),
    };

    private static ReceiptSettingsDto MapReceipt(CompanySettings? settings) => new()
    {
        ThankYouMessage = ReceiptThankYouMessage.NormalizeStored(settings?.ThankYouMessage),
        EffectiveThankYouMessage = ReceiptThankYouMessage.Resolve(settings),
        DefaultThankYouMessage = ReceiptThankYouMessage.Default,
        CompanyDescription = ReceiptThankYouMessage.NormalizeStored(settings?.CompanyDescription),
    };

    private static CompanySettings CreateShell(Guid tenantId) => new()
    {
        TenantId = tenantId,
        CompanyName = string.Empty,
        CompanyAddress = string.Empty,
        CompanyTaxNumber = string.Empty,
        BusinessHours = new Dictionary<string, string>(),
        WorkingHours = WorkingHoursSettings.CreateDefault(),
        AutoTagesabschluss = AutoTagesabschlussSettings.CreateDefault(),
        Currency = "EUR",
        Country = "AT",
        Language = "de-DE",
        TimeZone = "Europe/Vienna",
        DateFormat = "dd.MM.yyyy",
        TimeFormat = "HH:mm:ss",
        DecimalPlaces = 2,
        TaxCalculationMethod = "Standard",
        InvoiceNumbering = "Sequential",
        ReceiptNumbering = "Sequential",
        DefaultPaymentMethod = "Cash",
        IsActive = true,
        CreatedAt = DateTime.UtcNow,
    };

    private static TenantOnboardingSetupError NotFound() =>
        new(StatusCodes.Status404NotFound, "Tenant not found.");
}
