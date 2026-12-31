using KasseAPI_Final.Models;
using KasseAPI_Final.Services.DataDeletion;

namespace KasseAPI_Final.Services;

/// <summary>
/// Redacts personal data on one customer row. Fiscal identifiers and metrics stay in place
/// so payment foreign keys and RKSV amounts remain intact.
/// </summary>
public static class CustomerPiiAnonymizer
{
    public static void Anonymize(Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);

        customer.Name = TenantPiiPurge.AnonymousName;
        customer.Email = string.Empty;
        customer.Phone = string.Empty;
        customer.Address = string.Empty;
        customer.AddressData = null;
        customer.TaxNumber = string.Empty;
        customer.Notes = string.Empty;
        customer.BirthDate = null;
        customer.PetData = null;
        customer.UpdatedAt = DateTime.UtcNow;
    }
}
