using System.ComponentModel.DataAnnotations;
using KasseAPI_Final.Models;

namespace KasseAPI_Final.Services.AdminTenants;

public sealed record TenantOnboardingSetupStatusDto(
    Guid TenantId,
    string Name,
    string Slug,
    string Country,
    string? VerticalProfileId,
    bool CompanyComplete,
    string CompanyName,
    string CompanyAddress,
    string CompanyTaxNumber,
    string? CompanyVatNumber,
    string? ThankYouMessage,
    Guid? CashRegisterId,
    string? CashRegisterNumber,
    string? RegisterStatus,
    string? AssignedUserId,
    DateTime? StartbelegCreatedAt,
    bool RksvRequired,
    IReadOnlyList<TenantOnboardingCashierDto> Cashiers);

public sealed record TenantOnboardingCashierDto(
    string UserId,
    string Email,
    string UserName);

public sealed class TenantOnboardingCompanySettingsDto
{
    public string CompanyName { get; set; } = string.Empty;
    public string CompanyAddress { get; set; } = string.Empty;
    public string CompanyTaxNumber { get; set; } = string.Empty;
    public string? CompanyVatNumber { get; set; }
    public string? CompanyPhone { get; set; }
    public string? CompanyEmail { get; set; }
    public string? ThankYouMessage { get; set; }
    public string Country { get; set; } = "AT";
    public string Currency { get; set; } = "EUR";
    public string Language { get; set; } = "de-DE";
    public string TimeZone { get; set; } = "Europe/Vienna";
    public string? FinanzOnlineUsername { get; set; }
    public bool FinanzOnlineConfigured { get; set; }
}

public sealed class UpdateTenantOnboardingCompanySettingsRequest
{
    [Required]
    [MaxLength(100)]
    public string CompanyName { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string CompanyAddress { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    public string CompanyTaxNumber { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? CompanyVatNumber { get; set; }

    [MaxLength(20)]
    public string? CompanyPhone { get; set; }

    [EmailAddress]
    [MaxLength(100)]
    public string? CompanyEmail { get; set; }

    [MaxLength(ReceiptThankYouMessage.MaxLength)]
    public string? ThankYouMessage { get; set; }

    [MaxLength(100)]
    public string? FinanzOnlineUsername { get; set; }

    [MaxLength(100)]
    public string? FinanzOnlinePassword { get; set; }
}

public sealed class TenantOnboardingOpenRegisterRequest
{
    public decimal OpeningBalance { get; set; }
}

public sealed record TenantOnboardingSetupError(int StatusCode, string Message, string? Code = null);
