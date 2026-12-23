using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NpgsqlTypes;

namespace KasseAPI_Final.Models
{
    /// <summary>
    /// Audit log entity – immutable event stream. Compliance invariants:
    /// 1. Append-only: records are only inserted; updates to existing rows are rejected (see AppDbContext.SaveChanges).
    /// 2. No audit record may be modified after write; deletion only via dedicated retention (DeleteAuditLogsOlderThanAsync).
    /// 3. Every event must contain actor (UserId), timestamp (Timestamp), and actionType (Action/ActionType).
    /// 4. Sensitive data must never be logged (password, tokens, credentials, taxNumber, security stamps); use UserAuditDiffHelper whitelist.
    /// 5. Consumers (e.g. UI) must gracefully handle incomplete historical records (null/legacy fields).
    /// </summary>
    public class AuditLog : BaseTenantEntity
    {
        [ForeignKey(nameof(TenantId))]
        public virtual Tenant? Tenant { get; set; }

        [Required]
        [MaxLength(100)]
        public string SessionId { get; set; } = string.Empty;

        [Required]
        [MaxLength(450)]
        public string UserId { get; set; } = string.Empty;

        /// <summary>Actor email copied at insert so the full-text vector can include it. Audit rows are append-only.</summary>
        [MaxLength(256)]
        public string? UserEmail { get; set; }

        [Required]
        [MaxLength(50)]
        public string UserRole { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string Action { get; set; } = string.Empty; // CREATE, READ, UPDATE, DELETE, PAYMENT_INITIATE, PAYMENT_CONFIRM, REFUND, etc.

        [Required]
        [MaxLength(100)]
        public string EntityType { get; set; } = string.Empty; // Payment, Invoice, Cart, Customer, etc.

        public Guid? EntityId { get; set; } // ID of the affected entity

        [MaxLength(100)]
        public string? EntityName { get; set; } // Human-readable name of the entity

        [MaxLength(4000)]
        public string? OldValues { get; set; } // Previous state of the entity (for updates)

        [MaxLength(4000)]
        public string? NewValues { get; set; } // New state of the entity

        [MaxLength(4000)]
        public string? RequestData { get; set; } // Complete request data

        [MaxLength(4000)]
        public string? ResponseData { get; set; } // Complete response data

        [Required]
        public AuditLogStatus Status { get; set; }

        [Required]
        public DateTime Timestamp { get; set; }

        [MaxLength(500)]
        public string? Description { get; set; } // Human-readable description of the action

        [MaxLength(500)]
        public string? Notes { get; set; } // Additional notes

        [MaxLength(45)]
        public string? IpAddress { get; set; }

        [MaxLength(500)]
        public string? UserAgent { get; set; }

        [MaxLength(100)]
        public string? Endpoint { get; set; } // API endpoint that was called

        [MaxLength(10)]
        public string? HttpMethod { get; set; } // GET, POST, PUT, DELETE

        public int? HttpStatusCode { get; set; } // HTTP response status code

        public double? ProcessingTimeMs { get; set; }

        [MaxLength(500)]
        public string? ErrorDetails { get; set; } // Error details if the action failed

        [MaxLength(100)]
        public string? CorrelationId { get; set; } // For tracking related operations

        [MaxLength(100)]
        public string? TransactionId { get; set; } // Payment transaction ID if applicable

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Amount { get; set; } // Amount involved in the operation

        [MaxLength(50)]
        public string? PaymentMethod { get; set; } // Payment method if applicable

        [MaxLength(500)]
        public string? TseSignature { get; set; } // TSE signature if applicable

        // Enterprise audit event fields (nullable for backward compatibility)
        /// <summary>Resolved actor display name at write time (e.g. FirstName LastName).</summary>
        [MaxLength(200)]
        public string? ActorDisplayName { get; set; }
        /// <summary>Structured diff: [{ "field", "oldValue", "newValue" }]. Whitelist fields only; never password, tokens, taxNumber.</summary>
        public string? Changes { get; set; }
        /// <summary>Additional metadata as JSON (e.g. reason, targetUserId). Never contains credentials.</summary>
        public string? Metadata { get; set; }
        /// <summary>Typed action for user-lifecycle and role events; null for legacy rows.</summary>
        public AuditEventType? ActionType { get; set; }

        /// <summary>When set, the action was performed under Super Admin impersonation (original actor user id).</summary>
        [MaxLength(450)]
        public string? ImpersonatedBy { get; set; }

        /// <summary>Target tenant id when the action was performed under impersonation.</summary>
        public Guid? ImpersonatedTenantId { get; set; }

        /// <summary>
        /// Stored <c>to_tsvector('simple', …)</c> over action, entity type, description, and <see cref="UserEmail"/>.
        /// PostgreSQL maintains it; the application does not write it.
        /// </summary>
        public NpgsqlTsVector? SearchVector { get; set; }

        // Navigation properties
        [ForeignKey("UserId")]
        public virtual ApplicationUser? User { get; set; }

        // Entity navigation property removed - EF Core doesn't support object type for navigation
        // Use EntityId and EntityType for entity identification instead
    }

    // Audit log statuses
    public enum AuditLogStatus
    {
        Success,        // Operation completed successfully
        Failed,         // Operation failed
        Pending,        // Operation is pending
        Cancelled,      // Operation was cancelled
        InProgress,     // Operation is in progress
        Timeout,        // Operation timed out
        ValidationError, // Operation failed due to validation
        AuthorizationError, // Operation failed due to authorization
        SystemError,    // System-level error
        Warning,        // Operation completed with warnings
        Error           // General error status
    }

    // Audit log actions
    public static class AuditLogActions
    {
        // Payment operations
        public const string PAYMENT_INITIATE = "PAYMENT_INITIATE";
        public const string PAYMENT_CONFIRM = "PAYMENT_CONFIRM";
        public const string PAYMENT_REFUND = "PAYMENT_REFUND";
        public const string PAYMENT_CANCEL = "PAYMENT_CANCEL";
        public const string PAYMENT_UPDATE = "PAYMENT_UPDATE";
        public const string PAYMENT_DELETE = "PAYMENT_DELETE";

        // Invoice operations
        public const string INVOICE_CREATE = "INVOICE_CREATE";
        public const string INVOICE_UPDATE = "INVOICE_UPDATE";
        public const string INVOICE_DELETE = "INVOICE_DELETE";
        public const string INVOICE_PRINT = "INVOICE_PRINT";
        public const string INVOICE_RESENT = "INVOICE_RESENT";

        // Company / tenant settings
        public const string COMPANY_SETTINGS_UPDATE = "COMPANY_SETTINGS_UPDATE";
        public const string TENANT_SETTINGS_REQUESTED = "TENANT_SETTINGS_REQUESTED";
        public const string TENANT_SETTINGS_APPROVED = "TENANT_SETTINGS_APPROVED";
        public const string TENANT_SETTINGS_REJECTED = "TENANT_SETTINGS_REJECTED";
        public const string TENANT_SETTINGS_REVERTED = "TENANT_SETTINGS_REVERTED";

        // Receipt operations
        public const string RECEIPT_PRINTED = "RECEIPT_PRINTED";
        public const string RECEIPT_SAVED = "RECEIPT_SAVED";
        public const string RECEIPT_ERROR = "RECEIPT_ERROR";

        // Cart operations
        public const string CART_CREATE = "CART_CREATE";
        public const string CART_UPDATE = "CART_UPDATE";
        public const string CART_DELETE = "CART_DELETE";
        public const string CART_ITEM_ADD = "CART_ITEM_ADD";
        public const string CART_ITEM_REMOVE = "CART_ITEM_REMOVE";

        // Customer operations
        public const string CUSTOMER_CREATE = "CUSTOMER_CREATE";
        public const string CUSTOMER_UPDATE = "CUSTOMER_UPDATE";
        public const string CUSTOMER_DELETE = "CUSTOMER_DELETE";

        // User operations
        public const string USER_LOGIN = "USER_LOGIN";
        /// <summary>Failed authentication attempt (distinct from <see cref="USER_LOGIN"/> for reports).</summary>
        public const string USER_LOGIN_FAILED = "USER_LOGIN_FAILED";
        public const string USER_LOGOUT = "USER_LOGOUT";
        public const string USER_PERMISSION_OVERRIDES_CHANGED = "USER_PERMISSION_OVERRIDES_CHANGED";
        public const string REPORT_PDF_DOWNLOADED = "REPORT_PDF_DOWNLOADED";
        public const string USER_CREATE = "USER_CREATE";
        /// <summary>Preferred action label for direct user provisioning (no invitation email).</summary>
        public const string USER_CREATED = "USER_CREATED";
        public const string USER_UPDATE = "USER_UPDATE";
        public const string USER_DELETE = "USER_DELETE";
        public const string USER_ROLE_CHANGE = "USER_ROLE_CHANGE";
        public const string USER_DEACTIVATE = "USER_DEACTIVATE";
        public const string USER_REACTIVATE = "USER_REACTIVATE";
        public const string USER_PASSWORD_RESET = "USER_PASSWORD_RESET";
        public const string CHANGE_OWN_PASSWORD = "CHANGE_OWN_PASSWORD";
        public const string FORCE_RESET_PASSWORD = "FORCE_RESET_PASSWORD";
        public const string SUPER_ADMIN_VIEWED_PASSWORD = "SUPER_ADMIN_VIEWED_PASSWORD";

        /// <summary>Super-admin one-click tenant user (auto email/password).</summary>
        public const string TENANT_QUICK_USER_CREATED = "TENANT_QUICK_USER_CREATED";
        public const string USER_TENANT_MEMBERSHIP_CHANGED = "USER_TENANT_MEMBERSHIP_CHANGED";
        public const string USER_NAME_CHANGE = "USER_NAME_CHANGE";
        /// <summary>Super Admin force logout (security stamp rotation + all sessions).</summary>
        public const string USER_FORCE_LOGOUT = "USER_FORCE_LOGOUT";
        /// <summary>Super Admin terminated one or more auth sessions.</summary>
        public const string USER_SESSION_TERMINATED = "USER_SESSION_TERMINATED";
        /// <summary>Rotated refresh token presented again; session family revoked. Raw token is not stored.</summary>
        public const string REFRESH_TOKEN_REUSE_DETECTED = "REFRESH_TOKEN_REUSE_DETECTED";

        // System operations
        public const string SYSTEM_CONFIG_UPDATE = "SYSTEM_CONFIG_UPDATE";
        public const string TSE_STATUS_CHECK = "TSE_STATUS_CHECK";
        public const string BACKUP_CREATE = "BACKUP_CREATE";
        public const string SYSTEM_MAINTENANCE = "SYSTEM_MAINTENANCE";
        /// <summary>Super Admin cleared application cache (troubleshooting).</summary>
        public const string SYSTEM_CACHE_CLEARED = "SYSTEM_CACHE_CLEARED";

        // Generic CRUD operations
        public const string CREATE = "CREATE";
        public const string READ = "READ";
        public const string UPDATE = "UPDATE";
        public const string DELETE = "DELETE";

        // Role management (custom role create/delete, permission update)
        public const string ROLE_CREATE = "ROLE_CREATE";
        public const string ROLE_DELETE = "ROLE_DELETE";
        public const string ROLE_PERMISSIONS_UPDATE = "ROLE_PERMISSIONS_UPDATE";

        /// <summary>POS payment outcome (structured payload; see PosCriticalActionAuditService).</summary>
        public const string POS_PAY_OUTCOME = "POS_PAY_OUTCOME";

        /// <summary>POS payment path threw before a normalized <c>PaymentResult</c> was returned.</summary>
        public const string POS_PAY_EX = "POS_PAY_EX";

        /// <summary>POST /api/pos/cash-register/ensure-ready outcome snapshot.</summary>
        public const string POS_REG_READY = "POS_REG_READY";

        /// <summary>RKSV Sonderbeleg create attempt outcome from POS/admin API.</summary>
        public const string POS_SPL_RCPT = "POS_SPL_RCPT";

        /// <summary>Super Admin issued a tenant-scoped impersonation JWT (support session start).</summary>
        public const string TENANT_IMPERSONATION_STARTED = "TENANT_IMPERSONATION_STARTED";

        /// <summary>Super Admin soft-deleted a tenant (status=deleted).</summary>
        public const string TENANT_SOFT_DELETED = "TENANT_SOFT_DELETED";

        /// <summary>Super Admin permanently removed a soft-deleted tenant row.</summary>
        public const string TENANT_HARD_DELETED = "TENANT_HARD_DELETED";

        /// <summary>Super Admin restored a soft-deleted tenant.</summary>
        public const string TENANT_RESTORED = "TENANT_RESTORED";

        /// <summary>Permanent cash register decommission (RKSV Schlussbeleg / admin API).</summary>
        public const string CASH_REGISTER_DECOMMISSION = "CASH_REGISTER_DECOMMISSION";

        /// <summary>Dev/test-only hard delete of an empty cash register row.</summary>
        public const string CASH_REGISTER_HARD_DELETE = "CASH_REGISTER_HARD_DELETE";

        /// <summary>New cash register inventory row created (POST /api/CashRegister).</summary>
        public const string CASH_REGISTER_CREATED = "CASH_REGISTER_CREATED";

        /// <summary>Cash register stammdaten updated (PUT /api/admin/cash-registers/{id}).</summary>
        public const string CASH_REGISTER_UPDATED = "CASH_REGISTER_UPDATED";

        /// <summary>Cashier assigned to a cash register (POST /api/admin/cash-registers/{id}/assign).</summary>
        public const string CASH_REGISTER_ASSIGNED = "CASH_REGISTER_ASSIGNED";

        /// <summary>Cashier assignment removed from a cash register (POST /api/admin/cash-registers/{id}/assign with null user).</summary>
        public const string CASH_REGISTER_UNASSIGNED = "CASH_REGISTER_UNASSIGNED";

        /// <summary>Reversible admin operation undone via operation log.</summary>
        public const string OPERATION_UNDONE = "OPERATION_UNDONE";

        /// <summary>Admin category metadata updated (display name, icon, sort order, etc.).</summary>
        public const string CATEGORY_UPDATED = "CATEGORY_UPDATED";

        /// <summary>Bulk reset of demo category display names to original demo labels.</summary>
        public const string CATEGORY_DEMO_RESET = "CATEGORY_DEMO_RESET";

        /// <summary>Super Admin renewed mandant license (grace-period days may be deducted).</summary>
        public const string LICENSE_RENEWED = "LICENSE_RENEWED";

        /// <summary>Mandant license extended via REGK key and/or valid-until update.</summary>
        public const string LICENSE_EXTENDED = "LICENSE_EXTENDED";

        /// <summary>Mandant license key and/or validity updated (masked keys in audit payload).</summary>
        public const string LICENSE_UPDATED = "LICENSE_UPDATED";

        /// <summary>FA renewal UI (page/modal) viewed — license renewal funnel analytics.</summary>
        public const string LICENSE_RENEWAL_PAGE_VIEWED = "LICENSE_RENEWAL_PAGE_VIEWED";

        public const string LICENSE_ACTIVATED = "LICENSE_ACTIVATED";
        public const string LICENSE_REVOKED = "LICENSE_REVOKED";
        public const string LICENSE_ACTIVATION_FAILED = "LICENSE_ACTIVATION_FAILED";
        public const string LICENSE_PREVIEWED = "LICENSE_PREVIEWED";

        /// <summary>Super Admin manual validation restore request created (pending approval).</summary>
        public const string RESTORE_REQUESTED = "RESTORE_REQUESTED";

        /// <summary>Second Super Admin approved manual validation restore.</summary>
        public const string RESTORE_APPROVED = "RESTORE_APPROVED";

        /// <summary>Second Super Admin rejected manual validation restore.</summary>
        public const string RESTORE_REJECTED = "RESTORE_REJECTED";

        /// <summary>Validation-only manual restore finished successfully.</summary>
        public const string RESTORE_COMPLETED = "RESTORE_COMPLETED";

        /// <summary>Validation-only manual restore failed.</summary>
        public const string RESTORE_FAILED = "RESTORE_FAILED";

        // Legacy aliases (pre–AuditEventType restore events)
        public const string MANUAL_RESTORE_REQUEST_CREATED = "MANUAL_RESTORE_REQUEST_CREATED";
        public const string MANUAL_RESTORE_REQUEST_APPROVED = "MANUAL_RESTORE_REQUEST_APPROVED";
        public const string MANUAL_RESTORE_REQUEST_REJECTED = "MANUAL_RESTORE_REQUEST_REJECTED";

        public const string DEPLOYMENT_STARTED = "DEPLOYMENT_STARTED";
        public const string DEPLOYMENT_SUCCEEDED = "DEPLOYMENT_SUCCEEDED";
        public const string DEPLOYMENT_FAILED = "DEPLOYMENT_FAILED";
        public const string DEPLOYMENT_ROLLBACK = "DEPLOYMENT_ROLLBACK";
        public const string DEPLOYMENT_COMPLIANCE_APPROVED = "DEPLOYMENT_COMPLIANCE_APPROVED";

        /// <summary>POS/FA storno signed at fiskaly SIGN AT as CANCELLATION.</summary>
        public const string FISKALY_CANCELLATION_RECEIPT_SIGNED = "FISKALY_CANCELLATION_RECEIPT_SIGNED";

        /// <summary>SuperAdmin Fiskaly receipt operation failed.</summary>
        public const string FISKALY_RECEIPT_OPERATION_FAILED = "FISKALY_RECEIPT_OPERATION_FAILED";

        /// <summary>SuperAdmin Fiskaly receipt operation succeeded.</summary>
        public const string FISKALY_RECEIPT_SIGNED = "FISKALY_RECEIPT_SIGNED";

        /// <summary>Failed Fiskaly operation retried from FA history.</summary>
        public const string FISKALY_OPERATION_RETRIED = "FISKALY_OPERATION_RETRIED";

        /// <summary>FA Fiskaly batch (storno / Sonderbelege / DEP ZIP) completed.</summary>
        public const string FISKALY_BATCH_COMPLETED = "FISKALY_BATCH_COMPLETED";

        /// <summary>Failed Fiskaly error marked resolved / known issue / reopened.</summary>
        public const string FISKALY_ERROR_REVIEWED = "FISKALY_ERROR_REVIEWED";
    }

    // Entity types for audit logging
    public static class AuditLogEntityTypes
    {
        public const string PAYMENT = "Payment";
        public const string INVOICE = "Invoice";
        public const string CART = "Cart";
        public const string CART_ITEM = "CartItem";
        public const string CUSTOMER = "Customer";
        public const string USER = "User";
        public const string ROLE = "Role";
        public const string PAYMENT_SESSION = "PaymentSession";
        public const string PAYMENT_LOG = "PaymentLog";
        public const string AUDIT_LOG = "AuditLog";
        public const string SYSTEM_CONFIG = "SystemConfig";
        public const string TSE_DEVICE = "TseDevice";
        public const string RECEIPT = "Receipt";

        /// <summary>Structured POS operator audit rows (payment outcome, ensure-ready, Sonderbelege).</summary>
        public const string POS_CRITICAL = "PosCritical";

        /// <summary>RKSV DEP / fiscal diagnostic export access (see <c>FiscalExportController</c> audit rows).</summary>
        public const string FISCAL_EXPORT = "FiscalExport";

        public const string CASH_REGISTER = "CashRegister";

        public const string CATEGORY = "Category";

        public const string COMPANY_SETTINGS = "CompanySettings";

        public const string TENANT_SETTINGS_HISTORY = "TenantSettingsHistory";

        public const string MANUAL_RESTORE_REQUEST = "ManualRestoreRequest";

        public const string DEPLOYMENT = "Deployment";

        public const string DEPLOYMENT_COMPLIANCE_SIGNOFF = "DeploymentComplianceSignoff";
    }
}
