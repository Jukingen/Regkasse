using System.Globalization;
using KasseAPI_Final.Constants;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services;

public sealed class CustomerService : ICustomerService
{
    private const string GeneratedNumberPrefix = "K-";
    private readonly AppDbContext _context;

    public CustomerService(AppDbContext context)
    {
        _context = context;
    }

    public Task<Customer?> GetCustomerAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        _context.Customers.FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);

    public async Task AssignCustomerNumberIfEmptyAsync(
        Customer customer,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customer);

        if (!string.IsNullOrWhiteSpace(customer.CustomerNumber))
        {
            customer.CustomerNumber = customer.CustomerNumber.Trim();
            return;
        }

        if (tenantId == Guid.Empty)
            throw new InvalidOperationException("Tenant id is required to assign a customer number.");

        customer.CustomerNumber = await AllocateNextCustomerNumberAsync(tenantId, cancellationToken)
            .ConfigureAwait(false);

        var taken = await CustomerNumberTakenAsync(tenantId, customer.CustomerNumber, cancellationToken)
            .ConfigureAwait(false);
        if (!taken)
            return;

        // Unique index collision: recompute once from the latest tenant numbers.
        customer.CustomerNumber = await AllocateNextCustomerNumberAsync(tenantId, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<string> AllocateNextCustomerNumberAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var numbers = await _context.Customers
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.CustomerNumber != "")
            .Select(c => c.CustomerNumber)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var max = 0;
        foreach (var number in numbers)
        {
            if (TryParseGeneratedSequence(number, out var sequence) && sequence > max)
                max = sequence;
        }

        return $"{GeneratedNumberPrefix}{(max + 1).ToString("D6", CultureInfo.InvariantCulture)}";
    }

    private Task<bool> CustomerNumberTakenAsync(
        Guid tenantId,
        string customerNumber,
        CancellationToken cancellationToken) =>
        _context.Customers.AnyAsync(
            c => c.TenantId == tenantId && c.CustomerNumber == customerNumber,
            cancellationToken);

    /// <summary>Parses only generated <c>K-######</c> values; seed prefixes such as D-*, DEMO-CUST-*, and GUEST-000 are ignored.</summary>
    internal static bool TryParseGeneratedSequence(string? customerNumber, out int sequence)
    {
        sequence = 0;
        if (string.IsNullOrWhiteSpace(customerNumber))
            return false;

        var trimmed = customerNumber.Trim();
        if (!trimmed.StartsWith(GeneratedNumberPrefix, StringComparison.Ordinal))
            return false;

        var suffix = trimmed[GeneratedNumberPrefix.Length..];
        if (suffix.Length == 0)
            return false;

        return int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out sequence)
            && sequence > 0;
    }

    public bool IsSystemCustomer(Customer customer) =>
        customer.IsSystem || customer.Id == WalkInCustomerConstants.GuestCustomerId;

    public async Task<bool> CanDeleteCustomerAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await GetCustomerAsync(customerId, cancellationToken);
        if (customer == null)
            return false;
        if (IsSystemCustomer(customer))
            return false;
        return true;
    }

    public async Task<bool> CanModifyCustomerAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await GetCustomerAsync(customerId, cancellationToken);
        if (customer == null)
            return false;
        if (IsSystemCustomer(customer))
            return false;
        return true;
    }

    public async Task<bool> AnonymizeAndDeactivateAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var customer = await GetCustomerAsync(customerId, cancellationToken).ConfigureAwait(false);
        if (customer == null || !customer.IsActive)
            return false;

        CustomerPiiAnonymizer.Anonymize(customer);
        customer.IsActive = false;
        customer.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
