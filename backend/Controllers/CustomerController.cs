using KasseAPI_Final.Authorization;
using KasseAPI_Final.Constants;
using Roles = KasseAPI_Final.Authorization.Roles;
using KasseAPI_Final.Controllers.Base;
using KasseAPI_Final.Data;
using KasseAPI_Final.Data.Repositories;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Extensions;
using KasseAPI_Final.Services.Loyalty;
using KasseAPI_Final.Services.Operations;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Controllers
{
    /// <summary>
    /// Customer management API. Access controlled by customer.view (read) and customer.manage (write).
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [HasPermission(AppPermissions.CustomerView)]
    public class CustomerController : EntityController<Customer>
    {
        private readonly AppDbContext _context;
        private readonly IGenericRepository<Customer> _customerRepository;
        private readonly IPaymentService _paymentService;
        private readonly ICustomerService _customerService;
        private readonly ILoyaltyService _loyaltyService;
        private readonly ICustomerExportService _customerExport;
        private readonly ISettingsTenantResolver _settingsTenantResolver;
        private readonly IOperationLogService _operationLogs;
        private readonly ITenantExtensionRegistry? _extensions;

        public CustomerController(
            AppDbContext context,
            IGenericRepository<Customer> customerRepository,
            IPaymentService paymentService,
            ICustomerService customerService,
            ILoyaltyService loyaltyService,
            ICustomerExportService customerExport,
            ISettingsTenantResolver settingsTenantResolver,
            IOperationLogService operationLogs,
            ILogger<CustomerController> logger,
            ITenantExtensionRegistry? extensions = null) : base(customerRepository, logger)
        {
            _context = context;
            _customerRepository = customerRepository;
            _paymentService = paymentService;
            _customerService = customerService;
            _loyaltyService = loyaltyService;
            _customerExport = customerExport;
            _settingsTenantResolver = settingsTenantResolver;
            _operationLogs = operationLogs;
            _extensions = extensions;
        }

        private bool IsCurrentUserSuperAdmin() => HasRole(Roles.SuperAdmin);

        private async Task<IActionResult?> RunCustomerHookAsync(Guid customerId, bool isUpdate)
        {
            try
            {
                var tenantId = await _settingsTenantResolver.ResolveEffectiveTenantIdAsync();
                await TenantExtensionRunner.RunAsync(
                    _extensions,
                    tenantId,
                    TenantExtensionHooks.CustomerBeforeSave,
                    new Dictionary<string, object?>
                    {
                        ["customerId"] = customerId,
                        ["isUpdate"] = isUpdate,
                    },
                    CancellationToken.None);
                return null;
            }
            catch (ExtensionFailedException ex)
            {
                return ErrorResponse(ex.Message, 400, new { code = ExtensionFailedException.ErrorCode });
            }
        }

        private async Task<IActionResult?> RejectSystemCustomerMutationAsync(Guid customerId)
        {
            if (IsCurrentUserSuperAdmin())
                return null;

            if (!await _customerService.CanModifyCustomerAsync(customerId))
                return ErrorResponse("System customers cannot be modified or deleted", 403);

            return null;
        }

        private async Task<IActionResult?> RejectSystemCustomerDeleteAsync(Guid customerId)
        {
            if (IsCurrentUserSuperAdmin())
                return null;

            if (!await _customerService.CanDeleteCustomerAsync(customerId))
                return ErrorResponse("System customers cannot be modified or deleted", 403);

            return null;
        }

        /// <summary>
        /// Export customers as CSV or JSON. Filename: <c>customer_{tenantSlug}_{stamp}.{ext}</c>.
        /// </summary>
        [HttpGet("export")]
        [Produces("text/csv", "application/json")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> Export(
            [FromQuery] string format = "csv",
            [FromQuery] bool? isActive = null,
            CancellationToken cancellationToken = default)
        {
            var tenantId = await _settingsTenantResolver.ResolveEffectiveTenantIdAsync(cancellationToken)
                .ConfigureAwait(false);
            var tenantSlug = await _context.Tenants.AsNoTracking()
                .Where(t => t.Id == tenantId)
                .Select(t => t.Slug)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            try
            {
                var result = await _customerExport
                    .ExportAsync(
                        tenantId,
                        tenantSlug,
                        format,
                        isActive,
                        excludeSystemCustomers: !IsCurrentUserSuperAdmin(),
                        cancellationToken)
                    .ConfigureAwait(false);
                return File(result.Content, result.ContentType, result.FileName);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message, code = "CUSTOMER_EXPORT_TOO_LARGE" });
            }
        }

        /// <summary>
        /// List customers. System customers are hidden from non–Super Admin users.
        /// Super Admin may pass optional query <c>tenantId</c> to filter one mandant;
        /// tenant name/slug are loaded only for Super Admin list rows.
        /// </summary>
        [HttpGet]
        public override async Task<IActionResult> GetAll([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
        {
            try
            {
                var (validPageNumber, validPageSize) = ValidatePagination(pageNumber, pageSize);
                var isSuperAdmin = IsCurrentUserSuperAdmin();
                Guid? tenantId = null;
                if (isSuperAdmin
                    && Guid.TryParse(HttpContext.Request.Query["tenantId"], out var parsedTenantId)
                    && parsedTenantId != Guid.Empty)
                {
                    tenantId = parsedTenantId;
                }

                var query = _context.Customers.AsNoTracking().AsQueryable();

                if (isSuperAdmin)
                {
                    // Super Admin operates cross-tenant: bypass the tenant query filter for deployment-wide visibility.
                    query = query.IgnoreQueryFilters();
                    if (tenantId is Guid filterTenantId)
                        query = query.Where(c => c.TenantId == filterTenantId);
                }
                else
                {
                    query = query.Where(c => !c.IsSystem && c.Id != WalkInCustomerConstants.GuestCustomerId);
                }

                query = query.Where(c => c.IsActive);

                var totalCount = await query.CountAsync();
                var entities = await query
                    .OrderByDescending(c => c.CreatedAt)
                    .Skip((validPageNumber - 1) * validPageSize)
                    .Take(validPageSize)
                    .ToListAsync();
                var items = await MapCustomerListItemsAsync(entities, isSuperAdmin).ConfigureAwait(false);

                var response = new
                {
                    items,
                    pagination = new
                    {
                        pageNumber = validPageNumber,
                        pageSize = validPageSize,
                        totalCount,
                        totalPages = (int)Math.Ceiling((double)totalCount / validPageSize)
                    }
                };

                return SuccessResponse(response, $"Retrieved {items.Count} Customer entities");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "GetAll Customer");
            }
        }

        /// <summary>
        /// Get customer by customer number.
        /// </summary>
        [HttpGet("number/{customerNumber}")]
        public async Task<IActionResult> GetByCustomerNumber(string customerNumber)
        {
            try
            {
                var customer = await _context.Customers
                    .FirstOrDefaultAsync(c => c.CustomerNumber == customerNumber && c.IsActive);

                if (customer == null)
                {
                    return ErrorResponse($"Customer with number {customerNumber} not found", 404);
                }

                return SuccessResponse(customer, "Customer retrieved successfully");
            }
            catch (Exception ex)
            {
                return HandleException(ex, $"GetByCustomerNumber with number {customerNumber}");
            }
        }

        /// <summary>
        /// Get customer by email.
        /// </summary>
        [HttpGet("email/{email}")]
        public async Task<IActionResult> GetByEmail(string email)
        {
            try
            {
                var customer = await _context.Customers
                    .FirstOrDefaultAsync(c => c.Email == email && c.IsActive);

                if (customer == null)
                {
                    return ErrorResponse($"Customer with email {email} not found", 404);
                }

                return SuccessResponse(customer, "Customer retrieved successfully");
            }
            catch (Exception ex)
            {
                return HandleException(ex, $"GetByEmail with email {email}");
            }
        }

        /// <summary>Returns the stable walk-in guest customer id used by POS.</summary>
        [HttpGet("walk-in")]
        public IActionResult GetWalkInCustomerId()
        {
            return SuccessResponse(
                new { customerId = WalkInCustomerConstants.GuestCustomerId },
                "Walk-in customer id");
        }

        /// <summary>
        /// Get customer by tax number.
        /// </summary>
        [HttpGet("tax/{taxNumber}")]
        public async Task<IActionResult> GetByTaxNumber(string taxNumber)
        {
            try
            {
                var customer = await _context.Customers
                    .FirstOrDefaultAsync(c => c.TaxNumber == taxNumber && c.IsActive);

                if (customer == null)
                {
                    return ErrorResponse($"Customer with tax number {taxNumber} not found", 404);
                }

                return SuccessResponse(customer, "Customer retrieved successfully");
            }
            catch (Exception ex)
            {
                return HandleException(ex, $"GetByTaxNumber with tax number {taxNumber}");
            }
        }

        /// <summary>
        /// Create customer (with custom validation).
        /// </summary>
        [HttpPost]
        [HasPermission(AppPermissions.CustomerManage)]
        public override async Task<IActionResult> Create([FromBody] Customer customer)
        {
            try
            {
                var validationResult = ValidateModel();
                if (validationResult != null)
                {
                    return validationResult;
                }

                // Custom validation
                var validationErrors = await ValidateCustomerAsync(customer);
                if (validationErrors.Any())
                {
                    return ErrorResponse("Validation failed", 400, validationErrors);
                }

                customer.IsSystem = false;

                var hookError = await RunCustomerHookAsync(customer.Id, isUpdate: false);
                if (hookError is not null)
                    return hookError;

                var tenantId = customer.TenantId != Guid.Empty
                    ? customer.TenantId
                    : await _settingsTenantResolver.ResolveEffectiveTenantIdAsync().ConfigureAwait(false);
                var generatedNumber = string.IsNullOrWhiteSpace(customer.CustomerNumber);
                await _customerService
                    .AssignCustomerNumberIfEmptyAsync(customer, tenantId)
                    .ConfigureAwait(false);

                Customer createdCustomer;
                try
                {
                    createdCustomer = await _customerRepository.AddAsync(customer);
                }
                catch (DbUpdateException) when (generatedNumber)
                {
                    customer.CustomerNumber = string.Empty;
                    await _customerService
                        .AssignCustomerNumberIfEmptyAsync(customer, tenantId)
                        .ConfigureAwait(false);
                    await _context.SaveChangesAsync().ConfigureAwait(false);
                    createdCustomer = customer;
                }

                return CreatedAtAction(nameof(GetById), new { id = createdCustomer.Id },
                    SuccessResponse(createdCustomer, "Customer created successfully"));
            }
            catch (Exception ex)
            {
                return HandleException(ex, "Create Customer");
            }
        }

        /// <summary>
        /// Update customer (with custom validation).
        /// </summary>
        [HttpPut("{id}")]
        [HasPermission(AppPermissions.CustomerManage)]
        public override async Task<IActionResult> Update(Guid id, [FromBody] Customer customer)
        {
            try
            {
                var validationResult = ValidateModel();
                if (validationResult != null)
                {
                    return validationResult;
                }

                if (id != customer.Id)
                {
                    return ErrorResponse("ID mismatch between URL and request body", 400);
                }

                var existingCustomer = await _customerService.GetCustomerAsync(id);
                if (existingCustomer == null)
                    return ErrorResponse($"Customer with ID {id} not found", 404);

                var systemGuard = await RejectSystemCustomerMutationAsync(id);
                if (systemGuard != null)
                    return systemGuard;

                if (!IsCurrentUserSuperAdmin())
                    customer.IsSystem = existingCustomer.IsSystem;

                // Custom validation
                var validationErrors = await ValidateCustomerAsync(customer, id);
                if (validationErrors.Any())
                {
                    return ErrorResponse("Validation failed", 400, validationErrors);
                }

                var before = OperationSnapshots.FromCustomer(existingCustomer);
                var hookError = await RunCustomerHookAsync(customer.Id, isUpdate: true);
                if (hookError is not null)
                    return hookError;

                var updatedCustomer = await _customerRepository.UpdateAsync(customer);

                var userId = GetCurrentUserId();
                if (!string.IsNullOrEmpty(userId) && updatedCustomer != null)
                {
                    try
                    {
                        await _operationLogs.LogAsync(
                            updatedCustomer.TenantId,
                            userId,
                            OperationTypes.UpdateCustomer,
                            OperationEntityTypes.Customer,
                            id.ToString("D"),
                            before,
                            OperationSnapshots.FromCustomer(updatedCustomer));
                    }
                    catch (Exception logEx)
                    {
                        _logger.LogWarning(logEx, "Failed to write operation log for customer update {CustomerId}", id);
                    }
                }

                return SuccessResponse(updatedCustomer, "Customer updated successfully");
            }
            catch (Exception ex)
            {
                return HandleException(ex, $"Update Customer with ID {id}");
            }
        }

        /// <summary>
        /// Validates customer (name required, unique customer number/email/tax number).
        /// </summary>
        private async Task<List<string>> ValidateCustomerAsync(Customer customer, Guid? excludeId = null)
        {
            var errors = new List<string>();

            if (string.IsNullOrWhiteSpace(customer.Name))
            {
                errors.Add("Customer name is required");
            }

            // Unique customer number
            if (!string.IsNullOrEmpty(customer.CustomerNumber))
            {
                var existingCustomer = await _context.Customers
                    .FirstOrDefaultAsync(c => c.CustomerNumber == customer.CustomerNumber &&
                                            c.IsActive &&
                                            c.Id != excludeId);

                if (existingCustomer != null)
                {
                    errors.Add("This customer number is already in use");
                }
            }

            // Unique email
            if (!string.IsNullOrEmpty(customer.Email))
            {
                var existingCustomer = await _context.Customers
                    .FirstOrDefaultAsync(c => c.Email == customer.Email &&
                                            c.IsActive &&
                                            c.Id != excludeId);

                if (existingCustomer != null)
                {
                    errors.Add("This email address is already in use");
                }
            }

            // Unique tax number
            if (!string.IsNullOrEmpty(customer.TaxNumber))
            {
                var existingCustomer = await _context.Customers
                    .FirstOrDefaultAsync(c => c.TaxNumber == customer.TaxNumber &&
                                            c.IsActive &&
                                            c.Id != excludeId);

                if (existingCustomer != null)
                {
                    errors.Add("This tax number is already in use");
                }
            }

            return errors;
        }

        /// <summary>
        /// Soft-delete customer and anonymize PII. Requires customer.manage.
        /// Payment rows and fiscal amounts stay in place.
        /// </summary>
        [HttpDelete("{id}")]
        [HasPermission(AppPermissions.CustomerManage)]
        public override async Task<IActionResult> Delete(Guid id)
        {
            try
            {
                var existingCustomer = await _customerService.GetCustomerAsync(id);
                if (existingCustomer == null || !existingCustomer.IsActive)
                    return ErrorResponse($"Customer with ID {id} not found", 404);

                var systemGuard = await RejectSystemCustomerDeleteAsync(id);
                if (systemGuard != null)
                    return systemGuard;

                var before = OperationSnapshots.FromCustomer(existingCustomer);
                var deleted = await _customerService.AnonymizeAndDeactivateAsync(id);
                if (!deleted)
                    return ErrorResponse($"Customer with ID {id} not found", 404);

                var userId = GetCurrentUserId();
                if (!string.IsNullOrEmpty(userId))
                {
                    try
                    {
                        await _operationLogs.LogAsync(
                            existingCustomer.TenantId,
                            userId,
                            OperationTypes.DeleteCustomer,
                            OperationEntityTypes.Customer,
                            id.ToString("D"),
                            before,
                            OperationSnapshots.FromCustomer(existingCustomer));
                    }
                    catch (Exception logEx)
                    {
                        _logger.LogWarning(logEx, "Failed to write operation log for customer delete {CustomerId}", id);
                    }
                }

                return SuccessResponse(new { id }, "Customer deleted successfully");
            }
            catch (Exception ex)
            {
                return HandleException(ex, $"Delete Customer with ID {id}");
            }
        }

        /// <summary>
        /// Returns the count of benefit assignments that are active and within their validity window (ValidFrom/ValidTo).
        /// Assignment-level only; does not reflect payment-time applicability. Consumed by two distinct intents:
        /// admin = assignment visibility for display; POS = preview (POS may attach eligibility semantics separately).
        /// Read-only.
        /// </summary>
        [HttpGet("{id}/benefit-summary")]
        public async Task<IActionResult> GetBenefitSummary(Guid id)
        {
            try
            {
                var customerExists = await _context.Customers.AnyAsync(c => c.Id == id && c.IsActive);
                if (!customerExists)
                    return ErrorResponse("Customer not found or inactive", 404);

                var now = DateTime.UtcNow;
                var count = await _context.BenefitAssignments
                    .CountAsync(ba => ba.CustomerId == id && ba.IsActive
                        && ba.ValidFrom <= now && (ba.ValidTo == null || ba.ValidTo >= now));

                return SuccessResponse(new { assignedBenefitCount = count, activeAssignmentCount = count }, "Benefit assignment count (active, in validity window) retrieved");
            }
            catch (Exception ex)
            {
                return HandleException(ex, $"GetBenefitSummary for customer {id}");
            }
        }

        /// <summary>
        /// Eligibility preview for POS: which benefits would apply for this customer and cart, and which are blocked (reasons).
        /// Read-only; does not create payment or update BenefitDailyUsage. Distinct from GET benefit-summary (assignment count only).
        /// </summary>
        [HttpPost("{id}/benefit-eligibility-preview")]
        public async Task<IActionResult> BenefitEligibilityPreview(Guid id, [FromBody] BenefitEligibilityPreviewRequest? body)
        {
            try
            {
                if (body == null)
                    return ErrorResponse("Request body is required", 400);
                body.CustomerId = id;
                if (body.Items == null)
                    body.Items = new List<BenefitEligibilityPreviewItemRequest>();

                var result = await _paymentService.ComputeBenefitEligibilityPreviewAsync(body);
                if (result == null)
                    return ErrorResponse("Customer not found or inactive", 404);

                return SuccessResponse(result, "Eligibility preview computed");
            }
            catch (Exception ex)
            {
                return HandleException(ex, $"BenefitEligibilityPreview for customer {id}");
            }
        }

        /// <summary>
        /// Search customers by name, customer number, email, or phone.
        /// Super Admin may pass optional <paramref name="tenantId"/>; tenant name/slug loaded only for Super Admin.
        /// </summary>
        [HttpGet("search")]
        public async Task<IActionResult> Search(
            [FromQuery] string? name,
            [FromQuery] string? email,
            [FromQuery] string? phone,
            [FromQuery] Guid? tenantId = null)
        {
            try
            {
                var isSuperAdmin = IsCurrentUserSuperAdmin();
                var query = _context.Customers.AsNoTracking().AsQueryable();

                if (isSuperAdmin)
                {
                    query = query.IgnoreQueryFilters();
                    if (tenantId is Guid filterTenantId && filterTenantId != Guid.Empty)
                        query = query.Where(c => c.TenantId == filterTenantId);
                }
                else
                {
                    query = query.Where(c => !c.IsSystem && c.Id != WalkInCustomerConstants.GuestCustomerId);
                }

                query = query.Where(c => c.IsActive);

                if (!string.IsNullOrWhiteSpace(name))
                {
                    query = query.Where(c => c.Name.Contains(name) || c.CustomerNumber.Contains(name));
                }

                if (!string.IsNullOrWhiteSpace(email))
                {
                    query = query.Where(c => c.Email != null && c.Email.Contains(email));
                }

                if (!string.IsNullOrWhiteSpace(phone))
                {
                    query = query.Where(c => c.Phone != null && c.Phone.Contains(phone));
                }

                var customers = await query
                    .OrderBy(c => c.Name)
                    .ToListAsync();
                var items = await MapCustomerListItemsAsync(customers, isSuperAdmin).ConfigureAwait(false);

                return SuccessResponse(items, $"Found {items.Count} customers matching search criteria");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "Search Customers");
            }
        }

        /// <summary>
        /// Maps customers to list DTOs. Loads tenant name/slug only for Super Admin (avoids Include overhead for Managers).
        /// </summary>
        private async Task<List<CustomerListItemDto>> MapCustomerListItemsAsync(
            List<Customer> entities,
            bool isSuperAdmin)
        {
            if (entities.Count == 0)
                return new List<CustomerListItemDto>();

            IReadOnlyDictionary<Guid, (string Name, string Slug)>? tenantsById = null;
            if (isSuperAdmin)
            {
                var tenantIds = entities.Select(c => c.TenantId).Distinct().ToList();
                tenantsById = await _context.Tenants
                    .AsNoTracking()
                    .IgnoreQueryFilters()
                    .Where(t => tenantIds.Contains(t.Id))
                    .ToDictionaryAsync(
                        t => t.Id,
                        t => (t.Name, t.Slug))
                    .ConfigureAwait(false);
            }

            return entities.Select(c =>
            {
                string? tenantName = null;
                string? tenantSlug = null;
                if (tenantsById != null && tenantsById.TryGetValue(c.TenantId, out var tenant))
                {
                    tenantName = tenant.Name;
                    tenantSlug = tenant.Slug;
                }

                return CustomerListItemDto.FromEntity(c, tenantName, tenantSlug);
            }).ToList();
        }

        /// <summary>Current loyalty point balance for a customer.</summary>
        [HttpGet("{id:guid}/loyalty")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetLoyaltyBalance(Guid id, CancellationToken cancellationToken)
        {
            try
            {
                var balance = await _loyaltyService.GetBalanceAsync(id, cancellationToken);
                if (balance is null)
                    return ErrorResponse($"Customer with ID {id} not found", 404);

                return SuccessResponse(
                    new LoyaltyBalanceDto { CustomerId = id, LoyaltyPoints = balance.Value },
                    "Loyalty balance retrieved");
            }
            catch (Exception ex)
            {
                return HandleException(ex, $"GetLoyaltyBalance for customer {id}");
            }
        }

        /// <summary>
        /// Redeem loyalty points for an EUR discount (100 points = 1 EUR). Not a fiscal payment.
        /// </summary>
        [HttpPost("{id:guid}/loyalty/redeem")]
        [HasPermission(AppPermissions.CustomerManage)]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> RedeemLoyaltyPoints(
            Guid id,
            [FromBody] RedeemLoyaltyPointsRequest request,
            CancellationToken cancellationToken)
        {
            try
            {
                var systemGuard = await RejectSystemCustomerMutationAsync(id);
                if (systemGuard != null)
                    return systemGuard;

                var result = await _loyaltyService.RedeemPointsAsync(id, request.Points, cancellationToken);
                if (!result.Succeeded)
                {
                    var status = result.Code == LoyaltyService.NotFoundCode ? 404 : 400;
                    return ErrorResponse(result.Message ?? "Loyalty redeem failed", status, new List<string> { result.Code ?? "LOYALTY_ERROR" });
                }

                return SuccessResponse(
                    new RedeemLoyaltyPointsResponse
                    {
                        CustomerId = id,
                        PointsRedeemed = request.Points,
                        DiscountEuro = result.Value,
                        LoyaltyPointsBalance = result.Balance
                    },
                    "Loyalty points redeemed");
            }
            catch (Exception ex)
            {
                return HandleException(ex, $"RedeemLoyaltyPoints for customer {id}");
            }
        }
    }
}
