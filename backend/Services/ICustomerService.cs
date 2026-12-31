using KasseAPI_Final.Models;

namespace KasseAPI_Final.Services;

public interface ICustomerService
{
    Task<Customer?> GetCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// When <see cref="Customer.CustomerNumber"/> is empty, assigns the next tenant-scoped
    /// <c>K-######</c> value. Existing numbers are left unchanged.
    /// </summary>
    Task AssignCustomerNumberIfEmptyAsync(
        Customer customer,
        Guid tenantId,
        CancellationToken cancellationToken = default);

    bool IsSystemCustomer(Customer customer);

    /// <summary>Returns false when the customer is a protected system account (e.g. walk-in guest).</summary>
    Task<bool> CanDeleteCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>Returns false when the customer is a protected system account (e.g. walk-in guest).</summary>
    Task<bool> CanModifyCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Soft-deletes the customer and anonymizes PII. Payment rows and fiscal amounts are left unchanged.
    /// Returns false when the customer is missing or already inactive.
    /// </summary>
    Task<bool> AnonymizeAndDeactivateAsync(Guid customerId, CancellationToken cancellationToken = default);
}
