namespace KasseAPI_Final.Services.AdminTenants;

/// <summary>
/// <c>AspNetUsers.employee_number</c> is unique across the deployment, not per tenant.
/// Prefix plus tenant hex stays within the 20-character column.
/// </summary>
internal static class ProvisionedEmployeeNumbers
{
    public static string ForTenant(string prefix, Guid tenantId, string? slotKey = null)
    {
        var hex = tenantId.ToString("N");
        var slot = string.IsNullOrWhiteSpace(slotKey)
            ? string.Empty
            : new string(slotKey.Where(char.IsLetterOrDigit).Take(2).ToArray()).ToUpperInvariant();
        var value = $"{prefix}{slot}{hex}";
        return value.Length <= 20 ? value : value[..20];
    }
}
