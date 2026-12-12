using KasseAPI_Final.Models;

namespace KasseAPI_Final.DTOs;

/// <summary>
/// Safe customer list/search projection for FA.
/// <see cref="TenantName"/> / <see cref="TenantSlug"/> are populated when the Tenant navigation was loaded (Super Admin list).
/// </summary>
public sealed class CustomerListItemDto
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string? TenantName { get; set; }
    public string? TenantSlug { get; set; }
    public string Name { get; set; } = string.Empty;
    public string CustomerNumber { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public CustomerAddressData? AddressData { get; set; }
    public string TaxNumber { get; set; } = string.Empty;
    public CustomerCategory Category { get; set; }
    public int LoyaltyPoints { get; set; }
    public decimal TotalSpent { get; set; }
    public int VisitCount { get; set; }
    public DateTime? LastVisit { get; set; }
    public string Notes { get; set; } = string.Empty;
    public bool IsVip { get; set; }
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; }
    public decimal DiscountPercentage { get; set; }
    public DateTime? BirthDate { get; set; }
    public CustomerPaymentMethod PreferredPaymentMethod { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    public static CustomerListItemDto FromEntity(
        Customer c,
        string? tenantName = null,
        string? tenantSlug = null) => new()
    {
        Id = c.Id,
        TenantId = c.TenantId,
        TenantName = tenantName ?? c.Tenant?.Name,
        TenantSlug = tenantSlug ?? c.Tenant?.Slug,
        Name = c.Name,
        CustomerNumber = c.CustomerNumber,
        Email = c.Email,
        Phone = c.Phone,
        Address = c.Address,
        AddressData = c.AddressData,
        TaxNumber = c.TaxNumber,
        Category = c.Category,
        LoyaltyPoints = c.LoyaltyPoints,
        TotalSpent = c.TotalSpent,
        VisitCount = c.VisitCount,
        LastVisit = c.LastVisit,
        Notes = c.Notes,
        IsVip = c.IsVip,
        IsSystem = c.IsSystem,
        IsActive = c.IsActive,
        DiscountPercentage = c.DiscountPercentage,
        BirthDate = c.BirthDate,
        PreferredPaymentMethod = c.PreferredPaymentMethod,
        CreatedAt = c.CreatedAt,
        UpdatedAt = c.UpdatedAt,
    };
}
