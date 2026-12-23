using KasseAPI_Final.DTOs;
using KasseAPI_Final.Services.VerticalProfiles;

namespace KasseAPI_Final.Services.AdminTenants;

public interface ITenantOnboardingSetupService
{
    Task<(TenantOnboardingSetupStatusDto? Status, TenantOnboardingSetupError? Error)> GetStatusAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<(TenantOnboardingCompanySettingsDto? Settings, TenantOnboardingSetupError? Error)> GetCompanySettingsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<(TenantOnboardingCompanySettingsDto? Settings, TenantOnboardingSetupError? Error)> UpdateCompanySettingsAsync(
        Guid tenantId,
        UpdateTenantOnboardingCompanySettingsRequest request,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default);

    Task<(ReceiptSettingsDto? Settings, TenantOnboardingSetupError? Error)> GetReceiptSettingsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<(ReceiptSettingsDto? Settings, TenantOnboardingSetupError? Error)> UpdateReceiptSettingsAsync(
        Guid tenantId,
        UpdateReceiptSettingsRequest request,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default);

    Task BindTenantAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task<bool> RegisterBelongsToTenantAsync(
        Guid tenantId,
        Guid registerId,
        CancellationToken cancellationToken = default);

    Task<(PosUiConfigDto? Config, TenantOnboardingSetupError? Error)> GetPosUiAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);
}
