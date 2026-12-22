using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using KasseAPI_Final.Models;
using KasseAPI_Final.Models.Backup;
using KasseAPI_Final.Models.RestoreVerification;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Activity;
using KasseAPI_Final.Tenancy;
using KasseAPI_Final.Time;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Logging.Abstractions;

namespace KasseAPI_Final.Data
{
    public partial class AppDbContext : IdentityDbContext<ApplicationUser>
    {
        private static readonly ValueConverter<Guid, string> AspNetUserIdConverter = new(
            v => v.ToString("D"),
            v => Guid.Parse(v));

        private static readonly ValueConverter<Guid?, string?> NullableAspNetUserIdConverter = new(
            v => v.HasValue ? v.Value.ToString("D") : null,
            v => string.IsNullOrEmpty(v) ? null : Guid.Parse(v));

        /// <summary>
        /// TseDevices.KassenId is legacy character varying(50); CLR property is Guid.
        /// </summary>
        private static readonly ValueConverter<Guid, string> TseDeviceKassenIdConverter = new(
            v => v == Guid.Empty ? string.Empty : v.ToString("D"),
            v => ParseTseDeviceKassenId(v));

        private static Guid ParseTseDeviceKassenId(string? value) =>
            string.IsNullOrWhiteSpace(value)
                ? Guid.Empty
                : Guid.TryParse(value, out var parsed) ? parsed : Guid.Empty;

        private static ValueComparer<T> JsonCollectionComparer<T>() where T : class =>
            new(
                (left, right) => JsonSerializer.Serialize(left) == JsonSerializer.Serialize(right),
                value => value == null ? 0 : JsonSerializer.Serialize(value).GetHashCode(StringComparison.Ordinal),
                value => value == null
                    ? null!
                    : JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!);

        private readonly ICurrentTenantAccessor _tenantAccessor;
        private readonly ILogger<AppDbContext> _logger;

        /// <summary>EF Core design-time only (migrations, <see cref="DesignTimeDbContextFactory"/>). Tenant query filters disabled.</summary>
        public AppDbContext(DbContextOptions<AppDbContext> options)
            : base(options)
        {
            _tenantAccessor = NullCurrentTenantAccessor.Instance;
            _logger = NullLogger<AppDbContext>.Instance;
        }

        /// <summary>Runtime DI and tests with an explicit tenant accessor.</summary>
        [ActivatorUtilitiesConstructor]
        public AppDbContext(
            DbContextOptions<AppDbContext> options,
            ICurrentTenantAccessor tenantAccessor,
            ILogger<AppDbContext>? logger = null)
            : base(options)
        {
            _tenantAccessor = tenantAccessor ?? throw new ArgumentNullException(nameof(tenantAccessor));
            _logger = logger ?? NullLogger<AppDbContext>.Instance;
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            // Provider/connection are set in ApplicationHost, DesignTimeDbContextFactory, or test options — never override here.
            if (optionsBuilder.IsConfigured)
                return;
        }

        // DbSet properties
        public DbSet<Product> Products { get; set; }
        public DbSet<ProductRecipeLine> ProductRecipeLines { get; set; }
        public DbSet<Supplier> Suppliers { get; set; }
        public DbSet<ProductImei> ProductImeis { get; set; }
        public DbSet<ProductVariant> ProductVariants { get; set; }
        public DbSet<TicketRedemption> TicketRedemptions { get; set; }
        public DbSet<TicketEvent> TicketEvents { get; set; }
        public DbSet<TicketSeat> TicketSeats { get; set; }
        public DbSet<TicketPriceCategory> TicketPriceCategories { get; set; }
        public DbSet<TicketEventCategoryPrice> TicketEventCategoryPrices { get; set; }
        public DbSet<Customer> Customers { get; set; }
        public DbSet<BenefitDefinition> BenefitDefinitions { get; set; }
        public DbSet<PaymentMethodDefinition> PaymentMethodDefinitions { get; set; }
        public DbSet<BenefitAssignment> BenefitAssignments { get; set; }
        public DbSet<BenefitDailyUsage> BenefitDailyUsages { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<Cart> Carts { get; set; }
        public DbSet<CartItem> CartItems { get; set; }
        public DbSet<CartItemModifier> CartItemModifiers { get; set; }
        public DbSet<Order> Orders { get; set; }
        public DbSet<OrderItem> OrderItems { get; set; }
        public DbSet<CashRegister> CashRegisters { get; set; }
        public DbSet<CashRegisterTransaction> CashRegisterTransactions { get; set; }
        public DbSet<CashierShift> CashierShifts { get; set; }
        public DbSet<CashierFavorite> CashierFavorites { get; set; }
        public DbSet<SplitSession> SplitSessions { get; set; }
        public DbSet<SplitItem> SplitItems { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<TaxGroup> TaxGroups { get; set; }
        public DbSet<TaxHistory> TaxHistories { get; set; }
        public DbSet<ProductPriceHistory> ProductPriceHistories { get; set; }
        public DbSet<ProductPriceVersion> ProductPriceVersions { get; set; }
        public DbSet<PaymentDetails> PaymentDetails { get; set; }
        public DbSet<PaymentReversalApproval> PaymentReversalApprovals { get; set; }
        public DbSet<SuspiciousTransactionAlert> SuspiciousTransactionAlerts { get; set; }
        public DbSet<RiskScore> RiskScores { get; set; }
        public DbSet<TseBackupRecord> TseBackups { get; set; }
        public DbSet<TseDeviceHealthSample> TseDeviceHealthSamples { get; set; }
        public DbSet<OfflineTransaction> OfflineTransactions { get; set; }
        public DbSet<OfflineOrder> OfflineOrders { get; set; }
        public DbSet<CardPaymentTransaction> CardPaymentTransactions { get; set; }
        public DbSet<GatewayWebhookEvent> GatewayWebhookEvents { get; set; }
        /// <summary>Observability: DeviceId/ClientSequence coverage per replayed offline intent (no domain impact).</summary>
        public DbSet<OfflineIntentCoverageSample> OfflineIntentCoverageSamples { get; set; }
        public DbSet<InventoryItem> Inventory { get; set; }
        public DbSet<InventoryTransaction> InventoryTransactions { get; set; }
        public DbSet<SystemSettings> SystemSettings { get; set; }
        public DbSet<CashRegisterSettings> CashRegisterSettings { get; set; }

        /// <summary>RKSV: NTP vs system clock audit samples.</summary>
        public DbSet<SystemTimeSyncLog> SystemTimeSyncLogs { get; set; }

        /// <summary>Singleton (Id=1): admin NTP auto-sync and drift threshold overrides.</summary>
        public DbSet<NtpAdminSettings> NtpAdminSettings { get; set; }
        public DbSet<UserSettings> UserSettings { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<CompanySettings> CompanySettings { get; set; }
        public DbSet<VerticalProfile> VerticalProfiles { get; set; }
        public DbSet<VerticalProfileOverride> VerticalProfileOverrides { get; set; }
        public DbSet<TenantVerticalOverride> TenantVerticalOverrides { get; set; }
        public DbSet<Appointment> Appointments { get; set; }
        public DbSet<Room> Rooms { get; set; }
        public DbSet<PosTable> PosTables { get; set; }
        public DbSet<UserTableLayout> UserTableLayouts { get; set; }
        public DbSet<GuestFolio> GuestFolios { get; set; }
        public DbSet<GuestFolioItem> GuestFolioItems { get; set; }
        public DbSet<RoomMinibarItem> RoomMinibarItems { get; set; }
        public DbSet<KitchenOrder> KitchenOrders { get; set; }
        public DbSet<KitchenOrderItem> KitchenOrderItems { get; set; }
        public DbSet<HairSalonCampaign> HairSalonCampaigns { get; set; }
        public DbSet<LocalizationSettings> LocalizationSettings { get; set; }
        public DbSet<Tenant> Tenants { get; set; }
        public DbSet<TenantDomain> TenantDomains { get; set; }
        public DbSet<TenantCustomization> TenantCustomizations { get; set; }
        public DbSet<TenantServiceStatus> TenantServiceStatuses { get; set; }
        public DbSet<TenantDataDeletionRequest> TenantDataDeletionRequests { get; set; }
        public DbSet<TenantDataRightsRequest> TenantDataRightsRequests { get; set; }
        public DbSet<RksvColdArchiveRun> RksvColdArchiveRuns { get; set; }
        public DbSet<RksvColdArchiveItem> RksvColdArchiveItems { get; set; }
        public DbSet<DigitalServiceRequest> DigitalServiceRequests { get; set; }
        public DbSet<CashRegisterOpenRequest> CashRegisterOpenRequests { get; set; }
        public DbSet<MonatsbelegAutoRun> MonatsbelegAutoRuns { get; set; }
        public DbSet<AdminUserFeedback> AdminUserFeedback { get; set; }
        public DbSet<SupportTicket> SupportTickets { get; set; }
        public DbSet<DemoRequest> DemoRequests { get; set; }
        public DbSet<SupportTicketMessage> SupportTicketMessages { get; set; }
        public DbSet<TenantSettingsHistory> TenantSettingsHistory { get; set; }

        /// <summary>Key/value settings (feature-flag overrides; TenantId null = global).</summary>
        public DbSet<TenantSetting> TenantSettings { get; set; }

        /// <summary>Per-cashier POS PIN failure counters and lockout expiry.</summary>
        public DbSet<PosPinAttempt> PosPinAttempts { get; set; }

        /// <summary>Per-mandant operational caps (one row per tenant).</summary>
        public DbSet<TenantLimits> TenantLimits { get; set; }

        /// <summary>CI/CD deployment status rows (platform-wide, not tenant-scoped).</summary>
        public DbSet<DeploymentRun> DeploymentRuns { get; set; }

        /// <summary>Per-tenant canary / progressive deployment history.</summary>
        public DbSet<TenantDeploymentHistory> TenantDeploymentHistories { get; set; }

        /// <summary>Compliance officer production deployment sign-offs.</summary>
        public DbSet<DeploymentComplianceSignoff> DeploymentComplianceSignoffs { get; set; }

        /// <summary>Platform-wide scheduled maintenance notices (not tenant-scoped).</summary>
        public DbSet<MaintenanceNotification> MaintenanceNotifications { get; set; }

        /// <summary>Per-user dismiss/read state for maintenance notices.</summary>
        public DbSet<MaintenanceNotificationAcknowledgment> MaintenanceNotificationAcknowledgments { get; set; }
        public DbSet<ReceiptTemplate> ReceiptTemplates { get; set; }
        public DbSet<GeneratedReceipt> GeneratedReceipts { get; set; }
        public DbSet<TseDevice> TseDevices { get; set; }

        /// <summary>Append-only audit of TSE primary → backup failover events.</summary>
        public DbSet<TseFailoverLog> TseFailoverLogs { get; set; }

        /// <summary>Append-only log when TSE operational health classification changes.</summary>
        public DbSet<TseHealthAuditLog> TseHealthAuditLogs { get; set; }
        public DbSet<DailyClosing> DailyClosings { get; set; }
        public DbSet<Monatsbeleg> Monatsbelege { get; set; }
        public DbSet<Jahresbeleg> Jahresbelege { get; set; }
        public DbSet<TagesberichtReport> TagesberichtReports { get; set; }
        public DbSet<MonatsberichtReport> MonatsberichtReports { get; set; }
        public DbSet<JahresberichtReport> JahresberichtReports { get; set; }
        public DbSet<PeriodenberichtRun> PeriodenberichtRuns { get; set; }
        public DbSet<TseSignature> TseSignatures { get; set; }
        public DbSet<FinanzOnlineError> FinanzOnlineErrors { get; set; }
        public DbSet<PaymentLogEntry> PaymentLogs { get; set; }
        public DbSet<PaymentSession> PaymentSessions { get; set; }
        public DbSet<PaymentMetrics> PaymentMetrics { get; set; }
        public DbSet<AuthSession> AuthSessions { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<UserTenantMembership> UserTenantMemberships { get; set; }
        public DbSet<UserPermissionOverride> UserPermissionOverrides { get; set; }
        public DbSet<PermissionRequest> PermissionRequests { get; set; }
        public DbSet<PermissionPackage> PermissionPackages { get; set; }
        public DbSet<PermissionPackageKey> PermissionPackageKeys { get; set; }
        public DbSet<RolePermissionPackage> RolePermissionPackages { get; set; }
        public DbSet<PermissionConfigBackup> PermissionConfigBackups { get; set; }
        public DbSet<PermissionUsageDaily> PermissionUsageDaily { get; set; }
        public DbSet<PermissionConfigBackupSettings> PermissionConfigBackupSettings { get; set; }
        public DbSet<UserUsernameHistory> UserUsernameHistories { get; set; }
        public DbSet<DashboardPreferences> DashboardPreferences { get; set; }
        public DbSet<UserPreferences> UserPreferences { get; set; }
        public DbSet<AuditReportSchedule> AuditReportSchedules { get; set; }
        public DbSet<OperationalReportSchedule> OperationalReportSchedules { get; set; }
        public DbSet<DepExportHistory> DepExportHistories { get; set; }
        public DbSet<FiskalyOperationHistory> FiskalyOperationHistories { get; set; }
        public DbSet<DepExportSchedule> DepExportSchedules { get; set; }
        public DbSet<DepExportCompliancePeriod> DepExportCompliancePeriods { get; set; }
        public DbSet<DepExportComplianceScoreSnapshot> DepExportComplianceScores { get; set; }
        public DbSet<DepExportAuditEntry> DepExportAuditEntries { get; set; }
        public DbSet<DownloadHistory> DownloadHistories { get; set; }
        public DbSet<ExportEmailDelivery> ExportEmailDeliveries { get; set; }
        public DbSet<SensitiveExportApproval> SensitiveExportApprovals { get; set; }
        public DbSet<DownloadSecurityTicket> DownloadSecurityTickets { get; set; }
        public DbSet<ApprovalRequest> ApprovalRequests { get; set; }
        public DbSet<TseResourcePool> TseResourcePools { get; set; }
        public DbSet<TseResourcePoolAssignment> TseResourcePoolAssignments { get; set; }
        public DbSet<TseResourcePoolRule> TseResourcePoolRules { get; set; }
        public DbSet<TseIncident> TseIncidents { get; set; }
        public DbSet<TseIncidentLog> TseIncidentLogs { get; set; }
        public DbSet<TseIncidentAction> TseIncidentActions { get; set; }
        public DbSet<TseDrRunbook> TseDrRunbooks { get; set; }
        public DbSet<TseDrStep> TseDrSteps { get; set; }
        public DbSet<TseScalingPolicy> TseScalingPolicies { get; set; }
        public DbSet<TseScalingHistoryEntry> TseScalingHistory { get; set; }
        public DbSet<TseGatewayConfig> TseGatewayConfigs { get; set; }
        public DbSet<TseGatewayEndpoint> TseGatewayEndpoints { get; set; }
        public DbSet<TseAnomaly> TseAnomalies { get; set; }
        public DbSet<TseWebhookRegistration> TseWebhooks { get; set; }
        public DbSet<TseWebhookDelivery> TseWebhookDeliveries { get; set; }
        public DbSet<TseBlockchainRecord> TseBlockchainRecords { get; set; }
        public DbSet<TseBlockchainLedgerState> TseBlockchainLedgerStates { get; set; }
        public DbSet<TseTrainingProgress> TseTrainingProgress { get; set; }
        public DbSet<TseRecommendation> TseRecommendations { get; set; }
        public DbSet<TseUpdateState> TseUpdateStates { get; set; }
        public DbSet<TseUpdateHistoryEntry> TseUpdateHistory { get; set; }
        public DbSet<TseHealingConfiguration> TseHealingConfigurations { get; set; }
        public DbSet<TseHealingRule> TseHealingRules { get; set; }
        public DbSet<TseHealingHistoryEntry> TseHealingHistory { get; set; }
        public DbSet<TseKnowledgeArticle> TseKnowledgeArticles { get; set; }
        public DbSet<TseKnowledgeFeedback> TseKnowledgeFeedback { get; set; }
        public DbSet<OperationLog> OperationLogs { get; set; }
        public DbSet<GracePeriodPending> GracePeriodPendings { get; set; }
        public DbSet<ReportPdf> ReportPdfs { get; set; }
        public DbSet<ActivityEvent> ActivityEvents { get; set; }
        public DbSet<ActivityEventRead> ActivityEventReads { get; set; }
        public DbSet<TenantNotificationConfig> TenantNotificationConfigs { get; set; }

        /// <summary>Tenant-scoped vouchers (Gutscheine); codes stored hashed only.</summary>
        public DbSet<Voucher> Vouchers { get; set; }

        /// <summary>Append-only ledger for voucher balance changes.</summary>
        public DbSet<VoucherLedgerEntry> VoucherLedgerEntries { get; set; }

        // Masa siparişleri için yeni tablolar
        public DbSet<TableOrder> TableOrders { get; set; }
        public DbSet<TableOrderItem> TableOrderItems { get; set; }
        public DbSet<TableOrderItemModifier> TableOrderItemModifiers { get; set; }

        // FinanzOnline Audit
        public DbSet<FinanzOnlineSubmission> FinanzOnlineSubmissions { get; set; }
        public DbSet<FinanzOnlineOutboxMessage> FinanzOnlineOutboxMessages { get; set; }

        /// <summary>RKSV Startbeleg/Jahresbeleg FinanzOnline submission tracking (no secrets).</summary>
        public DbSet<RksvSpecialReceiptFinanzOnlineSubmission> RksvSpecialReceiptFinanzOnlineSubmissions { get; set; }

        /// <summary>FON Ausfall / Wiederinbetriebnahme episodes (P0-3).</summary>
        public DbSet<RksvAusfallEpisode> RksvAusfallEpisodes { get; set; }

        // RKSV Receipt tables
        public DbSet<Receipt> Receipts { get; set; }
        public DbSet<ReceiptItem> ReceiptItems { get; set; }
        public DbSet<ReceiptTaxLine> ReceiptTaxLines { get; set; }
        /// <summary>Per-register per-day sequence for BelegNr allocation (Sprint 1).</summary>
        public DbSet<ReceiptSequence> ReceiptSequences { get; set; }
        /// <summary>Per-register monotonic DE Belegnummer. Not the Austrian daily counter.</summary>
        public DbSet<DeReceiptSequence> DeReceiptSequences { get; set; }
        /// <summary>SIGN DE signature rows. Not the Austrian <c>payment_details.tse_signature</c> column.</summary>
        public DbSet<DeTseSignature> DeTseSignatures { get; set; }
        /// <summary>Peppol participant ids. No credentials.</summary>
        public DbSet<PeppolParticipant> PeppolParticipants { get; set; }
        /// <summary>Peppol send outbox. No UBL payload.</summary>
        public DbSet<EinvoiceSubmission> EinvoiceSubmissions { get; set; }
        /// <summary>Per-register monotonic CH Belegnummer. Not the Austrian daily counter.</summary>
        public DbSet<ChReceiptSequence> ChReceiptSequences { get; set; }
        /// <summary>Per-register monotonic EU Belegnummer. Not the Austrian daily counter.</summary>
        public DbSet<EuReceiptSequence> EuReceiptSequences { get; set; }
        /// <summary>Per-register TSE signature chain state; locked (FOR UPDATE) when generating signatures to avoid races.</summary>
        public DbSet<SignatureChainState> SignatureChainState { get; set; }
        /// <summary>Sprint 5: Legal hold on audit date ranges; cleanup skips records in active holds.</summary>
        public DbSet<LegalHold> LegalHolds { get; set; }

        /// <summary>Phase 1: backup orchestration metadata (not fiscal domain).</summary>
        public DbSet<BackupRun> BackupRuns { get; set; }
        public DbSet<BackupArtifact> BackupArtifacts { get; set; }
        public DbSet<BackupVerification> BackupVerifications { get; set; }

        /// <summary>Tek satır: admin yedek çalıştırma modu (Fake / PgDump / yapılandırmayı izle).</summary>
        public DbSet<BackupRuntimeExecutionPreference> BackupRuntimeExecutionPreferences { get; set; }

        /// <summary>Singleton (Id=1): scheduled backup UTC cron + retention (see migration seed).</summary>
        public DbSet<BackupSettings> BackupSettings { get; set; }

        /// <summary>Singleton (Id=1): Super Admin Hot/Warm/Cold legal retention policy.</summary>
        public DbSet<BackupRetentionPolicySettings> BackupRetentionPolicySettings { get; set; }

        /// <summary>Per-tenant backup automation schedule (UTC cron + retention).</summary>
        public DbSet<BackupScheduleConfiguration> BackupScheduleConfigurations { get; set; }

        /// <summary>Singleton (Id=1): persisted development-mode toggles (see migration seed).</summary>
        public DbSet<DevelopmentModeSettings> DevelopmentModeSettings { get; set; }

        /// <summary>Singleton (Id=1): persisted RKSV Demo/Production overlay (see <c>rksv_runtime_config</c>).</summary>
        public DbSet<RksvRuntimeConfig> RksvRuntimeConfigs { get; set; }

        /// <summary>Restore drill metadata (pg_restore --list + optional fiscal SQL + integrity); not artifact verification.</summary>
        public DbSet<RestoreVerificationRun> RestoreVerificationRuns { get; set; }

        /// <summary>Super-admin manual restore approval requests (validation-only).</summary>
        public DbSet<ManualRestoreRequest> ManualRestoreRequests { get; set; }

        // Extra Zutaten (Add-on groups and assignments; add-on products in addon_group_products)
        public DbSet<ProductModifierGroup> ProductModifierGroups { get; set; }
        public DbSet<ProductModifierGroupAssignment> ProductModifierGroupAssignments { get; set; }
        /// <summary>Faz 1: Grup içi product referansları (suggested add-on); fiyat Product'ta.</summary>
        public DbSet<AddOnGroupProduct> AddOnGroupProducts { get; set; }

        /// <summary>Hospitality: saat/gün/kasa kapsamında fiyat kuralları (Happy Hour vb.).</summary>
        public DbSet<PricingRule> PricingRules { get; set; }

        /// <summary>Audit trail of admin-issued offline licenses (REGK key + signed JWT). Indexed unique on license_key.</summary>
        public DbSet<IssuedLicense> IssuedLicenses { get; set; }

        /// <summary>Per-machine activation rows (survives API restarts; used with encrypted license file).</summary>
        public DbSet<ActivatedLicense> ActivatedLicenses { get; set; }

        public DbSet<LicenseActivationAttempt> LicenseActivationAttempts { get; set; }

        public DbSet<LicenseSale> LicenseSales { get; set; }

        /// <summary>Legacy REGK display key → unified <c>REGK-yyyyMMdd-slug-xxxxxxxx</c> alias rows.</summary>
        public DbSet<LicenseKeyMapping> LicenseKeyMappings { get; set; }

        public DbSet<Subscription> Subscriptions { get; set; }

        public DbSet<OnlineOrder> OnlineOrders { get; set; }

        public DbSet<OnlineOrderItem> OnlineOrderItems { get; set; }

        public DbSet<OnlineOrderItemModifier> OnlineOrderItemModifiers { get; set; }

        public DbSet<OnlineOrderStatusChange> OnlineOrderStatusChanges { get; set; }

        public DbSet<OnlineOrderIntegration> OnlineOrderIntegrations { get; set; }

        public DbSet<OnlineOrderIntegrationLocation> OnlineOrderIntegrationLocations { get; set; }

        public DbSet<OnlineOrderProductMapping> OnlineOrderProductMappings { get; set; }

        public DbSet<OnlineOrderIntegrationOAuthToken> OnlineOrderIntegrationOAuthTokens { get; set; }

        public DbSet<OnlineOrderIntegrationProvider> OnlineOrderIntegrationProviders { get; set; }

        public DbSet<OnlineOrderIntegrationTenantCredential> OnlineOrderIntegrationTenantCredentials { get; set; }

        public DbSet<TenantFiskalyCredential> TenantFiskalyCredentials { get; set; }

        public DbSet<BillingAuditLog> BillingAuditLogs { get; set; }

        public DbSet<CommunicationLog> CommunicationLogs { get; set; }

        public DbSet<SubscriptionInvoice> SubscriptionInvoices { get; set; }

        public DbSet<TenantOnboardingStatus> TenantOnboardingStatuses { get; set; }

        public DbSet<BillingBackupHistory> BillingBackupHistories { get; set; }

        public DbSet<LicenseReminder> LicenseReminders { get; set; }

        public DbSet<InvoiceSequence> InvoiceSequences { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.ApplyConfiguration(new OnlineOrderIntegrationEntityConfiguration());
            builder.ApplyConfiguration(new OnlineOrderIntegrationLocationEntityConfiguration());
            builder.ApplyConfiguration(new OnlineOrderProductMappingEntityConfiguration());
            builder.ApplyConfiguration(new OnlineOrderIntegrationOAuthTokenEntityConfiguration());
            builder.ApplyConfiguration(new OnlineOrderIntegrationProviderEntityConfiguration());
            builder.ApplyConfiguration(new OnlineOrderIntegrationTenantCredentialEntityConfiguration());
            builder.ApplyConfiguration(new TenantFiskalyCredentialEntityConfiguration());

            // Enable pg_trgm extension for GIN indexes
            builder.HasPostgresExtension("pg_trgm");

            // ApplicationUser configuration
            builder.Entity<ApplicationUser>(entity =>
            {
                entity.Property(e => e.FirstName).IsRequired().HasMaxLength(50);
                entity.Property(e => e.LastName).IsRequired().HasMaxLength(50);
                entity.Property(e => e.EmployeeNumber).HasMaxLength(20);
                entity.Property(e => e.Role).HasMaxLength(20);
                entity.Property(e => e.TaxNumber).HasMaxLength(20).IsRequired(false);
                entity.Property(e => e.Notes).HasMaxLength(500);
                entity.Property(e => e.DeactivatedBy).HasMaxLength(450);
                entity.Property(e => e.DeactivationReason).HasMaxLength(500);

                entity.HasIndex(e => e.EmployeeNumber).IsUnique();
                entity.HasIndex(e => e.TaxNumber)
                    .IsUnique()
                    .HasFilter("tax_number IS NOT NULL AND tax_number <> ''");
            });

            builder.Entity<AuthSession>(entity =>
            {
                entity.ToTable("auth_sessions");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.ClientApp).HasColumnName("client_app").IsRequired().HasMaxLength(20);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id");
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
                entity.Property(e => e.RevokedAtUtc).HasColumnName("revoked_at_utc");
                entity.Property(e => e.RevokedReason).HasColumnName("revoked_reason").HasMaxLength(200);
                entity.Property(e => e.LastActivityAtUtc).HasColumnName("last_activity_at_utc");
                entity.Property(e => e.DeviceId).HasColumnName("device_id").HasMaxLength(200);
                entity.Property(e => e.IpAddress).HasColumnName("ip_address").HasMaxLength(45);
                entity.Property(e => e.UserAgent).HasColumnName("user_agent").HasMaxLength(500);
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => new { e.UserId, e.RevokedAtUtc });
                entity.HasIndex(e => e.CreatedAtUtc);
            });

            builder.Entity<RefreshToken>(entity =>
            {
                entity.ToTable("refresh_tokens");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.SessionId).HasColumnName("session_id").IsRequired();
                entity.Property(e => e.TokenHash).HasColumnName("token_hash").IsRequired().HasMaxLength(128);
                entity.Property(e => e.AccessJti).HasColumnName("access_jti").IsRequired().HasMaxLength(64);
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
                entity.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at_utc").IsRequired();
                entity.Property(e => e.ConsumedAtUtc).HasColumnName("consumed_at_utc");
                entity.Property(e => e.RevokedAtUtc).HasColumnName("revoked_at_utc");
                entity.Property(e => e.ReplacedByTokenId).HasColumnName("replaced_by_token_id");
                entity.Property(e => e.RevokeReason).HasColumnName("revoke_reason").HasMaxLength(200);

                entity.HasIndex(e => e.TokenHash).IsUnique();
                entity.HasIndex(e => new { e.SessionId, e.RevokedAtUtc, e.ExpiresAtUtc });
                entity.HasIndex(e => new { e.UserId, e.CreatedAtUtc });
                entity.HasOne(e => e.Session)
                    .WithMany(s => s.RefreshTokens)
                    .HasForeignKey(e => e.SessionId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<UserTenantMembership>(entity =>
            {
                entity.ToTable("user_tenant_memberships");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.IsActive).HasColumnName("is_active").IsRequired();
                entity.Property(e => e.IsOwner).HasColumnName("is_owner").IsRequired();
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
                entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc");

                // Composite unique: one membership row per (user, tenant); user may belong to many tenants.
                entity.HasIndex(e => new { e.UserId, e.TenantId }).IsUnique();
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => e.UserId);

                entity.HasOne(e => e.User)
                    .WithMany(u => u.UserTenantMemberships)
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<UserPermissionOverride>(entity =>
            {
                entity.ToTable("user_permission_overrides");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id");
                entity.Property(e => e.Permission).HasColumnName("permission").IsRequired().HasMaxLength(128);
                entity.Property(e => e.IsGranted).HasColumnName("is_granted").IsRequired();
                entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(500);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id").HasMaxLength(450);
                entity.Property(e => e.ValidFrom).HasColumnName("valid_from");
                entity.Property(e => e.ExpiresAt).HasColumnName("expires_at");
                entity.Property(e => e.ExpiringNotifiedAt).HasColumnName("expiring_notified_at");
                entity.Property(e => e.ExpiredProcessedAt).HasColumnName("expired_processed_at");

                entity.HasIndex(e => e.UserId);
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => e.ExpiresAt);
                entity.HasIndex(e => new { e.UserId, e.TenantId, e.Permission });

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<PermissionRequest>(entity =>
            {
                entity.ToTable("permission_requests");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.RequesterUserId).HasColumnName("requester_user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.Permission).HasColumnName("permission").IsRequired().HasMaxLength(128);
                entity.Property(e => e.Reason).HasColumnName("reason").IsRequired().HasMaxLength(500);
                entity.Property(e => e.RequestedDuration).HasColumnName("requested_duration").IsRequired().HasMaxLength(16);
                entity.Property(e => e.RequestedExpiresAt).HasColumnName("requested_expires_at");
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(16);
                entity.Property(e => e.RequestedAt).HasColumnName("requested_at").IsRequired();
                entity.Property(e => e.ResolvedByUserId).HasColumnName("resolved_by_user_id").HasMaxLength(450);
                entity.Property(e => e.ResolvedAt).HasColumnName("resolved_at");
                entity.Property(e => e.ResolutionNote).HasColumnName("resolution_note").HasMaxLength(500);
                entity.Property(e => e.ResultingOverrideId).HasColumnName("resulting_override_id");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id");
                entity.HasIndex(e => e.RequesterUserId).HasDatabaseName("idx_permission_requests_requester");
                entity.HasIndex(e => new { e.Status, e.RequestedAt })
                    .HasDatabaseName("idx_permission_requests_status_requested");
                entity.HasIndex(e => new { e.RequesterUserId, e.Permission, e.TenantId })
                    .IsUnique()
                    .HasDatabaseName("ux_permission_requests_pending_requester_permission_tenant")
                    .HasFilter("status = 'Pending'");
            });

            builder.Entity<ApprovalRequest>(entity =>
            {
                entity.ToTable("approval_requests");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id");
                entity.Property(e => e.RequestedBy).HasColumnName("requested_by").IsRequired().HasMaxLength(450);
                entity.Property(e => e.ApprovedBy).HasColumnName("approved_by").HasMaxLength(450);
                entity.Property(e => e.ActionType).HasColumnName("action_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Payload).HasColumnName("payload").HasColumnType("text");
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(16);
                entity.Property(e => e.RequestedAt).HasColumnName("requested_at").IsRequired();
                entity.Property(e => e.ApprovedAt).HasColumnName("approved_at");
                entity.Property(e => e.ExpiresAt).HasColumnName("expires_at").IsRequired();
                entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(1000);
                entity.Property(e => e.Notes).HasColumnName("notes").HasMaxLength(2000);
                entity.Property(e => e.PathHint).HasColumnName("path_hint").HasMaxLength(512);
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_approval_requests_status");
                entity.HasIndex(e => e.RequestedAt).HasDatabaseName("idx_approval_requests_requested_at");
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_approval_requests_tenant_id");
                entity.HasIndex(e => new { e.RequestedBy, e.ActionType, e.TenantId })
                    .HasDatabaseName("idx_approval_requests_requester_action_tenant");
            });

            builder.Entity<TseResourcePool>(entity =>
            {
                entity.ToTable("tse_resource_pools");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(120);
                entity.Property(e => e.PoolType).HasColumnName("pool_type").IsRequired().HasMaxLength(32);
                entity.Property(e => e.TotalCapacity).HasColumnName("total_capacity").IsRequired();
                entity.Property(e => e.IsActive).HasColumnName("is_active").IsRequired();
                entity.Property(e => e.Description).HasColumnName("description").HasMaxLength(500);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
                entity.Property(e => e.CreatedBy).HasColumnName("created_by").HasMaxLength(450);
                entity.HasIndex(e => e.Name).HasDatabaseName("idx_tse_resource_pools_name");
                entity.HasIndex(e => e.PoolType).HasDatabaseName("idx_tse_resource_pools_type");
                entity.HasMany(e => e.Assignments)
                    .WithOne(a => a.Pool)
                    .HasForeignKey(a => a.PoolId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany(e => e.Rules)
                    .WithOne(r => r.Pool)
                    .HasForeignKey(r => r.PoolId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseResourcePoolAssignment>(entity =>
            {
                entity.ToTable("tse_resource_pool_assignments");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.PoolId).HasColumnName("pool_id").IsRequired();
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.ReservedCapacity).HasColumnName("reserved_capacity").IsRequired();
                entity.Property(e => e.AssignedAt).HasColumnName("assigned_at").IsRequired();
                entity.Property(e => e.AssignedBy).HasColumnName("assigned_by").HasMaxLength(450);
                entity.HasIndex(e => e.PoolId).HasDatabaseName("idx_tse_resource_pool_assignments_pool_id");
                entity.HasIndex(e => e.TenantId)
                    .IsUnique()
                    .HasDatabaseName("idx_tse_resource_pool_assignments_tenant_id");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseResourcePoolRule>(entity =>
            {
                entity.ToTable("tse_resource_pool_rules");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.PoolId).HasColumnName("pool_id").IsRequired();
                entity.Property(e => e.RuleType).HasColumnName("rule_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.RuleValue).HasColumnName("rule_value").HasMaxLength(256);
                entity.Property(e => e.Description).HasColumnName("description").HasMaxLength(500);
                entity.Property(e => e.IsEnabled).HasColumnName("is_enabled").IsRequired();
                entity.HasIndex(e => e.PoolId).HasDatabaseName("idx_tse_resource_pool_rules_pool_id");
            });

            builder.Entity<TseIncident>(entity =>
            {
                entity.ToTable("tse_incidents");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.DeviceId).HasColumnName("device_id");
                entity.Property(e => e.Title).HasColumnName("title").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Description).HasColumnName("description").IsRequired().HasMaxLength(4000);
                entity.Property(e => e.Severity).HasColumnName("severity").IsRequired().HasMaxLength(16);
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(24);
                entity.Property(e => e.DetectedAt).HasColumnName("detected_at").IsRequired();
                entity.Property(e => e.ResolvedAt).HasColumnName("resolved_at");
                entity.Property(e => e.Resolution).HasColumnName("resolution").HasMaxLength(4000);
                entity.Property(e => e.CreatedBy).HasColumnName("created_by").HasMaxLength(450);
                entity.Property(e => e.UpdatedBy).HasColumnName("updated_by").HasMaxLength(450);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
                entity.HasIndex(e => new { e.TenantId, e.DetectedAt })
                    .HasDatabaseName("idx_tse_incidents_tenant_detected");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_tse_incidents_status");
                entity.HasIndex(e => e.Severity).HasDatabaseName("idx_tse_incidents_severity");
                entity.HasIndex(e => e.DeviceId).HasDatabaseName("idx_tse_incidents_device_id");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Device)
                    .WithMany()
                    .HasForeignKey(e => e.DeviceId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasMany(e => e.Logs)
                    .WithOne(l => l.Incident)
                    .HasForeignKey(l => l.IncidentId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany(e => e.Actions)
                    .WithOne(a => a.Incident)
                    .HasForeignKey(a => a.IncidentId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseIncidentLog>(entity =>
            {
                entity.ToTable("tse_incident_logs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.IncidentId).HasColumnName("incident_id").IsRequired();
                entity.Property(e => e.EventType).HasColumnName("event_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Message).HasColumnName("message").IsRequired().HasMaxLength(2000);
                entity.Property(e => e.ActorUserId).HasColumnName("actor_user_id").HasMaxLength(450);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.HasIndex(e => e.IncidentId).HasDatabaseName("idx_tse_incident_logs_incident_id");
            });

            builder.Entity<TseIncidentAction>(entity =>
            {
                entity.ToTable("tse_incident_actions");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.IncidentId).HasColumnName("incident_id").IsRequired();
                entity.Property(e => e.ActionType).HasColumnName("action_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Description).HasColumnName("description").IsRequired().HasMaxLength(2000);
                entity.Property(e => e.PerformedBy).HasColumnName("performed_by").HasMaxLength(450);
                entity.Property(e => e.PerformedAt).HasColumnName("performed_at").IsRequired();
                entity.Property(e => e.IsCompleted).HasColumnName("is_completed").IsRequired();
                entity.HasIndex(e => e.IncidentId).HasDatabaseName("idx_tse_incident_actions_incident_id");
            });

            builder.Entity<TseDrRunbook>(entity =>
            {
                entity.ToTable("tse_dr_runbooks");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Scenario).HasColumnName("scenario").IsRequired().HasMaxLength(32);
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(24);
                entity.Property(e => e.EstimatedRtoMinutes).HasColumnName("estimated_rto_minutes").IsRequired();
                entity.Property(e => e.ActualRtoMinutes).HasColumnName("actual_rto_minutes").IsRequired();
                entity.Property(e => e.IsDrill).HasColumnName("is_drill").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
                entity.Property(e => e.LastTestedAt).HasColumnName("last_tested_at");
                entity.Property(e => e.StartedAt).HasColumnName("started_at");
                entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
                entity.Property(e => e.CreatedBy).HasColumnName("created_by").HasMaxLength(450);
                entity.Property(e => e.Summary).HasColumnName("summary").HasMaxLength(2000);
                entity.HasIndex(e => new { e.TenantId, e.CreatedAt })
                    .HasDatabaseName("idx_tse_dr_runbooks_tenant_created");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_tse_dr_runbooks_status");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany(e => e.Steps)
                    .WithOne(s => s.Runbook)
                    .HasForeignKey(s => s.RunbookId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseDrStep>(entity =>
            {
                entity.ToTable("tse_dr_steps");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.RunbookId).HasColumnName("runbook_id").IsRequired();
                entity.Property(e => e.Order).HasColumnName("step_order").IsRequired();
                entity.Property(e => e.Action).HasColumnName("action").IsRequired().HasMaxLength(128);
                entity.Property(e => e.Description).HasColumnName("description").IsRequired().HasMaxLength(2000);
                entity.Property(e => e.IsAutomated).HasColumnName("is_automated").IsRequired();
                entity.Property(e => e.IsCompleted).HasColumnName("is_completed").IsRequired();
                entity.Property(e => e.StartedAt).HasColumnName("started_at");
                entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
                entity.Property(e => e.Result).HasColumnName("result").HasMaxLength(2000);
                entity.Property(e => e.Error).HasColumnName("error").HasMaxLength(2000);
                entity.HasIndex(e => e.RunbookId).HasDatabaseName("idx_tse_dr_steps_runbook_id");
            });

            builder.Entity<TseScalingPolicy>(entity =>
            {
                entity.ToTable("tse_scaling_policies");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.Enabled).HasColumnName("enabled").IsRequired();
                entity.Property(e => e.MinDevices).HasColumnName("min_devices").IsRequired();
                entity.Property(e => e.MaxDevices).HasColumnName("max_devices").IsRequired();
                entity.Property(e => e.TargetTransactionsPerDevice).HasColumnName("target_transactions_per_device").IsRequired();
                entity.Property(e => e.ScaleUpThreshold).HasColumnName("scale_up_threshold").IsRequired();
                entity.Property(e => e.ScaleDownThreshold).HasColumnName("scale_down_threshold").IsRequired();
                entity.Property(e => e.CooldownMinutes).HasColumnName("cooldown_minutes").IsRequired();
                entity.Property(e => e.AutoProvision).HasColumnName("auto_provision").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
                entity.Property(e => e.UpdatedBy).HasColumnName("updated_by").HasMaxLength(450);
                entity.HasIndex(e => e.TenantId).IsUnique().HasDatabaseName("idx_tse_scaling_policies_tenant");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseScalingHistoryEntry>(entity =>
            {
                entity.ToTable("tse_scaling_history");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.EvaluatedAt).HasColumnName("evaluated_at").IsRequired();
                entity.Property(e => e.Action).HasColumnName("action").IsRequired().HasMaxLength(32);
                entity.Property(e => e.FromDevices).HasColumnName("from_devices").IsRequired();
                entity.Property(e => e.ToDevices).HasColumnName("to_devices").IsRequired();
                entity.Property(e => e.LoadPercent).HasColumnName("load_percent").IsRequired();
                entity.Property(e => e.Applied).HasColumnName("applied").IsRequired();
                entity.Property(e => e.SimulationOnly).HasColumnName("simulation_only").IsRequired();
                entity.Property(e => e.Reason).HasColumnName("reason").IsRequired().HasMaxLength(1000);
                entity.Property(e => e.ActorUserId).HasColumnName("actor_user_id").HasMaxLength(450);
                entity.HasIndex(e => new { e.TenantId, e.EvaluatedAt })
                    .HasDatabaseName("idx_tse_scaling_history_tenant_evaluated");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseGatewayConfig>(entity =>
            {
                entity.ToTable("tse_gateway_configs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Strategy).HasColumnName("strategy").IsRequired().HasMaxLength(32);
                entity.Property(e => e.HealthCheckIntervalSeconds).HasColumnName("health_check_interval_seconds").IsRequired();
                entity.Property(e => e.TimeoutMs).HasColumnName("timeout_ms").IsRequired();
                entity.Property(e => e.RetryCount).HasColumnName("retry_count").IsRequired();
                entity.Property(e => e.Enabled).HasColumnName("enabled").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
                entity.Property(e => e.UpdatedBy).HasColumnName("updated_by").HasMaxLength(450);
                entity.HasMany(e => e.Endpoints)
                    .WithOne(e => e.Config)
                    .HasForeignKey(e => e.ConfigId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseGatewayEndpoint>(entity =>
            {
                entity.ToTable("tse_gateway_endpoints");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ConfigId).HasColumnName("config_id").IsRequired();
                entity.Property(e => e.Provider).HasColumnName("provider").IsRequired().HasMaxLength(32);
                entity.Property(e => e.EndpointUrl).HasColumnName("endpoint_url").IsRequired().HasMaxLength(512);
                entity.Property(e => e.Weight).HasColumnName("weight").IsRequired();
                entity.Property(e => e.Enabled).HasColumnName("enabled").IsRequired();
                entity.Property(e => e.SortOrder).HasColumnName("sort_order").IsRequired();
                entity.HasIndex(e => e.ConfigId).HasDatabaseName("idx_tse_gateway_endpoints_config");
                entity.HasIndex(e => new { e.ConfigId, e.Provider }).HasDatabaseName("idx_tse_gateway_endpoints_config_provider");
            });

            builder.Entity<TseAnomaly>(entity =>
            {
                entity.ToTable("tse_anomalies");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.DeviceId).HasColumnName("device_id");
                entity.Property(e => e.MetricName).HasColumnName("metric_name").IsRequired().HasMaxLength(64);
                entity.Property(e => e.CurrentValue).HasColumnName("current_value").IsRequired();
                entity.Property(e => e.ExpectedValue).HasColumnName("expected_value").IsRequired();
                entity.Property(e => e.DeviationPercent).HasColumnName("deviation_percent").IsRequired();
                entity.Property(e => e.Severity).HasColumnName("severity").IsRequired().HasMaxLength(16);
                entity.Property(e => e.Description).HasColumnName("description").IsRequired().HasMaxLength(1000);
                entity.Property(e => e.SuggestedAction).HasColumnName("suggested_action").HasMaxLength(500);
                entity.Property(e => e.DetectedAt).HasColumnName("detected_at").IsRequired();
                entity.Property(e => e.IsResolved).HasColumnName("is_resolved").IsRequired();
                entity.Property(e => e.ResolvedAt).HasColumnName("resolved_at");
                entity.Property(e => e.ResolvedBy).HasColumnName("resolved_by").HasMaxLength(450);
                entity.HasIndex(e => new { e.TenantId, e.DetectedAt }).HasDatabaseName("idx_tse_anomalies_tenant_detected");
                entity.HasIndex(e => new { e.TenantId, e.IsResolved, e.Severity })
                    .HasDatabaseName("idx_tse_anomalies_tenant_open_severity");
                entity.HasIndex(e => new { e.TenantId, e.MetricName, e.DeviceId, e.IsResolved })
                    .HasDatabaseName("idx_tse_anomalies_dedup");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Device)
                    .WithMany()
                    .HasForeignKey(e => e.DeviceId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<TseWebhookRegistration>(entity =>
            {
                entity.ToTable("tse_webhooks");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.Url).HasColumnName("url").IsRequired().HasMaxLength(1024);
                entity.Property(e => e.EventsCsv).HasColumnName("events").IsRequired().HasMaxLength(512);
                entity.Property(e => e.Secret).HasColumnName("secret").HasMaxLength(256);
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(24);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
                entity.Property(e => e.CreatedBy).HasColumnName("created_by").HasMaxLength(450);
                entity.Property(e => e.LastDeliveryAt).HasColumnName("last_delivery_at");
                entity.Property(e => e.LastDeliverySuccess).HasColumnName("last_delivery_success");
                entity.Property(e => e.ConsecutiveFailures).HasColumnName("consecutive_failures").IsRequired();
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_tse_webhooks_tenant");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany(e => e.Deliveries)
                    .WithOne(d => d.Webhook)
                    .HasForeignKey(d => d.WebhookId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseWebhookDelivery>(entity =>
            {
                entity.ToTable("tse_webhook_deliveries");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.WebhookId).HasColumnName("webhook_id").IsRequired();
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.EventId).HasColumnName("event_id").IsRequired();
                entity.Property(e => e.EventType).HasColumnName("event_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.OccurredAt).HasColumnName("occurred_at").IsRequired();
                entity.Property(e => e.DeliveredAt).HasColumnName("delivered_at").IsRequired();
                entity.Property(e => e.Success).HasColumnName("success").IsRequired();
                entity.Property(e => e.HttpStatus).HasColumnName("http_status");
                entity.Property(e => e.ResponseSnippet).HasColumnName("response_snippet").HasMaxLength(1000);
                entity.Property(e => e.PayloadJson).HasColumnName("payload_json").IsRequired().HasMaxLength(2000);
                entity.HasIndex(e => new { e.WebhookId, e.DeliveredAt })
                    .HasDatabaseName("idx_tse_webhook_deliveries_webhook_delivered");
            });

            builder.Entity<TseBlockchainLedgerState>(entity =>
            {
                entity.ToTable("tse_blockchain_ledger_state");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.CurrentBlockNumber).HasColumnName("current_block_number").IsRequired();
                entity.Property(e => e.TipBlockHash).HasColumnName("tip_block_hash").IsRequired().HasMaxLength(128);
                entity.Property(e => e.NetworkName).HasColumnName("network_name").IsRequired().HasMaxLength(64);
                entity.Property(e => e.IsConnected).HasColumnName("is_connected").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
                entity.Property(e => e.TotalTransactions).HasColumnName("total_transactions").IsRequired();
            });

            builder.Entity<TseBlockchainRecord>(entity =>
            {
                entity.ToTable("tse_blockchain_records");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.SourceType).HasColumnName("source_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.SourceId).HasColumnName("source_id");
                entity.Property(e => e.TransactionHash).HasColumnName("transaction_hash").IsRequired().HasMaxLength(128);
                entity.Property(e => e.BlockHash).HasColumnName("block_hash").IsRequired().HasMaxLength(128);
                entity.Property(e => e.BlockNumber).HasColumnName("block_number").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.SignatureHash).HasColumnName("signature_hash").IsRequired().HasMaxLength(128);
                entity.Property(e => e.SignaturePreview).HasColumnName("signature_preview").HasMaxLength(64);
                entity.Property(e => e.IsVerified).HasColumnName("is_verified").IsRequired();
                entity.Property(e => e.VerifiedAt).HasColumnName("verified_at");
                entity.Property(e => e.IsSimulated).HasColumnName("is_simulated").IsRequired();
                entity.Property(e => e.NetworkName).HasColumnName("network_name").IsRequired().HasMaxLength(64);
                entity.HasIndex(e => new { e.TenantId, e.CreatedAt })
                    .HasDatabaseName("idx_tse_blockchain_records_tenant_created");
                entity.HasIndex(e => new { e.TenantId, e.SignatureHash })
                    .IsUnique()
                    .HasDatabaseName("idx_tse_blockchain_records_tenant_sig");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseTrainingProgress>(entity =>
            {
                entity.ToTable("tse_training_progress");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.ModuleId).HasColumnName("module_id").IsRequired().HasMaxLength(64);
                entity.Property(e => e.IsStarted).HasColumnName("is_started").IsRequired();
                entity.Property(e => e.IsCompleted).HasColumnName("is_completed").IsRequired();
                entity.Property(e => e.StartedAt).HasColumnName("started_at");
                entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
                entity.HasIndex(e => new { e.UserId, e.ModuleId })
                    .IsUnique()
                    .HasDatabaseName("idx_tse_training_progress_user_module");
            });

            builder.Entity<TseRecommendation>(entity =>
            {
                entity.ToTable("tse_recommendations");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Category).HasColumnName("category").IsRequired().HasMaxLength(32);
                entity.Property(e => e.Title).HasColumnName("title").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Description).HasColumnName("description").IsRequired().HasMaxLength(2000);
                entity.Property(e => e.Impact).HasColumnName("impact").IsRequired().HasMaxLength(16);
                entity.Property(e => e.EstimatedSavings).HasColumnName("estimated_savings").IsRequired();
                entity.Property(e => e.EffortScore).HasColumnName("effort_score").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
                entity.Property(e => e.IsApplied).HasColumnName("is_applied").IsRequired();
                entity.Property(e => e.AppliedAt).HasColumnName("applied_at");
                entity.Property(e => e.AppliedBy).HasColumnName("applied_by").HasMaxLength(450);
                entity.Property(e => e.IsDismissed).HasColumnName("is_dismissed").IsRequired();
                entity.Property(e => e.DismissedAt).HasColumnName("dismissed_at");
                entity.Property(e => e.DismissedBy).HasColumnName("dismissed_by").HasMaxLength(450);
                entity.Property(e => e.Rating).HasColumnName("rating").IsRequired();
                entity.Property(e => e.RatedAt).HasColumnName("rated_at");
                entity.Property(e => e.RatedBy).HasColumnName("rated_by").HasMaxLength(450);
                entity.HasIndex(e => new { e.TenantId, e.CreatedAt })
                    .HasDatabaseName("idx_tse_recommendations_tenant_created");
                entity.HasIndex(e => new { e.TenantId, e.Code, e.IsApplied, e.IsDismissed })
                    .HasDatabaseName("idx_tse_recommendations_tenant_open_code");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseUpdateState>(entity =>
            {
                entity.ToTable("tse_update_states");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.UpdateType).HasColumnName("update_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.CurrentVersion).HasColumnName("current_version").IsRequired().HasMaxLength(64);
                entity.Property(e => e.LastCheckedAt).HasColumnName("last_checked_at");
                entity.Property(e => e.LastAppliedAt).HasColumnName("last_applied_at");
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
                entity.HasIndex(e => new { e.TenantId, e.UpdateType })
                    .IsUnique()
                    .HasDatabaseName("idx_tse_update_states_tenant_type");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseUpdateHistoryEntry>(entity =>
            {
                entity.ToTable("tse_update_history");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.UpdateType).HasColumnName("update_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Description).HasColumnName("description").IsRequired().HasMaxLength(2000);
                entity.Property(e => e.RiskLevel).HasColumnName("risk_level").IsRequired().HasMaxLength(16);
                entity.Property(e => e.FromVersion).HasColumnName("from_version").IsRequired().HasMaxLength(64);
                entity.Property(e => e.ToVersion).HasColumnName("to_version").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(24);
                entity.Property(e => e.ZeroDowntime).HasColumnName("zero_downtime").IsRequired();
                entity.Property(e => e.DevicesTouched).HasColumnName("devices_touched").IsRequired();
                entity.Property(e => e.StartedAt).HasColumnName("started_at").IsRequired();
                entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
                entity.Property(e => e.AppliedBy).HasColumnName("applied_by").HasMaxLength(450);
                entity.Property(e => e.Message).HasColumnName("message").HasMaxLength(2000);
                entity.HasIndex(e => new { e.TenantId, e.StartedAt })
                    .HasDatabaseName("idx_tse_update_history_tenant_started");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseHealingConfiguration>(entity =>
            {
                entity.ToTable("tse_healing_configurations");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.Enabled).HasColumnName("enabled").IsRequired();
                entity.Property(e => e.MaxAutoHealAttempts).HasColumnName("max_auto_heal_attempts").IsRequired();
                entity.Property(e => e.CooldownMinutes).HasColumnName("cooldown_minutes").IsRequired();
                entity.Property(e => e.NotifyOnHeal).HasColumnName("notify_on_heal").IsRequired();
                entity.Property(e => e.AllowAutoFailover).HasColumnName("allow_auto_failover").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
                entity.Property(e => e.UpdatedBy).HasColumnName("updated_by").HasMaxLength(450);
                entity.HasIndex(e => e.TenantId)
                    .IsUnique()
                    .HasDatabaseName("idx_tse_healing_configurations_tenant");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany(e => e.Rules)
                    .WithOne(r => r.Configuration)
                    .HasForeignKey(r => r.ConfigurationId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseHealingRule>(entity =>
            {
                entity.ToTable("tse_healing_rules");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ConfigurationId).HasColumnName("configuration_id").IsRequired();
                entity.Property(e => e.Condition).HasColumnName("condition").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Action).HasColumnName("action").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Priority).HasColumnName("priority").IsRequired();
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(24);
                entity.Property(e => e.LastTriggeredAt).HasColumnName("last_triggered_at");
                entity.HasIndex(e => e.ConfigurationId)
                    .HasDatabaseName("idx_tse_healing_rules_config");
            });

            builder.Entity<TseHealingHistoryEntry>(entity =>
            {
                entity.ToTable("tse_healing_history");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.DeviceId).HasColumnName("device_id").IsRequired();
                entity.Property(e => e.Condition).HasColumnName("condition").HasMaxLength(64);
                entity.Property(e => e.Action).HasColumnName("action").HasMaxLength(64);
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(24);
                entity.Property(e => e.Applied).HasColumnName("applied").IsRequired();
                entity.Property(e => e.HealthScoreBefore).HasColumnName("health_score_before").IsRequired();
                entity.Property(e => e.HealthScoreAfter).HasColumnName("health_score_after");
                entity.Property(e => e.Message).HasColumnName("message").HasMaxLength(2000);
                entity.Property(e => e.StartedAt).HasColumnName("started_at").IsRequired();
                entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
                entity.Property(e => e.ActorUserId).HasColumnName("actor_user_id").HasMaxLength(450);
                entity.HasIndex(e => new { e.TenantId, e.StartedAt })
                    .HasDatabaseName("idx_tse_healing_history_tenant_started");
                entity.HasIndex(e => new { e.DeviceId, e.StartedAt })
                    .HasDatabaseName("idx_tse_healing_history_device_started");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Device)
                    .WithMany()
                    .HasForeignKey(e => e.DeviceId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseKnowledgeArticle>(entity =>
            {
                entity.ToTable("tse_knowledge_articles");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Slug).HasColumnName("slug").IsRequired().HasMaxLength(128);
                entity.Property(e => e.Title).HasColumnName("title").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Description).HasColumnName("description").IsRequired().HasMaxLength(500);
                entity.Property(e => e.Body).HasColumnName("body").IsRequired().HasMaxLength(8000);
                entity.Property(e => e.Category).HasColumnName("category").IsRequired().HasMaxLength(64);
                entity.Property(e => e.IsFaq).HasColumnName("is_faq").IsRequired();
                entity.Property(e => e.ViewCount).HasColumnName("view_count").IsRequired();
                entity.Property(e => e.RatingSum).HasColumnName("rating_sum").IsRequired();
                entity.Property(e => e.RatingCount).HasColumnName("rating_count").IsRequired();
                entity.Property(e => e.SortOrder).HasColumnName("sort_order").IsRequired();
                entity.Property(e => e.IsPublished).HasColumnName("is_published").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
                entity.HasIndex(e => e.Slug)
                    .IsUnique()
                    .HasDatabaseName("idx_tse_knowledge_articles_slug");
                entity.HasIndex(e => new { e.IsPublished, e.IsFaq, e.ViewCount })
                    .HasDatabaseName("idx_tse_knowledge_articles_published_faq_views");
            });

            builder.Entity<TseKnowledgeFeedback>(entity =>
            {
                entity.ToTable("tse_knowledge_feedback");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ArticleId).HasColumnName("article_id").IsRequired();
                entity.Property(e => e.Rating).HasColumnName("rating").IsRequired();
                entity.Property(e => e.ActorUserId).HasColumnName("actor_user_id").HasMaxLength(450);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.HasIndex(e => e.ArticleId)
                    .HasDatabaseName("idx_tse_knowledge_feedback_article");
                entity.HasOne(e => e.Article)
                    .WithMany(a => a.Feedback)
                    .HasForeignKey(e => e.ArticleId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<OperationLog>(entity =>
            {
                entity.ToTable("operation_logs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.OperationType).HasColumnName("operation_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.EntityType).HasColumnName("entity_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.EntityId).HasColumnName("entity_id").IsRequired().HasMaxLength(128);
                entity.Property(e => e.BeforeState).HasColumnName("before_state").HasColumnType("jsonb");
                entity.Property(e => e.AfterState).HasColumnName("after_state").HasColumnType("jsonb");
                entity.Property(e => e.IsUndone).HasColumnName("is_undone").IsRequired();
                entity.Property(e => e.UndoneBy).HasColumnName("undone_by").HasMaxLength(450);
                entity.Property(e => e.UndoneAt).HasColumnName("undone_at");
                entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(500);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.IpAddress).HasColumnName("ip_address").HasMaxLength(64);
                entity.Property(e => e.UserAgent).HasColumnName("user_agent").HasMaxLength(512);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_operation_logs_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.CreatedAt }).HasDatabaseName("idx_operation_logs_tenant_created");
                entity.HasIndex(e => new { e.TenantId, e.OperationType }).HasDatabaseName("idx_operation_logs_tenant_type");
                entity.HasIndex(e => new { e.TenantId, e.IsUndone }).HasDatabaseName("idx_operation_logs_tenant_undone");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<GracePeriodPending>(entity =>
            {
                entity.ToTable("grace_period_pendings");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.ActionKind).HasColumnName("action_kind").IsRequired().HasMaxLength(64);
                entity.Property(e => e.EntityType).HasColumnName("entity_type").IsRequired().HasMaxLength(64);
                entity.Property(e => e.EntityId).HasColumnName("entity_id").IsRequired().HasMaxLength(128);
                entity.Property(e => e.Payload).HasColumnName("payload").HasColumnType("jsonb");
                entity.Property(e => e.CreatedBy).HasColumnName("created_by").IsRequired().HasMaxLength(450);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.ExpiresAt).HasColumnName("expires_at").IsRequired();
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(16);
                entity.Property(e => e.CancelledBy).HasColumnName("cancelled_by").HasMaxLength(450);
                entity.Property(e => e.CancelledAt).HasColumnName("cancelled_at");
                entity.Property(e => e.ExecutedAt).HasColumnName("executed_at");
                entity.Property(e => e.ErrorMessage).HasColumnName("error_message").HasMaxLength(1000);
                entity.Property(e => e.OperationLogId).HasColumnName("operation_log_id");
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_grace_period_pendings_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.Status, e.ExpiresAt })
                    .HasDatabaseName("idx_grace_period_pendings_tenant_status_expires");
                entity.HasIndex(e => new { e.TenantId, e.ActionKind, e.EntityId, e.Status })
                    .HasDatabaseName("idx_grace_period_pendings_tenant_action_entity_status");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<PermissionPackage>(entity =>
            {
                entity.ToTable("permission_packages");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Slug).HasColumnName("slug").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Description).HasColumnName("description").HasMaxLength(500);
                entity.Property(e => e.IsSystem).HasColumnName("is_system").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
                entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id").HasMaxLength(450);
                entity.HasIndex(e => e.Slug).IsUnique().HasDatabaseName("ux_permission_packages_slug");
                entity.HasMany(e => e.Keys)
                    .WithOne(k => k.Package)
                    .HasForeignKey(k => k.PackageId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany(e => e.RoleAssignments)
                    .WithOne(a => a.Package)
                    .HasForeignKey(a => a.PackageId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<PermissionPackageKey>(entity =>
            {
                entity.ToTable("permission_package_keys");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.PackageId).HasColumnName("package_id").IsRequired();
                entity.Property(e => e.Permission).HasColumnName("permission").IsRequired().HasMaxLength(128);
                entity.HasIndex(e => e.PackageId).HasDatabaseName("idx_permission_package_keys_package_id");
                entity.HasIndex(e => new { e.PackageId, e.Permission })
                    .IsUnique()
                    .HasDatabaseName("ux_permission_package_keys_package_permission");
            });

            builder.Entity<RolePermissionPackage>(entity =>
            {
                entity.ToTable("role_permission_packages");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.RoleId).HasColumnName("role_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.PackageId).HasColumnName("package_id").IsRequired();
                entity.Property(e => e.AssignedAt).HasColumnName("assigned_at").IsRequired();
                entity.Property(e => e.AssignedByUserId).HasColumnName("assigned_by_user_id").HasMaxLength(450);
                entity.HasIndex(e => e.PackageId).HasDatabaseName("idx_role_permission_packages_package_id");
                entity.HasIndex(e => new { e.RoleId, e.PackageId })
                    .IsUnique()
                    .HasDatabaseName("ux_role_permission_packages_role_package");
            });

            builder.Entity<PermissionConfigBackup>(entity =>
            {
                entity.ToTable("permission_config_backups");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(500);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id").HasMaxLength(450);
                entity.Property(e => e.Trigger).HasColumnName("trigger").IsRequired().HasMaxLength(32);
                entity.Property(e => e.PayloadJson).HasColumnName("payload_json").HasColumnType("jsonb").IsRequired();
                entity.Property(e => e.PayloadHash).HasColumnName("payload_hash").IsRequired().HasMaxLength(64);
                entity.Property(e => e.SchemaVersion).HasColumnName("schema_version").IsRequired();
                entity.HasIndex(e => e.CreatedAt).HasDatabaseName("idx_permission_config_backups_created_at");
            });

            builder.Entity<PermissionUsageDaily>(entity =>
            {
                entity.ToTable("permission_usage_daily");
                entity.HasKey(e => e.Date);
                entity.Property(e => e.Date).HasColumnName("date");
                entity.Property(e => e.TotalUsers).HasColumnName("total_users").IsRequired();
                entity.Property(e => e.PayloadJson).HasColumnName("payload_json").HasColumnType("jsonb").IsRequired();
            });

            builder.Entity<PermissionConfigBackupSettings>(entity =>
            {
                entity.ToTable("permission_config_backup_settings");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AutoBackupBeforeChanges).HasColumnName("auto_backup_before_changes").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
            });

            builder.Entity<UserUsernameHistory>(entity =>
            {
                entity.ToTable("user_username_history");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.OldUsername).HasColumnName("old_username").HasMaxLength(50);
                entity.Property(e => e.NewUsername).HasColumnName("new_username").IsRequired().HasMaxLength(50);
                entity.Property(e => e.ChangedByUserId).HasColumnName("changed_by_user_id").HasMaxLength(450);
                entity.Property(e => e.ChangedAtUtc).HasColumnName("changed_at_utc").IsRequired();
                entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(500);

                entity.HasIndex(e => e.UserId);
                entity.HasIndex(e => e.ChangedAtUtc);
                entity.HasIndex(e => new { e.UserId, e.ChangedAtUtc });

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.ChangedByUser)
                    .WithMany()
                    .HasForeignKey(e => e.ChangedByUserId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            // Product configuration - RKSV uyumlu güncellenmiş yapı
            builder.Entity<Product>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
                entity.Property(e => e.NameDe).HasColumnName("name_de").HasMaxLength(200);
                entity.Property(e => e.NameEn).HasColumnName("name_en").HasMaxLength(200);
                entity.Property(e => e.NameTr).HasColumnName("name_tr").HasMaxLength(200);
                entity.Property(e => e.Description).HasColumnType("text");
                entity.Property(e => e.DescriptionDe).HasColumnName("description_de").HasColumnType("text");
                entity.Property(e => e.DescriptionEn).HasColumnName("description_en").HasColumnType("text");
                entity.Property(e => e.DescriptionTr).HasColumnName("description_tr").HasColumnType("text");
                entity.Property(e => e.Price).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Cost).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxRate).HasColumnType("decimal(5,2)");
                entity.Property(e => e.TaxType).IsRequired(); // Map to integer column
                entity.Property(e => e.TaxGroupId).HasColumnName("tax_group_id").HasColumnType("uuid").IsRequired();
                entity.Property(e => e.Category).HasMaxLength(100);
                entity.Property(e => e.CategoryId).HasColumnName("category_id").HasColumnType("uuid").IsRequired();
                entity.Property(e => e.ImageUrl).HasMaxLength(500);
                entity.Property(e => e.StockQuantity).IsRequired();
                entity.Property(e => e.MinStockLevel).IsRequired();
                entity.Property(e => e.MaxStockLevel).HasColumnName("max_stock_level");
                entity.Property(e => e.Unit).HasMaxLength(20);
                entity.Property(e => e.DurationMinutes).HasColumnName("duration_minutes");
                entity.Property(e => e.StaffId).HasColumnName("staff_id").HasMaxLength(450);
                entity.Property(e => e.ImeiTracked).HasColumnName("imei_tracked").HasDefaultValue(false);
                entity.Property(e => e.IsTicket).HasColumnName("is_ticket").HasDefaultValue(false);
                entity.Property(e => e.RequiresPrescription)
                    .HasColumnName("requires_prescription")
                    .HasDefaultValue(false);
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.Property(e => e.UpdatedAt).IsRequired();
                entity.Property(e => e.CreatedBy).HasMaxLength(100);
                entity.Property(e => e.UpdatedBy).HasMaxLength(100);
                entity.Property(e => e.IsActive).IsRequired();
                entity.Property(e => e.IsSellableAddOn).HasColumnName("is_sellable_addon").HasDefaultValue(false);
                entity.Property(e => e.Version).HasColumnName("version").HasDefaultValue(1);
                entity.Property(e => e.OriginalProductId).HasColumnName("original_product_id");
                entity.Property(e => e.ArchivedAt).HasColumnName("archived_at");

                entity.HasOne(p => p.TaxGroup)
                    .WithMany()
                    .HasForeignKey(p => p.TaxGroupId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .IsRequired();

                entity.HasOne(p => p.OriginalProduct)
                    .WithMany()
                    .HasForeignKey(p => p.OriginalProductId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Indexes
                entity.HasIndex(e => e.Name);
                entity.HasIndex(e => e.Category);
                entity.HasIndex(e => e.TaxType);
                entity.HasIndex(e => e.CategoryId);
                entity.HasIndex(e => e.TaxGroupId);
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => new { e.TenantId, e.StaffId })
                    .HasDatabaseName("idx_products_tenant_staff_id")
                    .HasFilter("staff_id IS NOT NULL");
                entity.HasIndex(e => e.ImeiTracked)
                    .HasDatabaseName("idx_products_imei_tracked")
                    .HasFilter("imei_tracked = TRUE");
                entity.HasIndex(e => e.IsTicket)
                    .HasDatabaseName("idx_products_is_ticket")
                    .HasFilter("is_ticket = TRUE");
                entity.HasIndex(e => e.OriginalProductId);
                entity.HasIndex(e => new { e.TenantId, e.OriginalProductId, e.Version });
                // Tenant-scoped name lookup (CategoryId+TenantId already covered by composite FK index).
                entity.HasIndex(e => new { e.TenantId, e.Name })
                    .HasDatabaseName("idx_products_tenant_name");
                entity.Property(e => e.Barcode)
                    .HasMaxLength(64)
                    .IsRequired(false);
                entity.HasIndex(e => new { e.TenantId, e.Barcode })
                    .IsUnique()
                    .HasFilter("barcode IS NOT NULL");

                // Composite FK: product category must belong to the same tenant
                entity.HasOne(p => p.CategoryNavigation)
                      .WithMany(c => c.Products)
                      .HasForeignKey(p => new { p.CategoryId, p.TenantId })
                      .HasPrincipalKey(c => new { c.Id, c.TenantId })
                      .OnDelete(DeleteBehavior.Restrict)
                      .IsRequired();

                // Enables composite FKs from modifier join tables (id + tenant must match parent rows).
                entity.HasAlternateKey(e => new { e.Id, e.TenantId });

                // Constraints
                entity.ToTable("products", t =>
                {
                    t.HasCheckConstraint("CK_products_price_positive", "price >= 0");
                    t.HasCheckConstraint("CK_products_stock_quantity_non_negative", "stock_quantity >= 0");
                    t.HasCheckConstraint("CK_products_min_stock_level_non_negative", "min_stock_level >= 0");
                    t.HasCheckConstraint("CK_products_cost_non_negative", "cost >= 0");
                    t.HasCheckConstraint("CK_products_tax_rate_range", "tax_rate >= 0 AND tax_rate <= 100");
                    t.HasCheckConstraint(
                        "CK_products_duration_minutes_range",
                        "duration_minutes IS NULL OR (duration_minutes >= 1 AND duration_minutes <= 1440)");
                });
            });

            // Customer configuration - Sadece mevcut sütunlar
            builder.Entity<Customer>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
                entity.Property(e => e.CustomerNumber).HasMaxLength(20);
                entity.Property(e => e.Email).HasMaxLength(100);
                entity.Property(e => e.Phone).HasMaxLength(20);
                entity.Property(e => e.Address).HasMaxLength(200);
                entity.Property(e => e.TaxNumber).HasMaxLength(20);
                entity.Property(e => e.Notes).HasMaxLength(500);
                entity.Property(e => e.PetData)
                    .HasColumnName("clinical_data")
                    .HasColumnType("jsonb")
                    .HasConversion(
                        value => CustomerClinicalDataJson.Serialize(value),
                        value => CustomerClinicalDataJson.Deserialize(value),
                        JsonCollectionComparer<CustomerPetData>());
                entity.Property(e => e.AddressData)
                    .HasColumnName("address_data")
                    .HasColumnType("jsonb")
                    .HasConversion(
                        value => value == null ? null : JsonSerializer.Serialize(value),
                        value => string.IsNullOrWhiteSpace(value)
                            ? null
                            : JsonSerializer.Deserialize<CustomerAddressData>(value),
                        JsonCollectionComparer<CustomerAddressData>());
                entity.Property(e => e.ApplicationUserId).HasMaxLength(450).IsRequired(false);
                entity.Property(e => e.IsSystem).HasColumnName("is_system").HasDefaultValue(false);

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Per-tenant uniqueness (filtered to avoid empty-string collisions; mirrors Wave3A barcode index).
                entity.HasIndex(e => new { e.TenantId, e.CustomerNumber })
                    .IsUnique()
                    .HasFilter("customer_number <> ''");
                entity.HasIndex(e => new { e.TenantId, e.Email })
                    .IsUnique()
                    .HasFilter("email <> ''");
                entity.HasIndex(e => new { e.TenantId, e.TaxNumber })
                    .IsUnique()
                    .HasFilter("tax_number <> ''");
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => e.ApplicationUserId);

                entity.HasOne(c => c.ApplicationUser)
                    .WithMany()
                    .HasForeignKey(c => c.ApplicationUserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // BenefitDefinition configuration
            builder.Entity<BenefitDefinition>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Code).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
                entity.Property(e => e.BenefitKind).IsRequired();
                entity.Property(e => e.PercentageValue).HasColumnType("decimal(5,2)");
                entity.Property(e => e.AllowanceScope).HasMaxLength(50);
                entity.Property(e => e.AllowanceCategoryId);
                entity.HasOne(e => e.AllowanceCategory)
                    .WithMany()
                    .HasForeignKey(e => e.AllowanceCategoryId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(e => e.Code).IsUnique();
            });

            builder.Entity<PaymentMethodDefinition>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.MetadataJson).HasColumnType("text");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.CashRegisterId).HasColumnName("cash_register_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(e => new { e.CashRegisterId, e.Code }).IsUnique();
                entity.HasIndex(e => new { e.TenantId, e.CashRegisterId, e.IsActive, e.DisplayOrder });
            });

            // BenefitDailyUsage configuration
            builder.Entity<BenefitDailyUsage>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.CustomerId).IsRequired();
                entity.Property(e => e.BenefitDefinitionId).IsRequired();
                entity.Property(e => e.UsageDate).IsRequired();
                entity.Property(e => e.QuantityUsed).IsRequired();
                entity.Property(e => e.Version).IsConcurrencyToken();
                entity.HasOne(e => e.Customer)
                    .WithMany()
                    .HasForeignKey(e => e.CustomerId)
                    .OnDelete(DeleteBehavior.Restrict);
                // Customer has a tenant query filter; optional navigation avoids EF filter-interaction warnings (FK column stays required).
                entity.Navigation(e => e.Customer).IsRequired(false);
                entity.HasOne(e => e.BenefitDefinition)
                    .WithMany()
                    .HasForeignKey(e => e.BenefitDefinitionId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => new { e.CustomerId, e.BenefitDefinitionId, e.UsageDate }).IsUnique();
            });

            // BenefitAssignment configuration
            builder.Entity<BenefitAssignment>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.BenefitDefinitionId).IsRequired();
                entity.Property(e => e.CustomerId).IsRequired();
                entity.Property(e => e.ValidFrom).IsRequired();
                entity.HasOne(e => e.BenefitDefinition)
                    .WithMany(b => b.Assignments)
                    .HasForeignKey(e => e.BenefitDefinitionId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Customer)
                    .WithMany(c => c.BenefitAssignments)
                    .HasForeignKey(e => e.CustomerId)
                    .OnDelete(DeleteBehavior.Restrict);
                // Customer has a tenant query filter; optional navigation avoids EF filter-interaction warnings (FK column stays required).
                entity.Navigation(e => e.Customer).IsRequired(false);
                entity.HasIndex(e => e.BenefitDefinitionId);
                entity.HasIndex(e => e.CustomerId);
                entity.HasIndex(e => new { e.CustomerId, e.ValidFrom, e.ValidTo });
            });

            // Invoice configuration - Sadece mevcut sütunlar
            builder.Entity<Invoice>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.Property(e => e.InvoiceNumber).IsRequired().HasMaxLength(Invoice.InvoiceNumberMaxLength);
                entity.Property(e => e.CustomerName).HasMaxLength(100);
                entity.Property(e => e.CustomerEmail).HasMaxLength(100);
                entity.Property(e => e.CustomerPhone).HasMaxLength(20);
                entity.Property(e => e.CustomerAddress).HasMaxLength(200);
                entity.Property(e => e.CustomerTaxNumber).HasMaxLength(20);
                entity.Property(e => e.CompanyName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.CompanyTaxNumber).IsRequired().HasMaxLength(20);
                entity.Property(e => e.CompanyAddress).IsRequired().HasMaxLength(200);
                entity.Property(e => e.CompanyPhone).HasMaxLength(20);
                entity.Property(e => e.CompanyEmail).HasMaxLength(100);
                entity.Property(e => e.CountryCodeAtIssue)
                    .HasColumnName("country_code_at_issue")
                    .HasMaxLength(2);
                entity.Property(e => e.VatRegimeAtIssue)
                    .HasColumnName("vat_regime_at_issue")
                    .HasConversion<string>()
                    .HasMaxLength(VatRegimeNames.MaxLength);
                entity.Property(e => e.EinvoiceValidationPassed)
                    .HasColumnName("einvoice_validation_passed");
                entity.Property(e => e.EinvoiceValidationRuleIds)
                    .HasColumnName("einvoice_validation_rule_ids")
                    .HasMaxLength(500);
                entity.Property(e => e.TseSignature).IsRequired().HasColumnType("text");
                entity.Property(e => e.JwsHeader).HasColumnType("text");
                entity.Property(e => e.JwsPayload).HasColumnType("text");
                entity.Property(e => e.JwsSignature).HasColumnType("text");
                entity.Property(e => e.StornoReasonText).HasColumnType("text");
                entity.Property(e => e.KassenId).IsRequired().HasMaxLength(50);
                entity.Property(e => e.CashRegisterId).IsRequired();
                entity.Property(e => e.PaymentReference).HasMaxLength(50);
                entity.Property(e => e.Subtotal).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.PaidAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.RemainingAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.InvoiceItems)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => v == null ? "[]" : v.RootElement.GetRawText(),
                        v => string.IsNullOrEmpty(v) ? JsonDocument.Parse("[]") : JsonDocument.Parse(v));
                entity.Property(e => e.TaxDetails)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => v.RootElement.GetRawText(),
                        v => string.IsNullOrEmpty(v) ? JsonDocument.Parse("{}") : JsonDocument.Parse(v));

                // B-tree uniqueness and GIN trigram search must be separate indexes.
                // A second fluent HasIndex(InvoiceNumber) merges into the first even with a different
                // database name, which PostgreSQL rejects as a UNIQUE GIN index.
                entity.HasIndex(e => e.InvoiceNumber)
                    .IsUnique()
                    .HasDatabaseName("ix_invoices_invoice_number");
                // entity.HasIndex(e => e.InvoiceDate); // Covered by composite index
                // entity.HasIndex(e => e.Status); // Covered by composite index
                // Dropped IX_invoices_TseSignature: B-tree cannot index full JWS strings (>2704 bytes per row in PostgreSQL).

                // Composite Indexes for Pagination
                entity.HasIndex(e => new { e.IsActive, e.InvoiceDate }); // Default ASC/ASC, checking descending support...
                // EF Core 7+ supports IsDescending on HasIndex(). 
                // However, simple HasIndex can be optimized later if syntax is complex. 
                // Let's use standard indexes first or raw SQL in migration.
                // Re-reading Plan: "invoices(is_active, invoice_date desc)"
                // Using .IsDescending(false, true)
                entity.HasIndex(e => new { e.IsActive, e.InvoiceDate }).IsDescending(false, true);
                entity.HasIndex(e => new { e.Status, e.InvoiceDate }).IsDescending(false, true);

                // GIN Indexes for ILIKE search (requires pg_trgm).
                // Named AddIndex keeps this index distinct from the unique b-tree above.
                var invoiceNumberTrgm = entity.Metadata.AddIndex(
                    [entity.Property(e => e.InvoiceNumber).Metadata],
                    "ix_invoices_invoice_number_trgm");
                invoiceNumberTrgm.IsUnique = false;
                invoiceNumberTrgm.SetMethod("GIN");
                invoiceNumberTrgm.SetOperators(new[] { "gin_trgm_ops" });
                entity.HasIndex(e => e.CustomerName)
                    .HasMethod("GIN")
                    .HasOperators("gin_trgm_ops")
                    .HasDatabaseName("ix_invoices_customer_name_trgm");
                entity.HasIndex(e => e.CompanyName)
                    .HasMethod("GIN")
                    .HasOperators("gin_trgm_ops")
                    .HasDatabaseName("ix_invoices_company_name_trgm");

                // Partial unique index: one Invoice per source payment (nulls allowed for manual invoices)
                entity.HasIndex(e => e.SourcePaymentId)
                    .IsUnique()
                    .HasFilter("\"SourcePaymentId\" IS NOT NULL");
            });

            // CashRegister configuration
            builder.Entity<CashRegister>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.RegisterNumber).IsRequired().HasMaxLength(20);
                entity.Property(e => e.Location).IsRequired().HasMaxLength(100);
                entity.Property(e => e.StartingBalance).HasColumnType("decimal(18,2)");
                entity.Property(e => e.CurrentBalance).HasColumnType("decimal(18,2)");
                entity.Property(e => e.LastBalanceUpdate).IsRequired();
                entity.Property(e => e.Status).IsRequired();
                entity.Property(e => e.CurrentUserId).HasMaxLength(450);
                entity.Property(e => e.AssignedUserId).HasMaxLength(450);
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.CurrentUser)
                    .WithMany(u => u.CashRegisters)
                    .HasForeignKey(e => e.CurrentUserId)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(e => e.AssignedUser)
                    .WithMany()
                    .HasForeignKey(e => e.AssignedUserId)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasIndex(e => new { e.TenantId, e.RegisterNumber }).IsUnique();
                entity.HasIndex(e => e.TenantId)
                    .IsUnique()
                    .HasFilter("\"is_default_for_tenant\" = true");
                entity.HasIndex(e => e.Status);
                entity.HasIndex(e => e.CurrentUserId);
                entity.HasIndex(e => e.AssignedUserId);
            });

            // CashRegisterTransaction configuration
            builder.Entity<CashRegisterTransaction>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.CashRegisterId).IsRequired().HasMaxLength(50);
                entity.Property(e => e.TransactionType).IsRequired();
                entity.Property(e => e.Amount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Description).IsRequired().HasMaxLength(500);
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.TransactionDate).IsRequired();
            });

            builder.Entity<CashierShift>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.CashRegisterId).HasColumnName("cash_register_id").IsRequired();
                entity.Property(e => e.CashierId).HasColumnName("cashier_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.CashierName).HasColumnName("cashier_name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.StartBalance).HasColumnName("start_balance").HasColumnType("decimal(18,2)");
                entity.Property(e => e.EndBalance).HasColumnName("end_balance").HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalSales).HasColumnName("total_sales").HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalCash).HasColumnName("total_cash").HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalCard).HasColumnName("total_card").HasColumnType("decimal(18,2)");
                entity.Property(e => e.Difference).HasColumnName("difference").HasColumnType("decimal(18,2)");
                entity.Property(e => e.StartedAt).HasColumnName("started_at").HasColumnType("timestamptz");
                entity.Property(e => e.EndedAt).HasColumnName("ended_at").HasColumnType("timestamptz");
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(20);
                entity.Property(e => e.Notes).HasColumnName("notes").HasColumnType("text");
                entity.Property(e => e.DailyClosingId).HasColumnName("daily_closing_id");
                entity.Property(e => e.CashCount).HasColumnName("cash_count").HasColumnType("decimal(18,2)");
                entity.Property(e => e.IsAutoOpened).HasColumnName("is_auto_opened").IsRequired().HasDefaultValue(false);
                entity.Property(e => e.IsAutoClosed).HasColumnName("is_auto_closed").IsRequired().HasDefaultValue(false);
                entity.HasOne(e => e.DailyClosing)
                    .WithMany()
                    .HasForeignKey(e => e.DailyClosingId)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => new { e.TenantId, e.CashierId, e.Status });
                entity.HasIndex(e => new { e.CashRegisterId, e.StartedAt });
            });

            builder.Entity<CashierFavorite>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.CashierId).HasColumnName("cashier_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.ProductId).HasColumnName("product_id").IsRequired();
                entity.Property(e => e.SortOrder).HasColumnName("sort_order").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(e => new { e.TenantId, e.CashierId, e.ProductId }).IsUnique();
                entity.HasIndex(e => new { e.TenantId, e.CashierId, e.SortOrder });
            });

            builder.Entity<SplitSession>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.OriginalCartId).HasColumnName("original_cart_id").IsRequired();
                entity.Property(e => e.CashierId).HasColumnName("cashier_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.IsCompleted).HasColumnName("is_completed").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.OriginalCart)
                    .WithMany()
                    .HasForeignKey(e => e.OriginalCartId)
                    .HasPrincipalKey(c => c.Id)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => new { e.TenantId, e.OriginalCartId, e.IsCompleted });
                entity.HasIndex(e => new { e.TenantId, e.CashierId, e.CreatedAt });
            });

            builder.Entity<SplitItem>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.SplitSessionId).HasColumnName("split_session_id").IsRequired();
                entity.Property(e => e.ProductId).HasColumnName("product_id").IsRequired();
                entity.Property(e => e.SourceCartItemId).HasColumnName("source_cart_item_id");
                entity.Property(e => e.Quantity).HasColumnName("quantity").IsRequired();
                entity.Property(e => e.Price).HasColumnName("price").HasColumnType("decimal(18,2)");
                entity.Property(e => e.CustomerName).HasColumnName("customer_name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.SeatNumber).HasColumnName("seat_number").IsRequired();
                entity.HasOne(e => e.SplitSession)
                    .WithMany(s => s.SplitItems)
                    .HasForeignKey(e => e.SplitSessionId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.SplitSessionId);
                entity.HasIndex(e => new { e.SplitSessionId, e.SeatNumber });
            });

            // Category configuration
            builder.Entity<Category>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnType("uuid").HasColumnName("id");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.Property(e => e.Key).IsRequired().HasMaxLength(100).HasColumnName("category_key");
                entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
                entity.Property(e => e.OriginalDemoName).HasMaxLength(100).HasColumnName("original_demo_name");
                entity.Property(e => e.Description).HasMaxLength(500);
                entity.Property(e => e.Color).HasMaxLength(20);
                entity.Property(e => e.Icon).HasMaxLength(50);
                entity.Property(e => e.SortOrder);
                entity.Property(e => e.VatRate).HasColumnType("decimal(5,2)").IsRequired();
                entity.Property(e => e.FiscalCategory).HasColumnName("fiscal_category").HasConversion<int>().IsRequired();
                entity.Property(e => e.IsSystemCategory).HasColumnName("is_system_category").HasDefaultValue(false);
                entity.HasAlternateKey(e => new { e.Id, e.TenantId });
                entity.HasIndex(e => new { e.TenantId, e.Key }).IsUnique();
                // Case-insensitive unique (tenant_id, name) enforced in PostgreSQL via
                // IX_categories_tenant_id_Name_ci — see migration CaseInsensitiveCategoryNameUniqueIndex.
                entity.HasIndex(e => e.SortOrder);
            });

            // TaxGroup configuration (tenant MwSt catalog)
            builder.Entity<TaxGroup>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnType("uuid").HasColumnName("id");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(100).HasColumnName("name");
                entity.Property(e => e.Description).HasMaxLength(500).HasColumnName("description");
                entity.Property(e => e.Rate).HasColumnType("decimal(5,2)").HasColumnName("rate").IsRequired();
                entity.Property(e => e.IsDefault).HasColumnName("is_default").HasDefaultValue(false);
                entity.Property(e => e.IsSystem).HasColumnName("is_system").HasDefaultValue(false);
                entity.Property(e => e.Color).HasMaxLength(20).HasColumnName("color");
                entity.Property(e => e.Icon).HasMaxLength(50).HasColumnName("icon");
                entity.Property(e => e.GroupType).HasColumnName("group_type").HasConversion<int?>();
                entity.Property(e => e.AustrianCode).HasMaxLength(8).HasColumnName("austrian_code");
                entity.Property(e => e.ValidFrom).HasColumnName("valid_from");
                entity.Property(e => e.ValidTo).HasColumnName("valid_to");
                entity.Property(e => e.ReplacedBy).HasColumnName("replaced_by");
                entity.HasOne(e => e.ReplacedByGroup)
                    .WithMany()
                    .HasForeignKey(e => e.ReplacedBy)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => new { e.TenantId, e.AustrianCode })
                    .IsUnique()
                    .HasFilter("austrian_code IS NOT NULL");
                entity.HasIndex(e => new { e.TenantId, e.IsActive, e.IsDefault });
                entity.ToTable("tax_groups", t =>
                {
                    t.HasCheckConstraint("CK_tax_groups_rate_range", "rate >= 0 AND rate <= 100");
                });
            });

            builder.Entity<TaxHistory>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.ProductId).HasColumnName("product_id").IsRequired();
                entity.Property(e => e.TaxGroupId).HasColumnName("tax_group_id").IsRequired();
                entity.Property(e => e.OldRate).HasColumnName("old_rate").HasColumnType("decimal(5,2)");
                entity.Property(e => e.NewRate).HasColumnName("new_rate").HasColumnType("decimal(5,2)");
                entity.Property(e => e.ChangedAt).HasColumnName("changed_at");
                entity.Property(e => e.ChangedBy).HasColumnName("changed_by");
                entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
                entity.Property(e => e.InvoiceNumber).HasColumnName("invoice_number").HasMaxLength(100);
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.TaxGroup)
                    .WithMany()
                    .HasForeignKey(e => e.TaxGroupId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => new { e.TenantId, e.ChangedAt });
                entity.HasIndex(e => new { e.TenantId, e.ProductId, e.ChangedAt });
                entity.ToTable("tax_history");
            });

            builder.Entity<ProductPriceHistory>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.ProductId).HasColumnName("product_id").IsRequired();
                entity.Property(e => e.OldPrice).HasColumnName("old_price").HasColumnType("decimal(18,2)");
                entity.Property(e => e.NewPrice).HasColumnName("new_price").HasColumnType("decimal(18,2)");
                entity.Property(e => e.OldTaxGroupId).HasColumnName("old_tax_group_id").IsRequired();
                entity.Property(e => e.NewTaxGroupId).HasColumnName("new_tax_group_id").IsRequired();
                entity.Property(e => e.OldTaxRate).HasColumnName("old_tax_rate").HasColumnType("decimal(5,2)");
                entity.Property(e => e.NewTaxRate).HasColumnName("new_tax_rate").HasColumnType("decimal(5,2)");
                entity.Property(e => e.EffectiveFrom).HasColumnName("effective_from");
                entity.Property(e => e.EffectiveTo).HasColumnName("effective_to");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.ChangedBy).HasColumnName("changed_by");
                entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.Property(e => e.IsRksvCompliant).HasColumnName("is_rksv_compliant");
                entity.Property(e => e.RksvNote).HasColumnName("rksv_note").HasMaxLength(500);
                entity.Property(e => e.RksvVerifiedAt).HasColumnName("rksv_verified_at");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.OldTaxGroup)
                    .WithMany()
                    .HasForeignKey(e => e.OldTaxGroupId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.NewTaxGroup)
                    .WithMany()
                    .HasForeignKey(e => e.NewTaxGroupId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => new { e.TenantId, e.EffectiveFrom });
                entity.HasIndex(e => new { e.TenantId, e.ProductId, e.EffectiveFrom });
                entity.HasIndex(e => new { e.TenantId, e.ProductId, e.IsActive });
                entity.ToTable("product_price_history");
            });

            builder.Entity<ProductPriceVersion>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.ProductId).HasColumnName("product_id").IsRequired();
                entity.Property(e => e.Price).HasColumnName("price").HasColumnType("decimal(10,2)");
                entity.Property(e => e.TaxGroupId).HasColumnName("tax_group_id").IsRequired();
                entity.Property(e => e.ValidFrom).HasColumnName("valid_from").HasDefaultValueSql("now()");
                entity.Property(e => e.ValidTo).HasColumnName("valid_to");
                entity.Property(e => e.IsCurrent).HasColumnName("is_current").HasDefaultValue(true);
                entity.Property(e => e.Version).HasColumnName("version").HasColumnType("text");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.TaxGroup)
                    .WithMany()
                    .HasForeignKey(e => e.TaxGroupId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.ProductId).HasDatabaseName("idx_product_price_versions_product_id");
                entity.HasIndex(e => e.IsCurrent).HasDatabaseName("idx_product_price_versions_is_current");
                entity.HasIndex(e => new { e.TenantId, e.ProductId, e.ValidFrom });
                entity.HasIndex(e => new { e.TenantId, e.ProductId, e.IsCurrent });
                entity.ToTable("product_price_versions");
            });

            // ProductModifierGroup configuration (Extra Zutaten)
            builder.Entity<ProductModifierGroup>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasAlternateKey(e => new { e.Id, e.TenantId });
                entity.HasIndex(e => e.TenantId);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
                entity.Property(e => e.MinSelections);
                entity.Property(e => e.MaxSelections);
                entity.Property(e => e.IsRequired);
                entity.Property(e => e.SortOrder);
                entity.ToTable("product_modifier_groups");
            });

            // ProductModifierGroupAssignment (Product M:N ModifierGroup)
            builder.Entity<ProductModifierGroupAssignment>(entity =>
            {
                entity.HasKey(e => new { e.ProductId, e.ModifierGroupId });
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Product)
                    .WithMany(p => p.ModifierGroupAssignments)
                    .HasForeignKey(e => new { e.ProductId, e.TenantId })
                    .HasPrincipalKey(p => new { p.Id, p.TenantId })
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.ModifierGroup)
                    .WithMany(g => g.ProductAssignments)
                    .HasForeignKey(e => new { e.ModifierGroupId, e.TenantId })
                    .HasPrincipalKey(g => new { g.Id, g.TenantId })
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(e => e.TenantId);
                entity.ToTable("product_modifier_group_assignments");
            });

            // AddOnGroupProduct (Faz 1: group -> product ref; price on Product)
            builder.Entity<AddOnGroupProduct>(entity =>
            {
                entity.HasKey(e => new { e.ModifierGroupId, e.ProductId });
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.ModifierGroupId).HasColumnName("modifier_group_id").HasColumnType("uuid").IsRequired();
                entity.Property(e => e.ProductId).HasColumnName("product_id").HasColumnType("uuid").IsRequired();
                entity.Property(e => e.SortOrder).HasColumnName("sort_order").IsRequired();
                entity.HasOne(e => e.ModifierGroup)
                    .WithMany(g => g.AddOnGroupProducts)
                    .HasForeignKey(e => new { e.ModifierGroupId, e.TenantId })
                    .HasPrincipalKey(g => new { g.Id, g.TenantId })
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => new { e.ProductId, e.TenantId })
                    .HasPrincipalKey(p => new { p.Id, p.TenantId })
                    .OnDelete(DeleteBehavior.Cascade);
                entity.ToTable("addon_group_products");
                entity.HasIndex(e => e.ProductId);
                entity.HasIndex(e => e.TenantId);
            });

            // PaymentDetails configuration
            builder.Entity<PaymentDetails>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.CustomerId).IsRequired();
                entity.Property(e => e.CustomerName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.TotalAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxAmount).HasColumnType("decimal(18,2)");

                // Map PaymentMethodRaw to DB varchar column "PaymentMethod"
                entity.Property(e => e.PaymentMethodRaw)
                    .IsRequired()
                    .HasMaxLength(50)
                    .HasColumnName("PaymentMethod")
                    .HasColumnType("character varying");

                // Ignore the NotMapped enum helper property
                entity.Ignore(e => e.PaymentMethod);

                entity.Property(e => e.Notes).HasColumnType("text");
                entity.Property(e => e.PrescriptionReference)
                    .HasMaxLength(255)
                    .HasColumnName("prescription_reference");
                entity.Property(e => e.RouteFrom)
                    .HasMaxLength(255)
                    .HasColumnName("route_from");
                entity.Property(e => e.RouteTo)
                    .HasMaxLength(255)
                    .HasColumnName("route_to");
                entity.Property(e => e.RouteKm)
                    .HasColumnName("route_km")
                    .HasColumnType("decimal(8,2)");
                entity.Property(e => e.TripStartedAtUtc)
                    .HasColumnName("taxi_trip_started_at_utc");
                entity.Property(e => e.ReceiptNumber).IsRequired().HasColumnType("text");
                entity.Property(e => e.CancellationReason).HasColumnType("text");
                entity.Property(e => e.TransactionId).HasMaxLength(100);
                entity.Property(e => e.TseSignature).IsRequired().HasColumnType("text");
                entity.Property(e => e.CertificateThumbprint)
                    .HasMaxLength(64)
                    .HasColumnName("certificate_thumbprint");
                entity.HasIndex(e => e.CertificateThumbprint)
                    .HasFilter("\"certificate_thumbprint\" IS NOT NULL");
                entity.Property(e => e.CompanyName).HasMaxLength(100);
                entity.Property(e => e.CompanyAddress).HasMaxLength(200);
                entity.Property(e => e.CountryCodeAtIssue)
                    .HasColumnName("country_code_at_issue")
                    .HasMaxLength(2);
                entity.Property(e => e.VatRegimeAtIssue)
                    .HasColumnName("vat_regime_at_issue")
                    .HasConversion<string>()
                    .HasMaxLength(VatRegimeNames.MaxLength);
                entity.Property(e => e.PrevSignatureValueUsed).HasColumnType("text");
                entity.Property(e => e.JwsHeader).HasColumnType("text");
                entity.Property(e => e.JwsPayload).HasColumnType("text");
                entity.Property(e => e.JwsSignature).HasColumnType("text");
                entity.Property(e => e.TaxDetails)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => v.RootElement.GetRawText(),
                        v => string.IsNullOrEmpty(v) ? JsonDocument.Parse("{}") : JsonDocument.Parse(v));
                entity.Property(e => e.PaymentItems)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => v.RootElement.GetRawText(),
                        v => string.IsNullOrEmpty(v) ? JsonDocument.Parse("[]") : JsonDocument.Parse(v));
                entity.Property(e => e.AppliedBenefitsSnapshot)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => v == null ? (string?)null : v.RootElement.GetRawText(),
                        v => string.IsNullOrEmpty(v) ? null : JsonDocument.Parse(v));

                entity.HasIndex(e => e.CustomerId);
                entity.HasIndex(e => e.PaymentMethodRaw); // Index on raw property
                entity.HasIndex(e => e.CreatedAt);
                entity.HasIndex(e => e.TseSignature);
                entity.Property(e => e.IdempotencyKey).HasMaxLength(64);
                entity.HasIndex(e => e.IdempotencyKey).IsUnique().HasFilter("\"idempotency_key\" IS NOT NULL");
                entity.Property(e => e.CancelIdempotencyKey).HasMaxLength(64);
                entity.HasIndex(e => e.CancelIdempotencyKey).IsUnique().HasFilter("\"cancel_idempotency_key\" IS NOT NULL");
                entity.HasIndex(e => e.OriginalPaymentId)
                    .IsUnique()
                    .HasDatabaseName("ix_payment_details_one_storno_per_original")
                    .HasFilter("\"IsStorno\" = true AND \"OriginalPaymentId\" IS NOT NULL AND \"is_active\" = true");

                // Strengthen data integrity for POS/receipt numbering.
                // Unique over real receipt numbers only (ignore empty/draft values).
                entity.HasIndex(e => e.ReceiptNumber)
                    .IsUnique()
                    .HasFilter("\"ReceiptNumber\" IS NOT NULL AND \"ReceiptNumber\" <> ''");
                entity.Property(e => e.CashRegisterId).IsRequired().HasColumnName("cash_register_id");
                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Customer)
                    .WithMany()
                    .HasForeignKey(e => e.CustomerId)
                    .OnDelete(DeleteBehavior.Restrict);
                // Customer has a tenant query filter (plus IsSystem exemption); optional navigation
                // avoids EF filter-interaction warnings (FK column stays required).
                entity.Navigation(e => e.Customer).IsRequired(false);
                entity.HasIndex(e => e.CashRegisterId);
                entity.HasIndex(e => new { e.CashRegisterId, e.CreatedAt })
                    .IsDescending(false, true);
                entity.Property(e => e.OriginalReceiptId).HasColumnName("original_receipt_id");
                entity.HasOne<Receipt>()
                    .WithMany()
                    .HasForeignKey(e => e.OriginalReceiptId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.Property(e => e.OfflineTransactionId).HasColumnName("offline_transaction_id");
                entity.HasOne(e => e.OfflineTransaction)
                    .WithMany()
                    .HasForeignKey(e => e.OfflineTransactionId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasIndex(e => e.OfflineTransactionId);
                entity.Property(e => e.FinanzOnlineStatus).HasMaxLength(30);
                entity.Property(e => e.FinanzOnlineError).HasColumnType("text");
                entity.Property(e => e.FinanzOnlineReferenceId).HasMaxLength(100);
                entity.HasIndex(e => e.FinanzOnlineStatus).HasFilter("\"finanz_online_status\" IS NOT NULL");

                entity.Property(e => e.RksvSpecialReceiptKind).HasMaxLength(20).HasColumnName("rksv_special_receipt_kind");
                entity.Property(e => e.RksvSpecialReceiptYear).HasColumnName("rksv_special_receipt_year");
                entity.Property(e => e.RksvSpecialReceiptMonth).HasColumnName("rksv_special_receipt_month");
                entity.Property(e => e.RksvNullbelegActsAsJahresbeleg).HasColumnName("rksv_nullbeleg_acts_as_jahresbeleg");
                entity.Property(e => e.IsLateCreated).HasColumnName("rksv_is_late_created");
                entity.Property(e => e.LateCreationReason).HasColumnName("rksv_late_creation_reason").HasMaxLength(500);
                entity.Property(e => e.IntendedPeriodDate).HasColumnName("rksv_intended_period_date").HasColumnType("date");
                entity.Property(e => e.TimeSyncWarning).HasColumnName("time_sync_warning");

                entity.Property(e => e.StornoReason)
                    .HasColumnName("storno_reason")
                    .HasConversion<int>();

                entity.HasIndex(e => new { e.CashRegisterId, e.RksvSpecialReceiptYear, e.RksvSpecialReceiptMonth })
                    .IsUnique()
                    .HasDatabaseName("ix_payment_details_nullbeleg_per_register_month")
                    .HasFilter("\"rksv_special_receipt_kind\" = 'Nullbeleg' AND \"is_active\" = true");

                entity.HasIndex(e => e.CashRegisterId)
                    .IsUnique()
                    .HasDatabaseName("ix_payment_details_startbeleg_per_register")
                    .HasFilter("\"rksv_special_receipt_kind\" = 'Startbeleg' AND \"is_active\" = true");

                entity.HasIndex(e => new { e.CashRegisterId, e.RksvSpecialReceiptYear, e.RksvSpecialReceiptMonth })
                    .IsUnique()
                    .HasDatabaseName("ix_payment_details_monatsbeleg_per_register_month")
                    .HasFilter("\"rksv_special_receipt_kind\" = 'Monatsbeleg' AND \"is_active\" = true");

                entity.HasIndex(e => new { e.CashRegisterId, e.RksvSpecialReceiptYear })
                    .IsUnique()
                    .HasDatabaseName("ix_payment_details_jahresbeleg_per_register_year")
                    .HasFilter(
                        "\"rksv_special_receipt_kind\" = 'Jahresbeleg' AND \"is_active\" = true AND \"rksv_special_receipt_year\" IS NOT NULL");

                // Composite so EF does not treat this as the same index as Startbeleg (both would be CashRegisterId-only otherwise).
                entity.HasIndex(e => new { e.CashRegisterId, e.RksvSpecialReceiptKind })
                    .IsUnique()
                    .HasDatabaseName("ix_payment_details_schlussbeleg_per_register")
                    .HasFilter("\"rksv_special_receipt_kind\" = 'Schlussbeleg' AND \"is_active\" = true");
            });

            // OfflineTransaction configuration (non-fiscal intent; replay creates the canonical Payment + Receipt)
            builder.Entity<OfflineTransaction>(entity =>
            {
                entity.ToTable("offline_transactions");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.Property(e => e.CashRegisterId).IsRequired();
                entity.Property(e => e.PayloadJson).IsRequired().HasColumnType("jsonb");
                entity.Property(e => e.PayloadSecretsProtected).HasColumnName("payload_secrets_protected").HasColumnType("text");
                entity.Property(e => e.PayloadHash).HasMaxLength(64).HasColumnName("payload_hash");
                entity.Property(e => e.ServerReceivedAtUtc).IsRequired().HasColumnName("server_received_at_utc");
                entity.Property(e => e.DeviceId).HasMaxLength(128).HasColumnName("device_id");
                entity.Property(e => e.ClientSequenceNumber).HasColumnName("client_sequence_number");
                entity.Property(e => e.ClockDriftWarning).IsRequired().HasColumnName("clock_drift_warning");
                entity.Property(e => e.SequenceGapDetected).IsRequired().HasColumnName("sequence_gap_detected");
                entity.Property(e => e.SequenceDuplicateDetected).IsRequired().HasColumnName("sequence_duplicate_detected");
                entity.Property(e => e.Status)
                    .IsRequired()
                    .HasConversion<string>()
                    .HasMaxLength(20);

                entity.Property(e => e.SyncedPaymentId);
                entity.HasIndex(e => e.CashRegisterId);
                entity.HasIndex(e => e.Status);
                entity.HasIndex(e => e.SyncedPaymentId);

                // Dedup across offline IDs by content hash (for new inserts where PayloadHash is set)
                entity.HasIndex(e => new { e.CashRegisterId, e.PayloadHash })
                    .IsUnique();

                // Enforce monotonic sequence identity per device (nulls are allowed multiple times by Postgres)
                entity.HasIndex(e => new { e.CashRegisterId, e.DeviceId, e.ClientSequenceNumber })
                    .IsUnique();
            });

            builder.Entity<CardPaymentTransaction>(entity =>
            {
                entity.ToTable("gateway_payment_intents");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.Property(e => e.CashRegisterId).HasColumnName("cash_register_id").IsRequired();
                entity.Property(e => e.PaymentId).HasColumnName("payment_id");
                entity.HasOne(e => e.Payment)
                    .WithMany()
                    .HasForeignKey(e => e.PaymentId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.Property(e => e.Amount).HasColumnType("decimal(18,2)").IsRequired();
                entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
                entity.Property(e => e.Gateway).HasColumnName("gateway").HasMaxLength(20).IsRequired();
                entity.Property(e => e.GatewayPaymentIntentId).HasColumnName("gateway_payment_intent_id").HasMaxLength(128);
                entity.Property(e => e.GatewayTransactionId).HasColumnName("gateway_transaction_id").HasMaxLength(100);
                entity.Property(e => e.ClientSecret).HasColumnName("client_secret").HasMaxLength(128);
                entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
                entity.Property(e => e.CardBrand).HasColumnName("card_brand").HasMaxLength(20);
                entity.Property(e => e.CardLast4).HasColumnName("card_last4").HasMaxLength(4);
                entity.Property(e => e.ErrorMessage).HasColumnName("error_message");
                entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
                entity.Property(e => e.RefundedAtUtc).HasColumnName("refunded_at_utc");
                entity.Property(e => e.RefundedAmount).HasColumnName("refunded_amount").HasColumnType("decimal(18,2)");
                entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id").HasMaxLength(450);
                entity.Property(e => e.MetadataJson).HasColumnName("metadata_json").HasColumnType("jsonb");
                entity.Property(e => e.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(64);
                entity.Property(e => e.RedirectUrl).HasColumnName("redirect_url").HasMaxLength(500);
                entity.Property(e => e.ReturnUrl).HasColumnName("return_url").HasMaxLength(500);
                entity.Property(e => e.MethodCode).HasColumnName("method_code").HasMaxLength(32);
                entity.Property(e => e.LastWebhookEventId).HasColumnName("last_webhook_event_id").HasMaxLength(128);
                entity.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at_utc");
                entity.Property(e => e.CaptureMode).HasColumnName("capture_mode").HasMaxLength(32).HasDefaultValue("automatic");
                entity.Property(e => e.CartSnapshotId).HasColumnName("cart_snapshot_id");
                entity.HasIndex(e => e.CashRegisterId);
                entity.HasIndex(e => e.Status);
                entity.HasIndex(e => e.PaymentId);
                entity.HasIndex(e => e.CreatedAt);
                entity.HasIndex(e => e.GatewayPaymentIntentId);
                entity.HasIndex(e => new { e.TenantId, e.IdempotencyKey })
                    .IsUnique()
                    .HasFilter("idempotency_key IS NOT NULL")
                    .HasDatabaseName("ux_gateway_payment_intents_tenant_idempotency");
            });


            builder.Entity<GatewayWebhookEvent>(entity =>
            {
                entity.ToTable("gateway_webhook_events");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id");
                entity.Property(e => e.IntentId).HasColumnName("intent_id");
                entity.Property(e => e.Provider).HasColumnName("provider").HasMaxLength(32).IsRequired();
                entity.Property(e => e.EventId).HasColumnName("event_id").HasMaxLength(128).IsRequired();
                entity.Property(e => e.EventType).HasColumnName("event_type").HasMaxLength(64);
                entity.Property(e => e.ReceivedAtUtc).HasColumnName("received_at_utc").IsRequired();
                entity.Property(e => e.Applied).HasColumnName("applied").IsRequired();
                entity.HasIndex(e => e.IntentId);
                entity.HasIndex(e => new { e.Provider, e.EventId })
                    .IsUnique()
                    .HasDatabaseName("ux_gateway_webhook_events_provider_event");
            });

            builder.Entity<OfflineOrder>(entity =>
            {
                entity.ToTable("offline_orders");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_offline_orders_tenant");
                entity.Property(e => e.CashRegisterId).HasColumnName("cash_register_id").IsRequired();
                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.Property(e => e.OfflineOrderId).HasColumnName("offline_order_id").HasMaxLength(50).IsRequired();
                entity.Property(e => e.OrderData).HasColumnName("order_data").HasColumnType("jsonb").IsRequired();
                entity.Property(e => e.OrderTotal).HasColumnName("order_total").HasColumnType("decimal(10,2)").IsRequired();
                entity.Property(e => e.PaymentMethod).HasColumnName("payment_method").HasMaxLength(50).IsRequired();
                entity.Property(e => e.Status)
                    .HasColumnName("status")
                    .HasMaxLength(20)
                    .HasDefaultValue(OfflineOrderStatuses.Pending)
                    .IsRequired();
                entity.Property(e => e.SyncedPaymentId).HasColumnName("synced_payment_id");
                entity.HasOne(e => e.SyncedPayment)
                    .WithMany()
                    .HasForeignKey(e => e.SyncedPaymentId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.Property(e => e.SyncedInvoiceNumber).HasColumnName("synced_invoice_number").HasMaxLength(256);
                entity.Property(e => e.SyncAttempts).HasColumnName("sync_attempts").HasDefaultValue(0);
                entity.Property(e => e.LastSyncAttemptUtc).HasColumnName("last_sync_attempt_utc");
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
                entity.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at_utc").IsRequired();
                entity.Property(e => e.SyncedAtUtc).HasColumnName("synced_at_utc");
                entity.Property(e => e.ErrorMessage).HasColumnName("error_message");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_offline_orders_status");
                entity.HasIndex(e => new { e.TenantId, e.Status })
                    .HasDatabaseName("idx_offline_orders_tenant_status");
                entity.HasIndex(e => e.ExpiresAtUtc).HasDatabaseName("idx_offline_orders_expires");
                entity.HasIndex(e => e.CreatedAtUtc).HasDatabaseName("idx_offline_orders_created");
            });

            // OfflineIntentCoverageSample: observability only; one row per replayed intent for coverage metrics
            builder.Entity<OfflineIntentCoverageSample>(entity =>
            {
                entity.ToTable("offline_intent_coverage_samples");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.CreatedAtUtc).IsRequired();
                entity.Property(e => e.CashRegisterId).IsRequired();
                entity.Property(e => e.HasDeviceId).IsRequired();
                entity.Property(e => e.HasClientSequence).IsRequired();
                entity.HasIndex(e => e.CreatedAtUtc);
                entity.HasIndex(e => e.CashRegisterId);
                entity.HasIndex(e => e.ReplayBatchCorrelationId);
            });

            // PaymentItem: not mapped; single source of truth is payment_details.PaymentItems (JSON).
            builder.Ignore<PaymentItem>();

            // InventoryItem configuration
            builder.Entity<InventoryItem>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ProductId).IsRequired();
                entity.Property(e => e.CurrentStock).IsRequired();
                entity.Property(e => e.MinStockLevel).IsRequired();
                entity.Property(e => e.MaxStockLevel);
                entity.Property(e => e.ReorderPoint);
                entity.Property(e => e.UnitCost).HasColumnType("decimal(18,2)");
                entity.Property(e => e.LastRestocked);
                entity.Property(e => e.Notes).HasMaxLength(500);

                entity.HasIndex(e => e.ProductId).IsUnique();
                entity.HasIndex(e => e.CurrentStock);
                entity.HasIndex(e => e.MinStockLevel);
            });

            // InventoryTransaction configuration
            builder.Entity<InventoryTransaction>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.InventoryId).IsRequired();
                entity.Property(e => e.TransactionType).IsRequired();
                entity.Property(e => e.Quantity).IsRequired();
                entity.Property(e => e.UnitCost).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalCost).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Notes).HasMaxLength(500);
                entity.Property(e => e.TransactionDate).IsRequired();

                entity.HasIndex(e => e.InventoryId);
                entity.HasIndex(e => e.TransactionType);
                entity.HasIndex(e => e.TransactionDate);
            });

            builder.Entity<ProductRecipeLine>(entity =>
            {
                entity.Property(e => e.IngredientName).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Quantity).HasColumnType("decimal(18,3)");
                entity.HasIndex(e => e.ProductId);
                entity.HasOne<Product>()
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<Supplier>(entity =>
            {
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Email).HasMaxLength(200);
                entity.Property(e => e.Phone).HasMaxLength(50);
                entity.Property(e => e.Address).HasMaxLength(500);
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Tenant (Wave 0–1 SaaS root; single seeded row for legacy deployments)
            builder.Entity<Tenant>(entity =>
            {
                entity.ToTable("tenants");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Slug).IsRequired().HasMaxLength(64);
                entity.Property(e => e.Email).HasMaxLength(200);
                entity.Property(e => e.Phone).HasMaxLength(50);
                entity.Property(e => e.Address);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(20).HasDefaultValue(TenantStatuses.Active);
                entity.Property(e => e.OperationMode)
                    .IsRequired()
                    .HasMaxLength(20)
                    .HasDefaultValue(TenantOperationModes.Active);
                entity.Property(e => e.MaintenanceMessage).HasColumnType("text");
                entity.Property(e => e.MaintenanceStartedAt);
                entity.Property(e => e.MaintenanceEndsAt);
                entity.HasIndex(e => e.OperationMode).HasDatabaseName("idx_tenants_operation_mode");
                entity.Property(e => e.LicenseKey).HasMaxLength(100);
                entity.Property(e => e.LicenseValidUntilUtc);
                entity.Property(e => e.LicenseGracePeriodStartedAt);
                entity.Property(e => e.LicenseGracePeriodUsedDays).HasDefaultValue(0);
                entity.Property(e => e.LastLicenseActivationUtc);
                entity.Property(e => e.LicenseActivationCount).HasDefaultValue(0);
                entity.Property(e => e.DeletedAtUtc);
                entity.Property(e => e.DeletedByUserId).HasMaxLength(450);
                entity.Property(e => e.CustomerDataPurgedAtUtc);
                entity.HasIndex(e => e.CurrentLicenseSaleId)
                    .HasDatabaseName("idx_tenants_current_license_sale_id");
                entity.HasOne(e => e.CurrentLicenseSale)
                    .WithMany()
                    .HasForeignKey(e => e.CurrentLicenseSaleId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(e => e.Slug).IsUnique();
                entity.HasIndex(e => e.Status);
                entity.HasIndex(e => e.LicenseValidUntilUtc)
                    .HasDatabaseName("IX_tenants_license_valid_until");
                entity.Property(e => e.IndustryTemplateId).HasColumnName("industry_template_id").HasMaxLength(32);
                entity.Property(e => e.IndustryTemplateCustomizations)
                    .HasColumnName("industry_template_customizations")
                    .HasColumnType("jsonb");
                entity.Property(e => e.TrialStartedAtUtc).HasColumnName("trial_started_at_utc");
                entity.Property(e => e.TrialEndsAtUtc).HasColumnName("trial_ends_at_utc");
                entity.Property(e => e.TrialStatus).HasColumnName("trial_status").HasMaxLength(20);
                entity.Property(e => e.TrialReminder7dSent).HasColumnName("trial_reminder_7d_sent").HasDefaultValue(false);
                entity.Property(e => e.TrialReminder3dSent).HasColumnName("trial_reminder_3d_sent").HasDefaultValue(false);
                entity.Property(e => e.TrialReminder1dSent).HasColumnName("trial_reminder_1d_sent").HasDefaultValue(false);
                entity.Property(e => e.TrialConvertedAtUtc).HasColumnName("trial_converted_at_utc");
                entity.Property(e => e.TrialDeletedAtUtc).HasColumnName("trial_deleted_at_utc");
                entity.Property(e => e.TrialGracePeriodEndsAtUtc).HasColumnName("trial_grace_period_ends_at_utc");
                entity.HasIndex(e => e.TrialStatus).HasDatabaseName("IX_tenants_trial_status");
                entity.HasIndex(e => e.TrialEndsAtUtc).HasDatabaseName("IX_tenants_trial_ends_at");
                entity.Property(e => e.TseScuId).HasColumnName("tse_scu_id").HasMaxLength(64);
                entity.Property(e => e.TseStatus).HasColumnName("tse_status").HasMaxLength(32);
                entity.Property(e => e.TseProvisionedAtUtc).HasColumnName("tse_provisioned_at_utc");
            });

            builder.Entity<TenantDataDeletionRequest>(entity =>
            {
                entity.ToTable("tenant_data_deletion_requests");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(24);
                entity.Property(e => e.RequestedByUserId).HasMaxLength(450);
                entity.Property(e => e.Reason).HasMaxLength(500);
                entity.Property(e => e.ConfirmedByUserId).HasMaxLength(450);
                entity.Property(e => e.CompletedByUserId).HasMaxLength(450);
                entity.Property(e => e.ExecutedVia).HasMaxLength(16);
                entity.Property(e => e.RequestedAtUtc).IsRequired();
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_tenant_data_deletion_requests_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.Status })
                    .HasDatabaseName("idx_tenant_data_deletion_requests_tenant_status");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TenantDataRightsRequest>(entity =>
            {
                entity.ToTable("tenant_data_rights_requests");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.RequestType).IsRequired().HasMaxLength(16);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(24);
                entity.Property(e => e.ApprovalMode).IsRequired().HasMaxLength(16);
                entity.Property(e => e.RequestedByUserId).HasMaxLength(450);
                entity.Property(e => e.Reason).HasMaxLength(500);
                entity.Property(e => e.CompletedByUserId).HasMaxLength(450);
                entity.Property(e => e.ArtifactRelativePath).HasMaxLength(1024);
                entity.Property(e => e.ArtifactFileName).HasMaxLength(260);
                entity.Property(e => e.DownloadToken).HasMaxLength(64);
                entity.Property(e => e.ErrorMessage).HasMaxLength(1000);
                entity.Property(e => e.RequestedAtUtc).IsRequired();
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_tenant_data_rights_requests_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.RequestType, e.Status })
                    .HasDatabaseName("idx_tenant_data_rights_requests_tenant_type_status");
                entity.HasIndex(e => e.LinkedDeletionRequestId)
                    .HasDatabaseName("idx_tenant_data_rights_requests_linked_deletion");
                entity.HasIndex(e => e.DownloadToken)
                    .IsUnique()
                    .HasDatabaseName("idx_tenant_data_rights_requests_download_token")
                    .HasFilter("download_token IS NOT NULL");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.LinkedDeletionRequest)
                    .WithMany()
                    .HasForeignKey(e => e.LinkedDeletionRequestId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<RksvColdArchiveRun>(entity =>
            {
                entity.ToTable("rksv_cold_archive_runs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ArchivePath).IsRequired().HasMaxLength(1024);
                entity.Property(e => e.Sha256).HasMaxLength(64);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(24);
                entity.Property(e => e.ErrorMessage).HasMaxLength(1000);
                entity.HasIndex(e => e.CreatedAtUtc).HasDatabaseName("idx_rksv_cold_archive_runs_created_at");
            });

            builder.Entity<RksvColdArchiveItem>(entity =>
            {
                entity.ToTable("rksv_cold_archive_items");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.PaymentDetailId)
                    .IsUnique()
                    .HasDatabaseName("idx_rksv_cold_archive_items_payment_detail_id");
                entity.HasIndex(e => e.ArchiveRunId)
                    .HasDatabaseName("idx_rksv_cold_archive_items_archive_run_id");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("idx_rksv_cold_archive_items_tenant_id");
                entity.HasOne(e => e.ArchiveRun)
                    .WithMany(r => r.Items)
                    .HasForeignKey(e => e.ArchiveRunId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TenantDomain>(entity =>
            {
                entity.ToTable("tenant_domains");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Domain).IsRequired().HasMaxLength(253);
                entity.Property(e => e.Subdomain).IsRequired().HasMaxLength(64);
                entity.Property(e => e.VerificationToken).IsRequired().HasMaxLength(128);
                entity.Property(e => e.IsVerified).IsRequired();
                entity.Property(e => e.IsActive).IsRequired().HasDefaultValue(true);
                entity.Property(e => e.IsPrimary).IsRequired().HasDefaultValue(false);
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_tenant_domains_tenant_id");
                entity.HasIndex(e => e.Domain).IsUnique().HasDatabaseName("ux_tenant_domains_domain");
                entity.HasIndex(e => new { e.Domain, e.IsVerified, e.IsActive })
                    .HasDatabaseName("idx_tenant_domains_host_lookup");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TenantCustomization>(entity =>
            {
                entity.ToTable("tenant_customizations");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Surface).IsRequired().HasMaxLength(16).HasColumnName("surface");
                entity.Property(e => e.PrimaryColor).HasMaxLength(32);
                entity.Property(e => e.SecondaryColor).HasMaxLength(32);
                entity.Property(e => e.BackgroundColor).HasMaxLength(32);
                entity.Property(e => e.TextColor).HasMaxLength(32);
                entity.Property(e => e.FontFamily).HasMaxLength(128);
                entity.Property(e => e.LogoUrl).HasMaxLength(2048);
                entity.Property(e => e.FaviconUrl).HasMaxLength(2048);
                entity.Property(e => e.PagesJson).IsRequired().HasColumnName("pages_json");
                entity.Property(e => e.FeaturesJson).IsRequired().HasColumnName("features_json");
                entity.Property(e => e.CustomCss).HasColumnName("custom_css");
                entity.Property(e => e.CustomJs).HasColumnName("custom_js");
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.Property(e => e.UpdatedAt).IsRequired();
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_tenant_customizations_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.Surface })
                    .IsUnique()
                    .HasDatabaseName("ux_tenant_customizations_tenant_surface");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TenantServiceStatus>(entity =>
            {
                entity.ToTable("tenant_service_statuses");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ServiceType).IsRequired().HasMaxLength(16);
                entity.Property(e => e.IsEnabled).IsRequired().HasDefaultValue(true);
                entity.Property(e => e.IsActive).IsRequired().HasDefaultValue(true);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(16).HasDefaultValue(TenantDigitalServiceStatuses.None);
                entity.Property(e => e.Url).HasMaxLength(2048);
                entity.Property(e => e.TemplateId).HasMaxLength(64);
                entity.Property(e => e.Customization);
                entity.Property(e => e.CustomPrice).HasColumnType("decimal(10,2)");
                entity.Property(e => e.DeactivatedByUserId).HasMaxLength(450);
                entity.Property(e => e.DeactivationReason).HasMaxLength(500);
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_tenant_service_statuses_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.ServiceType })
                    .IsUnique()
                    .HasDatabaseName("ux_tenant_service_statuses_tenant_type");
                entity.HasIndex(e => new { e.IsActive, e.IsEnabled })
                    .HasDatabaseName("idx_tenant_service_statuses_active_enabled");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_tenant_service_statuses_status");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<CashRegisterOpenRequest>(entity =>
            {
                entity.ToTable("cash_register_open_requests");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(16);
                entity.Property(e => e.RequestedByUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.RequestedAt).IsRequired();
                entity.Property(e => e.Note).HasMaxLength(500);
                entity.Property(e => e.ResolvedByUserId).HasMaxLength(450);
                entity.Property(e => e.ResolutionNote).HasMaxLength(500);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_cash_register_open_requests_tenant_id");
                entity.HasIndex(e => e.CashRegisterId).HasDatabaseName("idx_cash_register_open_requests_register_id");
                entity.HasIndex(e => new { e.TenantId, e.CashRegisterId, e.RequestedByUserId })
                    .IsUnique()
                    .HasDatabaseName("ux_cash_register_open_requests_pending_register_user")
                    .HasFilter("status = 'Pending'");
                entity.HasIndex(e => new { e.Status, e.RequestedAt })
                    .HasDatabaseName("idx_cash_register_open_requests_status_requested");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<MonatsbelegAutoRun>(entity =>
            {
                entity.ToTable("monatsbeleg_auto_runs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(16);
                entity.Property(e => e.LastError).HasMaxLength(500);
                entity.Property(e => e.CorrelationId).IsRequired().HasMaxLength(64);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_monatsbeleg_auto_runs_tenant_id");
                entity.HasIndex(e => e.CashRegisterId).HasDatabaseName("idx_monatsbeleg_auto_runs_register_id");
                entity.HasIndex(e => new { e.TenantId, e.CashRegisterId, e.Year, e.Month })
                    .IsUnique()
                    .HasDatabaseName("ux_monatsbeleg_auto_runs_register_period");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<DigitalServiceRequest>(entity =>
            {
                entity.ToTable("digital_service_requests");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ServiceType).IsRequired().HasMaxLength(16);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(16);
                entity.Property(e => e.RequestedByUserId).HasMaxLength(450);
                entity.Property(e => e.RequestedAt).IsRequired();
                entity.Property(e => e.Note).HasMaxLength(500);
                entity.Property(e => e.ResolvedByUserId).HasMaxLength(450);
                entity.Property(e => e.ResolutionNote).HasMaxLength(500);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_digital_service_requests_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.ServiceType })
                    .IsUnique()
                    .HasDatabaseName("ux_digital_service_requests_pending_tenant_type")
                    .HasFilter("status = 'Pending'");
                entity.HasIndex(e => new { e.Status, e.RequestedAt })
                    .HasDatabaseName("idx_digital_service_requests_status_requested");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<AdminUserFeedback>(entity =>
            {
                entity.ToTable("admin_user_feedback");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Category).IsRequired().HasMaxLength(32);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(32);
                entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Message).IsRequired().HasMaxLength(4000);
                entity.Property(e => e.PagePath).HasMaxLength(500);
                entity.Property(e => e.SubmittedByUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.SubmittedByDisplayName).HasMaxLength(200);
                entity.Property(e => e.CreatedAtUtc).IsRequired();
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
                entity.Property(e => e.ReviewedByUserId).HasMaxLength(450);
                entity.Property(e => e.ReviewerNote).HasMaxLength(1000);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_admin_user_feedback_tenant_id");
                entity.HasIndex(e => e.SubmittedByUserId).HasDatabaseName("idx_admin_user_feedback_submitted_by");
                entity.HasIndex(e => new { e.Status, e.CreatedAtUtc })
                    .HasDatabaseName("idx_admin_user_feedback_status_created");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<SupportTicket>(entity =>
            {
                entity.ToTable("support_tickets");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TicketNumber).IsRequired().HasMaxLength(20);
                entity.Property(e => e.Category).IsRequired().HasMaxLength(32);
                entity.Property(e => e.Priority).IsRequired().HasMaxLength(16);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(32);
                entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Message).IsRequired().HasMaxLength(4000);
                entity.Property(e => e.CreatedByUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.CreatedByDisplayName).HasMaxLength(200);
                entity.Property(e => e.AssignedToUserId).HasMaxLength(450);
                entity.Property(e => e.AssignedToDisplayName).HasMaxLength(200);
                entity.Property(e => e.CreatedAtUtc).IsRequired();
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
                entity.HasIndex(e => e.TicketNumber)
                    .IsUnique()
                    .HasDatabaseName("idx_support_tickets_ticket_number");
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_support_tickets_tenant_id");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_support_tickets_status");
                entity.HasIndex(e => e.CreatedAtUtc).HasDatabaseName("idx_support_tickets_created_at");
                entity.HasIndex(e => new { e.Status, e.CreatedAtUtc })
                    .HasDatabaseName("idx_support_tickets_status_created");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany(e => e.Messages)
                    .WithOne(m => m.Ticket)
                    .HasForeignKey(m => m.TicketId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<SupportTicketMessage>(entity =>
            {
                entity.ToTable("support_ticket_messages");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.AuthorUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.AuthorDisplayName).HasMaxLength(200);
                entity.Property(e => e.Body).IsRequired().HasMaxLength(4000);
                entity.Property(e => e.IsInternal).IsRequired().HasDefaultValue(false);
                entity.Property(e => e.CreatedAtUtc).IsRequired();
                entity.HasIndex(e => e.TicketId).HasDatabaseName("idx_support_ticket_messages_ticket_id");
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_support_ticket_messages_tenant_id");
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TenantSettingsHistory>(entity =>
            {
                entity.ToTable("tenant_settings_history");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.SettingType).IsRequired().HasMaxLength(32);
                entity.Property(e => e.OldValue).HasColumnType("jsonb");
                entity.Property(e => e.NewValue).HasColumnType("jsonb");
                entity.Property(e => e.Status).IsRequired().HasMaxLength(32);
                entity.Property(e => e.RequestedBy).IsRequired().HasMaxLength(450);
                entity.Property(e => e.ApprovedBy).HasMaxLength(450);
                entity.Property(e => e.RequestedAt).IsRequired();
                entity.Property(e => e.Reason).HasMaxLength(1000);
                entity.Property(e => e.Notes).HasMaxLength(2000);
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_tenant_settings_history_tenant_id");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_tenant_settings_history_status");
                entity.HasIndex(e => e.RequestedAt).HasDatabaseName("idx_tenant_settings_history_requested_at");
                entity.HasIndex(e => new { e.TenantId, e.SettingType, e.Status })
                    .HasDatabaseName("idx_tenant_settings_history_tenant_type_status");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TenantSetting>(entity =>
            {
                entity.ToTable("tenant_settings");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id");
                entity.Property(e => e.Key).HasColumnName("key").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Value).HasColumnName("value").IsRequired().HasMaxLength(4000);
                entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc");
                entity.Property(e => e.UpdatedByUserId).HasColumnName("updated_by_user_id").HasMaxLength(450);
                entity.HasIndex(e => e.Key);
                entity.HasIndex(e => new { e.TenantId, e.Key })
                    .IsUnique()
                    .HasFilter("tenant_id IS NOT NULL");
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade)
                    .IsRequired(false);
            });

            builder.Entity<PosPinAttempt>(entity =>
            {
                entity.ToTable("pos_pin_attempts");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.UserId)
                    .HasColumnName("user_id")
                    .HasMaxLength(450)
                    .IsRequired();
                entity.Property(e => e.FailedCount)
                    .HasColumnName("failed_count")
                    .HasDefaultValue(0);
                entity.Property(e => e.LastFailedAtUtc)
                    .HasColumnName("last_failed_at_utc");
                entity.Property(e => e.LockedUntilUtc)
                    .HasColumnName("locked_until_utc");
                entity.Property(e => e.CreatedAt)
                    .HasColumnName("created_at")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAt)
                    .HasColumnName("updated_at")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.IsActive)
                    .HasColumnName("is_active")
                    .HasDefaultValue(true);
                entity.HasIndex(e => new { e.TenantId, e.UserId })
                    .IsUnique()
                    .HasDatabaseName("ux_pos_pin_attempts_tenant_user");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<TenantLimits>(entity =>
            {
                entity.ToTable("tenant_limits");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.MaxActiveRegistersPerUser)
                    .HasColumnName("max_active_registers_per_user")
                    .HasDefaultValue(KasseAPI_Final.Models.TenantLimits.DefaultMaxActiveRegistersPerUser);
                entity.Property(e => e.MaxProductsPerTenant)
                    .HasColumnName("max_products_per_tenant")
                    .HasDefaultValue(KasseAPI_Final.Models.TenantLimits.DefaultMaxProductsPerTenant);
                entity.Property(e => e.MaxUsersPerTenant)
                    .HasColumnName("max_users_per_tenant")
                    .HasDefaultValue(KasseAPI_Final.Models.TenantLimits.DefaultMaxUsersPerTenant);
                entity.Property(e => e.DailyMaxTransactions)
                    .HasColumnName("daily_max_transactions")
                    .HasDefaultValue(KasseAPI_Final.Models.TenantLimits.DefaultDailyMaxTransactions);
                entity.Property(e => e.MaxTransactionAmount)
                    .HasColumnName("max_transaction_amount")
                    .HasColumnType("decimal(18,2)")
                    .HasDefaultValue(KasseAPI_Final.Models.TenantLimits.DefaultMaxTransactionAmount);
                entity.Property(e => e.DailyMaxRevenue)
                    .HasColumnName("daily_max_revenue")
                    .HasColumnType("decimal(18,2)")
                    .HasDefaultValue(KasseAPI_Final.Models.TenantLimits.DefaultDailyMaxRevenue);
                entity.Property(e => e.MaxBackupsPerTenant)
                    .HasColumnName("max_backups_per_tenant")
                    .HasDefaultValue(KasseAPI_Final.Models.TenantLimits.DefaultMaxBackupsPerTenant);
                entity.Property(e => e.MaxBackupSizeMb)
                    .HasColumnName("max_backup_size_mb")
                    .HasDefaultValue(KasseAPI_Final.Models.TenantLimits.DefaultMaxBackupSizeMb);
                entity.Property(e => e.MaxOfflineTransactions)
                    .HasColumnName("max_offline_transactions")
                    .HasDefaultValue(KasseAPI_Final.Models.TenantLimits.DefaultMaxOfflineTransactions);
                entity.Property(e => e.CreatedAt)
                    .HasColumnName("created_at")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAt)
                    .HasColumnName("updated_at")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.TenantId)
                    .IsUnique()
                    .HasDatabaseName("ux_tenant_limits_tenant_id");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<DeploymentRun>(entity =>
            {
                entity.ToTable("deployment_runs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Stage).HasColumnName("stage").IsRequired().HasMaxLength(32);
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(32);
                entity.Property(e => e.GitSha).HasColumnName("git_sha").HasMaxLength(64);
                entity.Property(e => e.GitRef).HasColumnName("git_ref").HasMaxLength(256);
                entity.Property(e => e.ImageTag).HasColumnName("image_tag").HasMaxLength(512);
                entity.Property(e => e.PreviousImageTag).HasColumnName("previous_image_tag").HasMaxLength(512);
                entity.Property(e => e.TenantIdsJson).HasColumnName("tenant_ids_json").HasMaxLength(4000);
                entity.Property(e => e.ErrorMessage).HasColumnName("error_message").HasMaxLength(2000);
                entity.Property(e => e.RunUrl).HasColumnName("run_url").HasMaxLength(1024);
                entity.Property(e => e.TriggeredBy).HasColumnName("triggered_by").HasMaxLength(200);
                entity.Property(e => e.SmokePassed).HasColumnName("smoke_passed");
                entity.Property(e => e.SmokeSummary).HasColumnName("smoke_summary").HasMaxLength(2000);
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc");
                entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc");
                entity.HasIndex(e => new { e.Stage, e.UpdatedAtUtc });
                entity.HasIndex(e => new { e.RunUrl, e.Stage });
            });

            builder.Entity<TenantDeploymentHistory>(entity =>
            {
                entity.ToTable("deployment_history");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id");
                entity.Property(e => e.Version).HasColumnName("version").IsRequired().HasMaxLength(512);
                entity.Property(e => e.PreviousVersion).HasColumnName("previous_version").HasMaxLength(512);
                entity.Property(e => e.Stage).HasColumnName("stage").IsRequired().HasMaxLength(32);
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(32);
                entity.Property(e => e.GitSha).HasColumnName("git_sha").HasMaxLength(64);
                entity.Property(e => e.RunUrl).HasColumnName("run_url").HasMaxLength(1024);
                entity.Property(e => e.TriggeredBy).HasColumnName("triggered_by").HasMaxLength(200);
                entity.Property(e => e.ErrorMessage).HasColumnName("error_message").HasMaxLength(2000);
                entity.Property(e => e.SmokePassed).HasColumnName("smoke_passed");
                entity.Property(e => e.DeployedAtUtc).HasColumnName("deployed_at_utc");
                entity.Property(e => e.SoakUntilUtc).HasColumnName("soak_until_utc");
                entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc");
                entity.HasIndex(e => new { e.TenantId, e.DeployedAtUtc });
                entity.HasIndex(e => new { e.Stage, e.Status });
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<DeploymentComplianceSignoff>(entity =>
            {
                entity.ToTable("deployment_compliance_signoffs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ImageTag).HasColumnName("image_tag").IsRequired().HasMaxLength(512);
                entity.Property(e => e.GitSha).HasColumnName("git_sha").HasMaxLength(64);
                entity.Property(e => e.Stage).HasColumnName("stage").IsRequired().HasMaxLength(32);
                entity.Property(e => e.ChecklistJson).HasColumnName("checklist_json").IsRequired().HasMaxLength(4000);
                entity.Property(e => e.SignedByUserId).HasColumnName("signed_by_user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.SignedByRole).HasColumnName("signed_by_role").HasMaxLength(100);
                entity.Property(e => e.SignedByDisplayName).HasColumnName("signed_by_display_name").HasMaxLength(200);
                entity.Property(e => e.Notes).HasColumnName("notes").HasMaxLength(2000);
                entity.Property(e => e.SignedAtUtc).HasColumnName("signed_at_utc");
                entity.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at_utc");
                entity.HasIndex(e => new { e.ImageTag, e.Stage, e.SignedAtUtc });
            });

            builder.Entity<MaintenanceNotification>(entity =>
            {
                entity.ToTable("maintenance_notifications");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Message).IsRequired().HasColumnType("text");
                entity.Property(e => e.Status).IsRequired().HasMaxLength(32);
                entity.Property(e => e.AffectedSystems).IsRequired().HasMaxLength(64);
                entity.Property(e => e.CreatedBy).IsRequired().HasMaxLength(450);
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.HasIndex(e => new { e.Status, e.ScheduledStartAt })
                    .HasDatabaseName("idx_maintenance_notifications_status_start");
                entity.HasIndex(e => e.ScheduledEndAt)
                    .HasDatabaseName("idx_maintenance_notifications_end");
                entity.HasMany(e => e.Acknowledgments)
                    .WithOne(a => a.Notification)
                    .HasForeignKey(a => a.NotificationId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<MaintenanceNotificationAcknowledgment>(entity =>
            {
                entity.ToTable("maintenance_notification_acknowledgments");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
                entity.HasIndex(e => new { e.NotificationId, e.UserId })
                    .IsUnique()
                    .HasDatabaseName("idx_maintenance_acks_notification_user");
                entity.HasIndex(e => e.UserId)
                    .HasDatabaseName("idx_maintenance_acks_user_id");
            });

            builder.Entity<SystemTimeSyncLog>(entity =>
            {
                entity.ToTable("system_time_sync_logs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.SyncTimeUtc).HasColumnName("sync_time_utc").IsRequired();
                entity.Property(e => e.SystemTimeUtc).HasColumnName("system_time_utc").IsRequired();
                entity.Property(e => e.NtpTimeUtc).HasColumnName("ntp_time_utc").IsRequired();
                entity.Property(e => e.OffsetSeconds).HasColumnName("offset_seconds").IsRequired();
                entity.Property(e => e.NtpServerUsed).HasColumnName("ntp_server_used").HasMaxLength(512).IsRequired();
                entity.Property(e => e.IsSuccess).HasColumnName("is_success").IsRequired();
                entity.Property(e => e.ErrorMessage).HasColumnName("error_message").HasMaxLength(2000);
                entity.HasIndex(e => e.SyncTimeUtc);
            });

            builder.Entity<NtpAdminSettings>(entity =>
            {
                entity.ToTable("ntp_admin_settings");
                entity.HasKey(e => e.Id);
            });

            // Admin-issued offline licenses: unique on the display key, indexed for audit lookups.
            builder.Entity<IssuedLicense>(entity =>
            {
                entity.ToTable("issued_licenses");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.LicenseKey).IsUnique();
                entity.HasIndex(e => e.IssuedAtUtc);
                entity.HasIndex(e => e.ExpiryAtUtc);
                entity.HasIndex(e => e.IsRevoked).HasFilter("is_revoked = TRUE");
                entity.HasIndex(e => e.IsDeleted).HasFilter("is_deleted = TRUE");
                entity.HasIndex(e => e.IsCancelled).HasFilter("is_cancelled = TRUE");
                entity.Property(e => e.IsCancelled).IsRequired();
                entity.Property(e => e.IsDeleted).IsRequired();
                entity.HasIndex(e => e.SupersededByLicenseId);
                entity.HasOne(e => e.SupersededByLicense)
                    .WithMany()
                    .HasForeignKey(e => e.SupersededByLicenseId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TransferredToLicenseId);
                entity.HasOne<IssuedLicense>()
                    .WithMany()
                    .HasForeignKey(e => e.TransferredToLicenseId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.Property(e => e.LicenseKey).IsRequired();
                entity.Property(e => e.CustomerName).IsRequired();
                entity.Property(e => e.SignedJwt).IsRequired();
                entity.Property(e => e.IssuedAtUtc).IsRequired();
                entity.Property(e => e.ExpiryAtUtc).IsRequired();
                entity.Property(e => e.FeaturesJson).HasMaxLength(4096);
            });

            builder.Entity<LicenseSale>(entity =>
            {
                entity.ToTable("license_sales");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_license_sales_tenant_id");
                entity.HasIndex(e => e.LicenseKey)
                    .IsUnique()
                    .HasDatabaseName("idx_license_sales_license_key");
                entity.HasIndex(e => e.InvoiceNumber)
                    .IsUnique()
                    .HasDatabaseName("idx_license_sales_invoice_number");
                entity.HasIndex(e => e.SoldAtUtc).HasDatabaseName("idx_license_sales_sold_at");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_license_sales_status");
                entity.HasIndex(e => e.ValidUntilUtc).HasDatabaseName("idx_license_sales_valid_until_utc");

                entity.Property(e => e.LicenseKey).HasMaxLength(100).IsRequired();
                entity.Property(e => e.LicensePlan).HasMaxLength(50).IsRequired();
                entity.Property(e => e.LicenseType).HasColumnName("license_type");
                entity.Property(e => e.Currency).HasMaxLength(3).HasDefaultValue("EUR").IsRequired();
                entity.Property(e => e.Status).HasMaxLength(20).HasDefaultValue(LicenseSaleStatuses.Active).IsRequired();
                entity.Property(e => e.InvoiceNumber).HasMaxLength(50).IsRequired();
                entity.Property(e => e.PriceNet).HasColumnType("decimal(10,2)").IsRequired();
                entity.Property(e => e.VatRate).HasColumnType("decimal(5,2)").HasDefaultValue(20.00m).IsRequired();
                entity.Property(e => e.VatAmount).HasColumnType("decimal(10,2)").IsRequired();
                entity.Property(e => e.PriceGross).HasColumnType("decimal(10,2)").IsRequired();
                entity.Property(e => e.ValidFromUtc).IsRequired();
                entity.Property(e => e.ValidUntilUtc).IsRequired();
                entity.Property(e => e.SoldAtUtc).IsRequired();
                entity.Property(e => e.SoldByUserId)
                    .IsRequired()
                    .HasMaxLength(450)
                    .HasConversion(AspNetUserIdConverter);
                entity.Property(e => e.CancelledByUserId)
                    .HasMaxLength(450)
                    .HasConversion(NullableAspNetUserIdConverter);
                entity.Property(e => e.ExtendedByUserId)
                    .HasMaxLength(450)
                    .HasConversion(NullableAspNetUserIdConverter);
                entity.Property(e => e.ConvertedFromTrial)
                    .HasColumnName("converted_from_trial")
                    .HasDefaultValue(false);
                entity.Property(e => e.RemainingTrialDaysAdded)
                    .HasColumnName("remaining_trial_days_added");
                entity.Property(e => e.TrialConvertedAtUtc)
                    .HasColumnName("trial_converted_at_utc");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<LicenseKeyMapping>(entity =>
            {
                entity.ToTable("license_key_mappings");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.OldLicenseKey)
                    .IsUnique()
                    .HasDatabaseName("idx_license_key_mappings_old_license_key");
                entity.HasIndex(e => e.NewLicenseKey)
                    .HasDatabaseName("idx_license_key_mappings_new_license_key");
                entity.Property(e => e.OldLicenseKey).HasMaxLength(100).IsRequired();
                entity.Property(e => e.NewLicenseKey).HasMaxLength(100).IsRequired();
                entity.Property(e => e.LicenseKind).HasMaxLength(16).IsRequired();
                entity.Property(e => e.SourceTable).HasMaxLength(32).IsRequired();
                entity.Property(e => e.CreatedAtUtc).IsRequired();
            });

            builder.Entity<Subscription>(entity =>
            {
                entity.ToTable("digital_service_subscriptions");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_digital_service_subscriptions_tenant_id");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_digital_service_subscriptions_status");
                entity.HasIndex(e => e.NextBillingDate).HasDatabaseName("idx_digital_service_subscriptions_next_billing");
                entity.HasIndex(e => new { e.TenantId, e.ServiceId, e.Status })
                    .HasDatabaseName("idx_digital_service_subscriptions_tenant_service_status");

                entity.Property(e => e.ServiceId).HasMaxLength(64).IsRequired();
                entity.Property(e => e.Status).HasMaxLength(20).HasDefaultValue(SubscriptionStatuses.Active).IsRequired();
                entity.Property(e => e.Currency).HasMaxLength(3).HasDefaultValue("EUR").IsRequired();
                entity.Property(e => e.Price).HasColumnType("decimal(10,2)").IsRequired();
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.Property(e => e.NextBillingDate).IsRequired();
                entity.Property(e => e.CreatedByUserId).HasMaxLength(450);
                entity.Property(e => e.CancelledByUserId).HasMaxLength(450);

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<OnlineOrder>(entity =>
            {
                entity.ToTable("online_orders");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_online_orders_tenant_id");
                entity.HasIndex(e => e.OrderStatus).HasDatabaseName("idx_online_orders_order_status");
                entity.HasIndex(e => e.PaymentStatus).HasDatabaseName("idx_online_orders_payment_status");
                entity.HasIndex(e => e.CreatedAt).HasDatabaseName("idx_online_orders_created_at");
                entity.HasIndex(e => new { e.TenantId, e.OrderNumber })
                    .IsUnique()
                    .HasDatabaseName("idx_online_orders_tenant_order_number");
                entity.HasIndex(e => new { e.TenantId, e.OrderStatus, e.CreatedAt })
                    .HasDatabaseName("idx_online_orders_tenant_status_created");

                entity.Property(e => e.OrderNumber).HasMaxLength(32).IsRequired();
                entity.Property(e => e.CustomerName).HasMaxLength(200).IsRequired();
                entity.Property(e => e.CustomerPhone).HasMaxLength(40).IsRequired();
                entity.Property(e => e.CustomerEmail).HasMaxLength(256);
                entity.Property(e => e.CustomerDeviceToken).HasMaxLength(512);
                entity.Property(e => e.OrderType).HasMaxLength(20).IsRequired();
                entity.Property(e => e.TableNumber).HasMaxLength(40);
                entity.Property(e => e.DeliveryAddress).HasMaxLength(500);
                entity.Property(e => e.Subtotal).HasColumnType("decimal(18,2)").IsRequired();
                entity.Property(e => e.Tax).HasColumnType("decimal(18,2)").IsRequired();
                entity.Property(e => e.Total).HasColumnType("decimal(18,2)").IsRequired();
                entity.Property(e => e.PaymentMethod).HasMaxLength(20).IsRequired();
                entity.Property(e => e.PaymentStatus).HasMaxLength(20)
                    .HasDefaultValue(OnlineOrderPaymentStatuses.Pending).IsRequired();
                entity.Property(e => e.OrderStatus).HasMaxLength(20)
                    .HasDefaultValue(OnlineOrderStatuses.Pending).IsRequired();
                entity.Property(e => e.Notes).HasMaxLength(1000);
                entity.Property(e => e.Source).HasMaxLength(20)
                    .HasDefaultValue(OnlineOrderSources.Web).IsRequired();
                entity.Property(e => e.PosCartId).HasMaxLength(50);
                entity.Property(e => e.StripePaymentIntentId).HasMaxLength(128);
                entity.Property(e => e.CreatedAt).IsRequired();

                entity.HasIndex(e => e.PosCartId).HasDatabaseName("idx_online_orders_pos_cart_id");
                entity.HasIndex(e => e.StripePaymentIntentId)
                    .HasDatabaseName("idx_online_orders_stripe_payment_intent_id");
                entity.HasIndex(e => e.CustomerId).HasDatabaseName("idx_online_orders_customer_id");

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(e => e.Items)
                    .WithOne(i => i.OnlineOrder)
                    .HasForeignKey(i => i.OnlineOrderId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasMany(e => e.StatusChanges)
                    .WithOne(c => c.OnlineOrder)
                    .HasForeignKey(c => c.OnlineOrderId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<OnlineOrderStatusChange>(entity =>
            {
                entity.ToTable("online_order_status_changes");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_online_order_status_changes_tenant_id");
                entity.HasIndex(e => e.OnlineOrderId).HasDatabaseName("idx_online_order_status_changes_order_id");
                entity.HasIndex(e => new { e.OnlineOrderId, e.ChangedAt })
                    .HasDatabaseName("idx_online_order_status_changes_order_changed");
                entity.Property(e => e.FromStatus).HasMaxLength(20).IsRequired();
                entity.Property(e => e.ToStatus).HasMaxLength(20).IsRequired();
                entity.Property(e => e.ActorUserId).HasMaxLength(450);
                entity.Property(e => e.Reason).HasMaxLength(200);
                entity.Property(e => e.ChangedAt).IsRequired();
            });

            builder.Entity<OnlineOrderItem>(entity =>
            {
                entity.ToTable("online_order_items");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.OnlineOrderId).HasDatabaseName("idx_online_order_items_order_id");
                entity.HasIndex(e => e.ProductId).HasDatabaseName("idx_online_order_items_product_id");

                entity.Property(e => e.ProductName).HasMaxLength(200).IsRequired();
                entity.Property(e => e.Quantity).IsRequired();
                entity.Property(e => e.Price).HasColumnType("decimal(18,2)").IsRequired();
                entity.Property(e => e.Total).HasColumnType("decimal(18,2)").IsRequired();

                entity.HasMany(e => e.Modifiers)
                    .WithOne(m => m.OnlineOrderItem)
                    .HasForeignKey(m => m.OnlineOrderItemId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<OnlineOrderItemModifier>(entity =>
            {
                entity.ToTable("online_order_item_modifiers");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.OnlineOrderItemId)
                    .HasDatabaseName("idx_online_order_item_modifiers_item_id");

                entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
                entity.Property(e => e.Price).HasColumnType("decimal(18,2)").IsRequired();
                entity.Property(e => e.Quantity).IsRequired().HasDefaultValue(1);
            });

            builder.Entity<BillingAuditLog>(entity =>
            {
                entity.ToTable("billing_audit_log");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_billing_audit_log_tenant_id");
                entity.HasIndex(e => e.UserId);
                entity.HasIndex(e => e.Action).HasDatabaseName("idx_billing_audit_log_action");
                entity.HasIndex(e => e.TimestampUtc).HasDatabaseName("idx_billing_audit_log_timestamp_utc");
                entity.HasIndex(e => e.SaleId).HasDatabaseName("idx_billing_audit_log_sale_id");

                entity.Property(e => e.Action).HasMaxLength(50).IsRequired();
                entity.Property(e => e.Details).HasColumnType("jsonb");
                entity.Property(e => e.UserId)
                    .IsRequired()
                    .HasMaxLength(450)
                    .HasConversion(AspNetUserIdConverter);
                entity.Property(e => e.TimestampUtc).IsRequired();

                entity.HasOne(e => e.Sale)
                    .WithMany()
                    .HasForeignKey(e => e.SaleId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<CommunicationLog>(entity =>
            {
                entity.ToTable("communication_log");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Email).IsRequired().HasMaxLength(320);
                entity.Property(e => e.Subject).IsRequired().HasMaxLength(500);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
                entity.Property(e => e.ErrorMessage).HasMaxLength(2000);
                entity.Property(e => e.SentAt).IsRequired();
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => e.SentAt);
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<SubscriptionInvoice>(entity =>
            {
                entity.ToTable("subscription_invoices");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.InvoiceNumber).IsRequired().HasMaxLength(40);
                entity.Property(e => e.Currency).IsRequired().HasMaxLength(3);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
                entity.Property(e => e.PdfPath).HasMaxLength(500);
                entity.Property(e => e.PaymentMethod).HasMaxLength(32);
                entity.Property(e => e.PaymentReference).HasMaxLength(100);
                entity.Property(e => e.VoidReason).HasMaxLength(500);
                entity.Property(e => e.AmountNet).HasColumnType("numeric(18,2)");
                entity.Property(e => e.VatRate).HasColumnType("numeric(5,2)");
                entity.Property(e => e.AmountVat).HasColumnType("numeric(18,2)");
                entity.Property(e => e.AmountGross).HasColumnType("numeric(18,2)");
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => e.InvoiceNumber).IsUnique();
                entity.HasIndex(e => new { e.TenantId, e.PeriodStartUtc, e.PeriodEndUtc }).IsUnique();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TenantOnboardingStatus>(entity =>
            {
                entity.ToTable("tenant_onboarding_status");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Step).IsRequired().HasMaxLength(40);
                entity.Property(e => e.CompletedByUserId).HasMaxLength(450);
                entity.HasIndex(e => new { e.TenantId, e.Step }).IsUnique();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<BillingBackupHistory>(entity =>
            {
                entity.ToTable("billing_backup_history");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.SaleId).HasDatabaseName("idx_billing_backup_sale_id");
                entity.HasIndex(e => e.BackupRunId).HasDatabaseName("idx_billing_backup_backup_run_id");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_billing_backup_status");
                entity.HasIndex(e => e.RetentionUntilUtc).HasDatabaseName("idx_billing_backup_retention");

                entity.Property(e => e.BackupRunId).HasMaxLength(50).IsRequired();
                entity.Property(e => e.BackupType).HasMaxLength(20).IsRequired();
                entity.Property(e => e.Status).HasMaxLength(20).HasDefaultValue(BillingBackupStatuses.Success).IsRequired();
                entity.Property(e => e.BackupPath).HasMaxLength(500).IsRequired();
                entity.Property(e => e.FileHash).HasMaxLength(64).IsRequired();
                entity.Property(e => e.RecordCount).HasDefaultValue(0);
                entity.Property(e => e.StartedAtUtc).IsRequired();
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.Property(e => e.TriggeredByUserId)
                    .HasMaxLength(450)
                    .HasConversion(NullableAspNetUserIdConverter);

                entity.HasOne(e => e.Sale)
                    .WithMany()
                    .HasForeignKey(e => e.SaleId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<LicenseReminder>(entity =>
            {
                entity.ToTable("license_reminders");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_license_reminders_tenant_id");
                entity.HasIndex(e => e.ReminderDateUtc).HasDatabaseName("idx_license_reminders_reminder_date");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_license_reminders_status");
                entity.HasIndex(e => e.LicenseSaleId).HasDatabaseName("idx_license_reminders_license_sale_id");

                entity.Property(e => e.ReminderDateUtc).IsRequired();
                entity.Property(e => e.ReminderType).HasMaxLength(20).HasDefaultValue(LicenseReminderTypes.Expiry).IsRequired();
                entity.Property(e => e.Status).HasMaxLength(20).HasDefaultValue(LicenseReminderStatuses.Pending).IsRequired();

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.LicenseSale)
                    .WithMany()
                    .HasForeignKey(e => e.LicenseSaleId)
                    .OnDelete(DeleteBehavior.Restrict);
                // LicenseSale has a tenant query filter; LicenseReminder is not ITenantEntity.
                // Optional navigation avoids EF filter-interaction warnings (FK column stays required).
                entity.Navigation(e => e.LicenseSale).IsRequired(false);
            });

            builder.Entity<InvoiceSequence>(entity =>
            {
                entity.ToTable("invoice_sequences");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => new { e.Year, e.Month }).IsUnique();
                entity.Property(e => e.Year).IsRequired();
                entity.Property(e => e.Month).IsRequired();
                entity.Property(e => e.LastSequence).IsRequired();
                entity.Property(e => e.UpdatedAt).IsRequired();
            });

            builder.Entity<ActivatedLicense>(entity =>
            {
                entity.ToTable("activated_licenses");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => new { e.MachineFingerprint, e.LicenseKey }).IsUnique();
                entity.HasIndex(e => e.ValidUntilUtc);
                entity.HasIndex(e => e.ActivatedAtUtc);
                entity.HasIndex(e => e.LastSeenAtUtc);
                entity.HasIndex(e => e.IsActive);
                entity.Property(e => e.LicenseKey).IsRequired().HasMaxLength(64);
                entity.Property(e => e.CustomerName).HasMaxLength(256);
                entity.Property(e => e.MachineFingerprint).HasMaxLength(128);
                entity.Property(e => e.ValidUntilUtc).IsRequired();
                entity.Property(e => e.ActivatedAtUtc).IsRequired();
                entity.Property(e => e.LastSeenAtUtc).IsRequired();
                entity.Property(e => e.IsActive).IsRequired();
                entity.Property(e => e.CreatedByUserId);
                entity.Property(e => e.FeaturesJson).HasMaxLength(4096);
            });

            builder.Entity<LicenseActivationAttempt>(entity =>
            {
                entity.ToTable("license_activation_attempts");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.ActivatedAtUtc);
                entity.HasIndex(e => e.ActivationStatus);
                entity.HasIndex(e => new { e.LicenseKey, e.ActivatedAtUtc });
                entity.HasIndex(e => e.MachineFingerprint);
                entity.Property(e => e.LicenseKey).IsRequired().HasMaxLength(64);
                entity.Property(e => e.MachineFingerprint).IsRequired().HasMaxLength(128);
                entity.Property(e => e.ActivationStatus).IsRequired();
                entity.Property(e => e.FailureReason).HasMaxLength(4000);
                entity.Property(e => e.ClientIp).HasMaxLength(45);
                entity.Property(e => e.UserAgent).HasMaxLength(500);
                entity.Property(e => e.ActivatedAtUtc).IsRequired();
            });

            // SystemSettings configuration
            builder.Entity<SystemSettings>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId).IsUnique();
                entity.Property(e => e.CompanyName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.CompanyAddress).IsRequired().HasMaxLength(200);
                entity.Property(e => e.CompanyPhone).HasMaxLength(20);
                entity.Property(e => e.CompanyEmail).HasMaxLength(100);
                entity.Property(e => e.CompanyTaxNumber).IsRequired().HasMaxLength(20);
                entity.Property(e => e.DefaultLanguage).IsRequired().HasMaxLength(10);
                entity.Property(e => e.DefaultCurrency).IsRequired().HasMaxLength(3);
                entity.Property(e => e.TimeZone).IsRequired().HasMaxLength(50);
                entity.Property(e => e.DateFormat).IsRequired().HasMaxLength(20);
                entity.Property(e => e.TimeFormat).IsRequired().HasMaxLength(20);
                entity.Property(e => e.DecimalPlaces).IsRequired();
                entity.Property(e => e.TaxRates)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? new Dictionary<string, decimal>() : JsonSerializer.Deserialize<Dictionary<string, decimal>>(v)!,
                        JsonCollectionComparer<Dictionary<string, decimal>>());
                entity.Property(e => e.ReceiptTemplate).HasMaxLength(50);
                entity.Property(e => e.InvoicePrefix).HasMaxLength(10);
                entity.Property(e => e.ReceiptPrefix).HasMaxLength(10);
                entity.Property(e => e.AutoBackup).IsRequired();
                entity.Property(e => e.BackupFrequency).IsRequired();
                entity.Property(e => e.MaxBackupFiles).IsRequired();
                entity.Property(e => e.LastBackup);
                entity.Property(e => e.EmailNotifications).IsRequired();
                entity.Property(e => e.SmsNotifications).IsRequired();
                entity.Property(e => e.EmailSettings)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => v == null ? "{}" : JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(v),
                        JsonCollectionComparer<Dictionary<string, string>>());
                entity.Property(e => e.SmsSettings)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => v == null ? "{}" : JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(v),
                        JsonCollectionComparer<Dictionary<string, string>>());
                entity.Property(e => e.SessionTimeoutMinutes).HasColumnName("session_timeout_minutes").IsRequired();
                entity.Property(e => e.SessionWarningBeforeTimeoutMinutes).HasColumnName("session_warning_before_timeout_minutes").IsRequired();
                entity.Property(e => e.KeepCartAfterTimeout).HasColumnName("keep_cart_after_timeout").IsRequired();
                entity.Property(e => e.SessionIdleTimeoutEnabled).HasColumnName("session_idle_timeout_enabled").IsRequired();
                entity.Property(e => e.OnlineCheckoutPaymentMethods)
                    .HasColumnName("online_checkout_payment_methods")
                    .HasMaxLength(100);

                entity.HasIndex(e => new { e.TenantId, e.CompanyTaxNumber }).IsUnique();
            });

            builder.Entity<CashRegisterSettings>(entity =>
            {
                entity.HasKey(e => e.TenantId);
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.Property(e => e.EffectiveDefaultOnPosEntry).IsRequired().HasDefaultValue(true);
                entity.Property(e => e.AutoOpenSoleClosedRegister).IsRequired().HasDefaultValue(false);
                entity.Property(e => e.AutoOpenAssignedClosedRegister).IsRequired().HasDefaultValue(false);
                entity.Property(e => e.DefaultAutoOpenOpeningBalance).IsRequired().HasColumnType("decimal(18,2)").HasDefaultValue(0m);
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
            });

            // AuditLog: table audit_logs with snake_case columns everywhere (PostgreSQL default; no quoted identifiers).
            // User navigation ignored so EF never joins AspNetUsers.
            builder.Entity<AuditLog>(entity =>
            {
                entity.ToTable("audit_logs");
                entity.Ignore(e => e.User);
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at");
                entity.Property(e => e.CreatedBy).HasColumnName("created_by");
                entity.Property(e => e.UpdatedBy).HasColumnName("updated_by");
                entity.Property(e => e.IsActive).HasColumnName("is_active");
                entity.Property(e => e.Action).IsRequired().HasMaxLength(50).HasColumnName("action");
                entity.Property(e => e.Amount).HasColumnType("decimal(18,2)").HasColumnName("amount");
                entity.Property(e => e.CorrelationId).HasMaxLength(100).HasColumnName("correlation_id");
                entity.Property(e => e.Description).HasMaxLength(500).HasColumnName("description");
                entity.Property(e => e.Endpoint).HasMaxLength(100).HasColumnName("endpoint");
                entity.Property(e => e.EntityId).IsRequired(false).HasColumnName("entity_id");
                entity.Property(e => e.EntityName).HasMaxLength(100).HasColumnName("entity_name");
                entity.Property(e => e.EntityType).IsRequired().HasMaxLength(100).HasColumnName("entity_type");
                entity.Property(e => e.ErrorDetails).HasMaxLength(500).HasColumnName("error_details");
                entity.Property(e => e.HttpMethod).HasMaxLength(10).HasColumnName("http_method");
                entity.Property(e => e.HttpStatusCode).HasColumnName("http_status_code");
                entity.Property(e => e.IpAddress).HasMaxLength(45).HasColumnName("ip_address");
                entity.Property(e => e.NewValues).HasMaxLength(4000).HasColumnName("new_values");
                entity.Property(e => e.Notes).HasMaxLength(500).HasColumnName("notes");
                entity.Property(e => e.OldValues).HasMaxLength(4000).HasColumnName("old_values");
                entity.Property(e => e.PaymentMethod).HasMaxLength(50).HasColumnName("payment_method");
                entity.Property(e => e.ProcessingTimeMs).HasColumnName("processing_time_ms");
                entity.Property(e => e.RequestData).HasMaxLength(4000).HasColumnName("request_data");
                entity.Property(e => e.ResponseData).HasMaxLength(4000).HasColumnName("response_data");
                entity.Property(e => e.SessionId).IsRequired().HasMaxLength(100).HasColumnName("session_id");
                entity.Property(e => e.Status).IsRequired().HasColumnName("status");
                entity.Property(e => e.Timestamp).IsRequired().HasColumnName("timestamp");
                entity.Property(e => e.TransactionId).HasMaxLength(100).HasColumnName("transaction_id");
                entity.Property(e => e.TseSignature).HasMaxLength(500).HasColumnName("tse_signature");
                entity.Property(e => e.UserAgent).HasMaxLength(500).HasColumnName("user_agent");
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450).HasColumnName("user_id");
                entity.Property(e => e.UserEmail).HasMaxLength(256).HasColumnName("user_email");
                if (Database.IsNpgsql())
                {
                    entity.Property(e => e.SearchVector)
                        .HasColumnName("search_vector")
                        .HasColumnType("tsvector")
                        .HasComputedColumnSql(AuditLogSearchVector.StoredExpression, stored: true);
                    entity.HasIndex(e => e.SearchVector)
                        .HasMethod("GIN")
                        .HasDatabaseName("ix_audit_logs_search_vector");
                }
                else
                {
                    entity.Ignore(e => e.SearchVector);
                }
                entity.Property(e => e.UserRole).IsRequired().HasMaxLength(50).HasColumnName("user_role");
                entity.Property(e => e.ActorDisplayName).HasMaxLength(200).HasColumnName("actor_display_name");
                entity.Property(e => e.Changes).HasColumnType("jsonb").HasColumnName("changes");
                entity.Property(e => e.Metadata).HasColumnType("jsonb").HasColumnName("metadata");
                entity.Property(e => e.ActionType).HasColumnName("action_type");
                entity.Property(e => e.ImpersonatedBy).HasMaxLength(450).HasColumnName("impersonated_by");
                entity.Property(e => e.ImpersonatedTenantId).HasColumnName("impersonated_tenant");

                entity.HasIndex(e => e.ImpersonatedTenantId);
                entity.HasIndex(e => e.ImpersonatedBy);

                entity.HasIndex(e => e.Timestamp);
                entity.HasIndex(e => e.Action);
                entity.HasIndex(e => e.EntityType);
                entity.HasIndex(e => e.EntityId);
                entity.HasIndex(e => e.UserId);

                // Tenant-scoped list + user lifecycle queries (ORDER BY timestamp DESC)
                entity.HasIndex(e => new { e.TenantId, e.Timestamp })
                    .IsDescending(false, true);
                entity.HasIndex(e => new { e.EntityType, e.EntityName, e.Timestamp })
                    .IsDescending(false, false, true);
                entity.HasIndex(e => new { e.EntityType, e.EntityId, e.Timestamp })
                    .IsDescending(false, false, true);
            });

            builder.Entity<VerticalProfile>(entity =>
            {
                entity.ToTable("vertical_profiles");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").HasMaxLength(64);
                entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
                entity.Property(e => e.PosFeatures)
                    .HasColumnName("pos_features")
                    .HasColumnType("jsonb")
                    .IsRequired();
                entity.Property(e => e.RequiredFields)
                    .HasColumnName("required_fields")
                    .HasColumnType("jsonb")
                    .IsRequired();
                entity.Property(e => e.OptionalFields)
                    .HasColumnName("optional_fields")
                    .HasColumnType("jsonb")
                    .IsRequired();
                entity.Property(e => e.PosLayout)
                    .HasColumnName("pos_layout")
                    .HasMaxLength(32)
                    .IsRequired();
                entity.Property(e => e.IsActive)
                    .HasColumnName("is_active")
                    .HasDefaultValue(true);
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.IsActive)
                    .HasDatabaseName("idx_vertical_profiles_is_active");
                entity.HasData(VerticalProfileSeedData.All);
            });

            builder.Entity<VerticalProfileOverride>(entity =>
            {
                entity.ToTable("vertical_profile_overrides");
                entity.HasKey(e => e.ProfileId);
                entity.Property(e => e.ProfileId).HasColumnName("profile_id").HasMaxLength(64);
                entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
                entity.Property(e => e.PosFeaturesJson)
                    .HasColumnName("pos_features_json")
                    .HasColumnType("jsonb")
                    .IsRequired();
                entity.Property(e => e.RequiredFieldsJson)
                    .HasColumnName("required_fields_json")
                    .HasColumnType("jsonb")
                    .IsRequired();
                entity.Property(e => e.OptionalFieldsJson)
                    .HasColumnName("optional_fields_json")
                    .HasColumnType("jsonb")
                    .IsRequired();
                entity.Property(e => e.PosLayout)
                    .HasColumnName("pos_layout")
                    .HasMaxLength(32)
                    .IsRequired();
                entity.Property(e => e.IsDeleted)
                    .HasColumnName("is_deleted")
                    .HasDefaultValue(false);
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
            });

            builder.Entity<ProductImei>(entity =>
            {
                entity.ToTable("product_imeis");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.ProductId)
                    .HasColumnName("product_id")
                    .IsRequired();
                entity.Property(e => e.Imei)
                    .HasColumnName("imei")
                    .HasMaxLength(20)
                    .IsRequired();
                entity.Property(e => e.Status).HasColumnName("status");
                entity.Property(e => e.SoldPaymentId).HasColumnName("sold_payment_id");
                entity.Property(e => e.WarrantyMonths).HasColumnName("warranty_months");
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.SoldAtUtc).HasColumnName("sold_at_utc");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("ix_product_imeis_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.Imei })
                    .IsUnique()
                    .HasDatabaseName("ux_product_imeis_tenant_imei");
                entity.HasIndex(e => new { e.TenantId, e.ProductId, e.Status })
                    .HasDatabaseName("ix_product_imeis_tenant_product_status");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Product)
                    .WithMany(p => p.Imeis)
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.SoldPayment)
                    .WithMany()
                    .HasForeignKey(e => e.SoldPaymentId)
                    .OnDelete(DeleteBehavior.SetNull)
                    .IsRequired(false);
            });

            builder.Entity<ProductVariant>(entity =>
            {
                entity.ToTable("product_variants");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.ProductId)
                    .HasColumnName("product_id")
                    .IsRequired();
                entity.Property(e => e.Sku)
                    .HasColumnName("sku")
                    .HasMaxLength(64)
                    .IsRequired();
                entity.Property(e => e.VariantLabel)
                    .HasColumnName("variant_label")
                    .HasMaxLength(128)
                    .IsRequired();
                entity.Property(e => e.PriceDelta)
                    .HasColumnName("price_delta")
                    .HasPrecision(18, 2)
                    .HasDefaultValue(0m);
                entity.Property(e => e.Stock)
                    .HasColumnName("stock")
                    .HasDefaultValue(0);
                entity.Property(e => e.IsActive)
                    .HasColumnName("is_active")
                    .HasDefaultValue(true);
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("ix_product_variants_tenant_id");
                entity.HasIndex(e => e.ProductId)
                    .HasDatabaseName("ix_product_variants_product_id");
                entity.HasIndex(e => new { e.TenantId, e.Sku })
                    .IsUnique()
                    .HasDatabaseName("ux_product_variants_tenant_sku");
                entity.HasIndex(e => new { e.ProductId, e.VariantLabel })
                    .IsUnique()
                    .HasDatabaseName("ux_product_variants_product_label");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Product)
                    .WithMany(p => p.Variants)
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<Room>(entity =>
            {
                entity.ToTable("rooms");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.Number)
                    .HasColumnName("number")
                    .HasMaxLength(32)
                    .IsRequired();
                entity.Property(e => e.Type)
                    .HasColumnName("type")
                    .HasMaxLength(64)
                    .IsRequired();
                entity.Property(e => e.Capacity).HasColumnName("capacity");
                entity.Property(e => e.Status)
                    .HasColumnName("status")
                    .HasDefaultValue(RoomStatus.Available);
                entity.Property(e => e.IsActive)
                    .HasColumnName("is_active")
                    .HasDefaultValue(true);
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("ix_rooms_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.Number })
                    .IsUnique()
                    .HasDatabaseName("ux_rooms_tenant_number");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<PosTable>(entity =>
            {
                entity.ToTable("pos_tables");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.Number)
                    .HasColumnName("number")
                    .IsRequired();
                entity.Property(e => e.Name)
                    .HasColumnName("name")
                    .HasMaxLength(64);
                entity.Property(e => e.X)
                    .HasColumnName("x")
                    .HasDefaultValue(0);
                entity.Property(e => e.Y)
                    .HasColumnName("y")
                    .HasDefaultValue(0);
                entity.Property(e => e.Width)
                    .HasColumnName("width")
                    .HasDefaultValue(120);
                entity.Property(e => e.Height)
                    .HasColumnName("height")
                    .HasDefaultValue(80);
                entity.Property(e => e.IsActive)
                    .HasColumnName("is_active")
                    .HasDefaultValue(true);
                entity.Property(e => e.CreatedAt)
                    .HasColumnName("created_at")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAt)
                    .HasColumnName("updated_at")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("ix_pos_tables_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.Number })
                    .IsUnique()
                    .HasDatabaseName("ux_pos_tables_tenant_number");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<UserTableLayout>(entity =>
            {
                entity.ToTable("user_table_layouts", t =>
                {
                    t.HasCheckConstraint(
                        "CK_user_table_layouts_geometry",
                        "(x IS NULL AND y IS NULL AND width IS NULL AND height IS NULL) OR (x IS NOT NULL AND y IS NOT NULL AND width IS NOT NULL AND height IS NOT NULL AND width >= 44 AND width <= 400 AND height >= 44 AND height <= 400)");
                });
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.UserId)
                    .HasColumnName("user_id")
                    .HasMaxLength(450)
                    .IsRequired();
                entity.Property(e => e.PosTableId)
                    .HasColumnName("pos_table_id")
                    .IsRequired();
                entity.Property(e => e.Name)
                    .HasColumnName("name")
                    .HasMaxLength(64);
                entity.Property(e => e.X).HasColumnName("x");
                entity.Property(e => e.Y).HasColumnName("y");
                entity.Property(e => e.Width).HasColumnName("width");
                entity.Property(e => e.Height).HasColumnName("height");
                entity.Property(e => e.CreatedAt)
                    .HasColumnName("created_at")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAt)
                    .HasColumnName("updated_at")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => new { e.TenantId, e.UserId })
                    .HasDatabaseName("ix_user_table_layouts_tenant_user");
                entity.HasIndex(e => new { e.TenantId, e.UserId, e.PosTableId })
                    .IsUnique()
                    .HasDatabaseName("ux_user_table_layouts_tenant_user_table");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.PosTable)
                    .WithMany()
                    .HasForeignKey(e => e.PosTableId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<HairSalonCampaign>(entity =>
            {
                entity.ToTable("hair_salon_campaigns");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.Name)
                    .HasColumnName("name")
                    .HasMaxLength(255)
                    .IsRequired();
                entity.Property(e => e.DiscountPercent)
                    .HasColumnName("discount_percent")
                    .HasColumnType("decimal(5,2)")
                    .IsRequired();
                entity.Property(e => e.AppliesToProductIds)
                    .HasColumnName("applies_to_product_ids")
                    .HasColumnType("jsonb");
                entity.Property(e => e.ValidFromUtc)
                    .HasColumnName("valid_from_utc")
                    .IsRequired();
                entity.Property(e => e.ValidUntilUtc)
                    .HasColumnName("valid_until_utc")
                    .IsRequired();
                entity.Property(e => e.IsActive)
                    .HasColumnName("is_active")
                    .HasDefaultValue(true)
                    .IsRequired();
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("ix_hair_salon_campaigns_tenant_id");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<GuestFolio>(entity =>
            {
                entity.ToTable("guest_folios");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.CustomerId)
                    .HasColumnName("customer_id")
                    .IsRequired();
                entity.Property(e => e.RoomId)
                    .HasColumnName("room_id")
                    .IsRequired();
                entity.Property(e => e.CheckIn).HasColumnName("check_in");
                entity.Property(e => e.CheckOut).HasColumnName("check_out");
                entity.Property(e => e.Status)
                    .HasColumnName("status")
                    .HasDefaultValue(GuestFolioStatus.Open);
                entity.Property(e => e.Balance)
                    .HasColumnName("balance")
                    .HasColumnType("decimal(18,2)");
                entity.Property(e => e.Notes).HasColumnName("notes");
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("ix_guest_folios_tenant_id");
                entity.HasIndex(e => e.RoomId)
                    .HasDatabaseName("ix_guest_folios_room_id");
                entity.HasIndex(e => new { e.TenantId, e.RoomId })
                    .HasDatabaseName("ix_guest_folios_tenant_room");
                entity.HasIndex(e => e.CustomerId)
                    .HasDatabaseName("ix_guest_folios_customer_id");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Customer)
                    .WithMany()
                    .HasForeignKey(e => e.CustomerId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Room)
                    .WithMany(room => room.Folios)
                    .HasForeignKey(e => e.RoomId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasMany(e => e.Items)
                    .WithOne(i => i.Folio)
                    .HasForeignKey(i => i.FolioId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<GuestFolioItem>(entity =>
            {
                entity.ToTable("guest_folio_items");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.FolioId)
                    .HasColumnName("folio_id")
                    .IsRequired();
                entity.Property(e => e.PaymentDetailId).HasColumnName("payment_detail_id");
                entity.Property(e => e.Description)
                    .HasColumnName("description")
                    .HasMaxLength(255)
                    .IsRequired();
                entity.Property(e => e.Amount)
                    .HasColumnName("amount")
                    .HasColumnType("decimal(10,2)");
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.FolioId)
                    .HasDatabaseName("ix_guest_folio_items_folio_id");
                entity.HasIndex(e => e.PaymentDetailId)
                    .HasDatabaseName("ix_guest_folio_items_payment_detail_id");
                entity.HasOne(e => e.Folio)
                    .WithMany(folio => folio.Items)
                    .HasForeignKey(e => e.FolioId)
                    .OnDelete(DeleteBehavior.Cascade);
                // GuestFolio has a tenant query filter; GuestFolioItem is not ITenantEntity.
                // Optional navigation avoids the filter-interaction warning (folio_id stays required).
                entity.Navigation(e => e.Folio).IsRequired(false);
                entity.HasOne(e => e.PaymentDetail)
                    .WithMany()
                    .HasForeignKey(e => e.PaymentDetailId)
                    .OnDelete(DeleteBehavior.SetNull)
                    .IsRequired(false);
            });

            builder.Entity<RoomMinibarItem>(entity =>
            {
                entity.ToTable("room_minibar_items");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.RoomId)
                    .HasColumnName("room_id")
                    .IsRequired();
                entity.Property(e => e.ProductId).HasColumnName("product_id");
                entity.Property(e => e.Description)
                    .HasColumnName("description")
                    .HasMaxLength(255)
                    .IsRequired();
                entity.Property(e => e.Quantity).HasColumnName("quantity");
                entity.Property(e => e.UnitPrice)
                    .HasColumnName("unit_price")
                    .HasColumnType("decimal(10,2)");
                entity.Property(e => e.Status)
                    .HasColumnName("status")
                    .HasConversion<string>()
                    .HasMaxLength(16);
                entity.Property(e => e.ChargedFolioId).HasColumnName("charged_folio_id");
                entity.Property(e => e.ChargedAtUtc).HasColumnName("charged_at_utc");
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => new { e.TenantId, e.Id })
                    .IsUnique()
                    .HasDatabaseName("ux_room_minibar_items_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.RoomId, e.Status })
                    .HasDatabaseName("ix_room_minibar_items_tenant_room_status");
                entity.HasIndex(e => e.ProductId)
                    .HasDatabaseName("ix_room_minibar_items_product_id");
                entity.HasIndex(e => e.ChargedFolioId)
                    .HasDatabaseName("ix_room_minibar_items_charged_folio_id");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Room)
                    .WithMany()
                    .HasForeignKey(e => e.RoomId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .IsRequired(false);
                entity.HasOne(e => e.ChargedFolio)
                    .WithMany()
                    .HasForeignKey(e => e.ChargedFolioId)
                    .OnDelete(DeleteBehavior.SetNull)
                    .IsRequired(false);
            });

            builder.Entity<TicketRedemption>(entity =>
            {
                entity.ToTable("ticket_redemptions");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.PaymentDetailId).HasColumnName("payment_detail_id");
                entity.Property(e => e.TicketCode)
                    .HasColumnName("ticket_code")
                    .HasMaxLength(64)
                    .IsRequired();
                entity.Property(e => e.TicketCodeHash)
                    .HasColumnName("ticket_code_hash")
                    .HasMaxLength(128)
                    .IsRequired();
                entity.Property(e => e.Status).HasColumnName("status");
                entity.Property(e => e.ValidFromUtc).HasColumnName("valid_from_utc");
                entity.Property(e => e.ValidUntilUtc).HasColumnName("valid_until_utc");
                entity.Property(e => e.RedeemedAtUtc).HasColumnName("redeemed_at_utc");
                entity.Property(e => e.RedeemedByUserId)
                    .HasColumnName("redeemed_by_user_id")
                    .HasMaxLength(450);
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("ix_ticket_redemptions_tenant_id");
                entity.HasIndex(e => e.TicketCode)
                    .HasDatabaseName("ix_ticket_redemptions_ticket_code");
                entity.HasIndex(e => e.PaymentDetailId)
                    .HasDatabaseName("ix_ticket_redemptions_payment_detail_id");
                entity.HasIndex(e => new { e.TenantId, e.TicketCodeHash })
                    .IsUnique()
                    .HasDatabaseName("ux_ticket_redemptions_tenant_code_hash");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.PaymentDetail)
                    .WithMany()
                    .HasForeignKey(e => e.PaymentDetailId)
                    .OnDelete(DeleteBehavior.SetNull)
                    .IsRequired(false);
                entity.Property(e => e.EventId).HasColumnName("event_id");
                entity.Property(e => e.SeatId).HasColumnName("seat_id");
                entity.HasIndex(e => e.EventId)
                    .HasDatabaseName("ix_ticket_redemptions_event_id");
                entity.HasIndex(e => e.SeatId)
                    .HasDatabaseName("ix_ticket_redemptions_seat_id");
                entity.HasOne(e => e.Event)
                    .WithMany()
                    .HasForeignKey(e => e.EventId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .IsRequired(false);
                entity.HasOne(e => e.Seat)
                    .WithMany()
                    .HasForeignKey(e => e.SeatId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .IsRequired(false);
            });

            builder.Entity<TicketEvent>(entity =>
            {
                entity.ToTable("ticket_events");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(255).IsRequired();
                entity.Property(e => e.StartAtUtc).HasColumnName("start_at_utc");
                entity.Property(e => e.EndAtUtc).HasColumnName("end_at_utc");
                entity.Property(e => e.Venue).HasColumnName("venue").HasMaxLength(255).IsRequired();
                entity.Property(e => e.Capacity).HasColumnName("capacity");
                entity.Property(e => e.IsActive).HasColumnName("is_active").HasDefaultValue(true);
                entity.Property(e => e.StageEdge).HasColumnName("stage_edge").HasMaxLength(16).IsRequired().HasDefaultValue("top");
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc").HasDefaultValueSql("now()");
                entity.HasIndex(e => e.TenantId).HasDatabaseName("ix_ticket_events_tenant_id");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<TicketSeat>(entity =>
            {
                entity.ToTable("ticket_seats");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.EventId).HasColumnName("event_id").IsRequired();
                entity.Property(e => e.Row).HasColumnName("row").HasMaxLength(16).IsRequired();
                entity.Property(e => e.Number).HasColumnName("number").HasMaxLength(16).IsRequired();
                entity.Property(e => e.Section).HasColumnName("section").HasMaxLength(64);
                entity.Property(e => e.Status).HasColumnName("status");
                entity.Property(e => e.ReservedUntilUtc).HasColumnName("reserved_until_utc");
                entity.Property(e => e.CategoryId).HasColumnName("category_id");
                entity.Property(e => e.GridColumn).HasColumnName("grid_column");
                entity.Property(e => e.SeatRole).HasColumnName("seat_role").HasDefaultValue(TicketSeatRole.Standard);
                entity.Property(e => e.CompanionOfSeatId).HasColumnName("companion_of_seat_id");
                entity.Property(e => e.ReservedByUserId).HasColumnName("reserved_by_user_id").HasMaxLength(450);
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc").HasDefaultValueSql("now()");
                entity.HasIndex(e => e.EventId).HasDatabaseName("ix_ticket_seats_event_id");
                entity.HasIndex(e => e.CategoryId).HasDatabaseName("ix_ticket_seats_category_id");
                entity.HasIndex(e => e.CompanionOfSeatId).HasDatabaseName("ix_ticket_seats_companion_of_seat_id");
                entity.HasIndex(e => new { e.EventId, e.Row, e.Number, e.Section })
                    .IsUnique()
                    .HasDatabaseName("ux_ticket_seats_event_place");
                entity.HasOne(e => e.Event)
                    .WithMany(e => e.Seats)
                    .HasForeignKey(e => e.EventId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Category)
                    .WithMany()
                    .HasForeignKey(e => e.CategoryId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .IsRequired(false);
                entity.HasOne(e => e.CompanionOfSeat)
                    .WithMany()
                    .HasForeignKey(e => e.CompanionOfSeatId)
                    .OnDelete(DeleteBehavior.Restrict)
                    .IsRequired(false);
                // TicketEvent has a tenant query filter; TicketSeat is not ITenantEntity.
                // Optional navigation avoids the filter-interaction warning (event_id stays required).
                entity.Navigation(e => e.Event).IsRequired(false);
            });

            builder.Entity<TicketPriceCategory>(entity =>
            {
                entity.ToTable("ticket_price_categories");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").HasMaxLength(32).IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(64).IsRequired();
                entity.Property(e => e.SortOrder).HasColumnName("sort_order").HasDefaultValue(0);
                entity.Property(e => e.IsActive).HasColumnName("is_active").HasDefaultValue(true);
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc").HasDefaultValueSql("now()");
                entity.HasIndex(e => e.TenantId).HasDatabaseName("ix_ticket_price_categories_tenant_id");
                entity.HasIndex(e => new { e.TenantId, e.Code })
                    .IsUnique()
                    .HasDatabaseName("ux_ticket_price_categories_tenant_code");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<TicketEventCategoryPrice>(entity =>
            {
                entity.ToTable("ticket_event_category_prices");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.EventId).HasColumnName("event_id").IsRequired();
                entity.Property(e => e.CategoryId).HasColumnName("category_id").IsRequired();
                entity.Property(e => e.Price).HasColumnName("price").HasColumnType("numeric(18,2)");
                entity.Property(e => e.Capacity).HasColumnName("capacity");
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc").HasDefaultValueSql("now()");
                entity.HasIndex(e => e.EventId).HasDatabaseName("ix_ticket_event_category_prices_event_id");
                entity.HasIndex(e => e.CategoryId).HasDatabaseName("ix_ticket_event_category_prices_category_id");
                entity.HasIndex(e => new { e.EventId, e.CategoryId })
                    .IsUnique()
                    .HasDatabaseName("ux_ticket_event_category_prices_event_category");
                entity.HasOne(e => e.Event)
                    .WithMany()
                    .HasForeignKey(e => e.EventId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Category)
                    .WithMany()
                    .HasForeignKey(e => e.CategoryId)
                    .OnDelete(DeleteBehavior.Restrict);
                // TicketEvent and TicketPriceCategory have tenant query filters.
                // TicketEventCategoryPrice is not ITenantEntity (same reason as TicketSeat):
                // the parent event is the tenant boundary. Optional navigations keep the
                // required FK columns while avoiding the filter-interaction warning.
                entity.Navigation(e => e.Event).IsRequired(false);
                entity.Navigation(e => e.Category).IsRequired(false);
            });

            builder.Entity<Appointment>(entity =>
            {
                entity.ToTable("appointments");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.CustomerId).HasColumnName("customer_id");
                entity.Property(e => e.ServiceProductId).HasColumnName("service_product_id");
                entity.Property(e => e.StaffId)
                    .HasColumnName("staff_id")
                    .HasMaxLength(450);
                entity.Property(e => e.StartUtc).HasColumnName("start_utc");
                entity.Property(e => e.EndUtc).HasColumnName("end_utc");
                entity.Property(e => e.Status).HasColumnName("status");
                entity.Property(e => e.Notes).HasColumnName("notes");
                entity.Property(e => e.Version)
                    .HasColumnName("version")
                    .IsConcurrencyToken()
                    .HasDefaultValue(1);
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.CreatedByUserId)
                    .HasColumnName("created_by_user_id")
                    .HasMaxLength(450);
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("ix_appointments_tenant_id");
                entity.HasIndex(e => e.StartUtc)
                    .HasDatabaseName("ix_appointments_start_utc");
                entity.HasIndex(e => new { e.TenantId, e.StaffId, e.StartUtc })
                    .IsUnique()
                    .HasDatabaseName("ux_appointments_tenant_staff_start")
                    .HasFilter("staff_id IS NOT NULL AND status IN (0, 1)");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Customer)
                    .WithMany()
                    .HasForeignKey(e => e.CustomerId)
                    .OnDelete(DeleteBehavior.SetNull)
                    .IsRequired(false);
                entity.HasOne(e => e.ServiceProduct)
                    .WithMany()
                    .HasForeignKey(e => e.ServiceProductId)
                    .OnDelete(DeleteBehavior.SetNull)
                    .IsRequired(false);
            });

            builder.Entity<KitchenOrder>(entity =>
            {
                entity.ToTable("kitchen_orders");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.CartId).HasColumnName("cart_id");
                entity.Property(e => e.TableNumber)
                    .HasColumnName("table_number")
                    .HasMaxLength(16);
                entity.Property(e => e.CashRegisterId)
                    .HasColumnName("cash_register_id")
                    .IsRequired();
                entity.Property(e => e.CreatedByUserId)
                    .HasColumnName("created_by_user_id")
                    .HasMaxLength(450)
                    .IsRequired();
                entity.Property(e => e.Status).HasColumnName("status");
                entity.Property(e => e.Priority)
                    .HasColumnName("priority")
                    .HasDefaultValue(0);
                entity.Property(e => e.Notes).HasColumnName("notes");
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.ReadyAtUtc).HasColumnName("ready_at_utc");
                entity.Property(e => e.ServedAtUtc).HasColumnName("served_at_utc");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("ix_kitchen_orders_tenant_id");
                entity.HasIndex(e => e.CashRegisterId)
                    .HasDatabaseName("ix_kitchen_orders_cash_register_id");
                entity.HasIndex(e => e.Status)
                    .HasDatabaseName("ix_kitchen_orders_status");
                entity.HasIndex(e => e.CartId)
                    .HasDatabaseName("ix_kitchen_orders_cart_id");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Cart)
                    .WithMany()
                    .HasForeignKey(e => e.CartId)
                    .HasPrincipalKey(cart => cart.Id)
                    .OnDelete(DeleteBehavior.SetNull)
                    .IsRequired(false);
            });

            builder.Entity<KitchenOrderItem>(entity =>
            {
                entity.ToTable("kitchen_order_items");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.KitchenOrderId)
                    .HasColumnName("kitchen_order_id")
                    .IsRequired();
                entity.Property(e => e.ProductId).HasColumnName("product_id");
                entity.Property(e => e.ProductName)
                    .HasColumnName("product_name")
                    .HasMaxLength(255)
                    .IsRequired();
                entity.Property(e => e.Quantity).HasColumnName("quantity");
                entity.Property(e => e.Notes).HasColumnName("notes");
                entity.Property(e => e.Status).HasColumnName("status");
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.KitchenOrderId)
                    .HasDatabaseName("ix_kitchen_order_items_kitchen_order_id");
                entity.HasIndex(e => e.ProductId)
                    .HasDatabaseName("IX_kitchen_order_items_product_id");
                entity.HasOne(e => e.KitchenOrder)
                    .WithMany(order => order.Items)
                    .HasForeignKey(e => e.KitchenOrderId)
                    .OnDelete(DeleteBehavior.Cascade);
                // KitchenOrder has a tenant query filter; KitchenOrderItem is not ITenantEntity.
                // Optional navigation avoids the filter-interaction warning (kitchen_order_id stays required).
                entity.Navigation(e => e.KitchenOrder).IsRequired(false);
                entity.HasOne(e => e.Product)
                    .WithMany()
                    .HasForeignKey(e => e.ProductId)
                    .OnDelete(DeleteBehavior.SetNull)
                    .IsRequired(false);
            });

            builder.Entity<TenantVerticalOverride>(entity =>
            {
                entity.ToTable("tenant_vertical_overrides");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasDefaultValueSql("gen_random_uuid()");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.OverridesJson)
                    .HasColumnName("overrides_json")
                    .HasColumnType("jsonb")
                    .IsRequired();
                entity.Property(e => e.CreatedAtUtc)
                    .HasColumnName("created_at_utc")
                    .HasDefaultValueSql("now()");
                entity.Property(e => e.UpdatedAtUtc)
                    .HasColumnName("updated_at_utc")
                    .HasDefaultValueSql("now()");
                entity.HasIndex(e => e.TenantId)
                    .IsUnique()
                    .HasDatabaseName("ux_tenant_vertical_overrides_tenant_id");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // CompanySettings configuration
            builder.Entity<CompanySettings>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId).IsUnique();
                entity.Property(e => e.CompanyName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.CompanyAddress).IsRequired().HasMaxLength(200);
                entity.Property(e => e.CompanyPhone).HasMaxLength(20);
                entity.Property(e => e.CompanyEmail).HasMaxLength(100);
                entity.Property(e => e.CompanyWebsite).HasMaxLength(100);
                entity.Property(e => e.CompanyTaxNumber).IsRequired().HasMaxLength(20);
                entity.Property(e => e.CompanyRegistrationNumber).HasMaxLength(20);
                entity.Property(e => e.CompanyVatNumber).HasMaxLength(20);
                entity.Property(e => e.CompanyLogo).HasMaxLength(100);
                entity.Property(e => e.CompanyDescription).HasMaxLength(500);
                entity.Property(e => e.ThankYouMessage)
                    .HasColumnName("thank_you_message")
                    .HasMaxLength(500);
                entity.Property(e => e.BusinessHours)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(v)!,
                        JsonCollectionComparer<Dictionary<string, string>>());
                entity.Property(e => e.WorkingHours)
                    .HasColumnName("working_hours")
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v ?? WorkingHoursSettings.CreateDefault()),
                        v => DeserializeWorkingHours(v))
                    .HasDefaultValueSql("'{}'::jsonb");
                entity.Property(e => e.AutoTagesabschluss)
                    .HasColumnName("auto_tagesabschluss")
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v ?? AutoTagesabschlussSettings.CreateDefault()),
                        v => DeserializeAutoTagesabschluss(v))
                    .HasDefaultValueSql("'{}'::jsonb");
                entity.Property(e => e.ContactPerson).HasMaxLength(100);
                entity.Property(e => e.ContactPhone).HasMaxLength(20);
                entity.Property(e => e.ContactEmail).HasMaxLength(100);
                entity.Property(e => e.BankName).HasMaxLength(100);
                entity.Property(e => e.BankAccountNumber).HasMaxLength(50);
                entity.Property(e => e.BankRoutingNumber).HasMaxLength(50);
                entity.Property(e => e.BankSwiftCode).HasMaxLength(20);
                entity.Property(e => e.PaymentTerms).HasMaxLength(50);
                entity.Property(e => e.Currency).IsRequired().HasMaxLength(3);
                entity.Property(e => e.Country).IsRequired().HasMaxLength(2).HasDefaultValue("AT");
                entity.Property(e => e.VerticalProfileId)
                    .HasColumnName("vertical_profile_id")
                    .HasMaxLength(64);
                entity.Property(e => e.TaxiTariffPerKm)
                    .HasColumnName("taxi_tariff_per_km")
                    .HasColumnType("decimal(8,2)");
                entity.Property(e => e.KitchenOrderAutoClearMinutes)
                    .HasColumnName("kitchen_order_auto_clear_minutes")
                    .HasDefaultValue(30);
                entity.Property(e => e.KitchenOrderSound)
                    .HasColumnName("kitchen_order_sound")
                    .HasDefaultValue(true);
                entity.HasOne(e => e.VerticalProfile)
                    .WithMany()
                    .HasForeignKey(e => e.VerticalProfileId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.VerticalProfileId)
                    .HasDatabaseName("idx_company_settings_vertical_profile_id");
                entity.Property(e => e.BillingCountry)
                    .HasColumnName("billing_country")
                    .HasMaxLength(2);
                entity.Property(e => e.VatRegime)
                    .HasColumnName("vat_regime")
                    .HasConversion<string>()
                    .IsRequired()
                    .HasMaxLength(VatRegimeNames.MaxLength)
                    .HasDefaultValue(VatRegime.AT_RKSV_STANDARD);
                entity.Property(e => e.TaxExempt)
                    .HasColumnName("tax_exempt")
                    .IsRequired()
                    .HasDefaultValue(false);
                entity.Property(e => e.Language).IsRequired().HasMaxLength(10);
                entity.Property(e => e.TimeZone).IsRequired().HasMaxLength(50);
                entity.Property(e => e.DateFormat).IsRequired().HasMaxLength(20);
                entity.Property(e => e.TimeFormat).IsRequired().HasMaxLength(20);
                entity.Property(e => e.DecimalPlaces).IsRequired();
                entity.Property(e => e.TaxCalculationMethod).IsRequired().HasMaxLength(50);
                entity.Property(e => e.InvoiceNumbering).IsRequired().HasMaxLength(50);
                entity.Property(e => e.ReceiptNumbering).IsRequired().HasMaxLength(50);
                entity.Property(e => e.DefaultPaymentMethod).IsRequired().HasMaxLength(50);
                entity.Property(e => e.PreorderPickupDeadlineWeeks)
                    .HasColumnName("preorder_pickup_deadline_weeks")
                    .HasDefaultValue(4);
                entity.Property(e => e.PreorderCancellationPolicyText)
                    .HasColumnName("preorder_cancellation_policy_text")
                    .HasMaxLength(500);
                entity.Property(e => e.MonatsbelegBlockingMode)
                    .HasColumnName("monatsbeleg_blocking_mode")
                    .HasMaxLength(32)
                    .HasDefaultValue(MonatsbelegBlockingModeNames.Strict);
                entity.Property(e => e.AutoMonatsbelegEnabled)
                    .HasColumnName("auto_monatsbeleg_enabled")
                    .HasDefaultValue(true);
                entity.Property(e => e.MonatsbelegRetryCount)
                    .HasColumnName("monatsbeleg_retry_count")
                    .HasDefaultValue(3);

                entity.HasIndex(e => new { e.TenantId, e.CompanyTaxNumber }).IsUnique();
                entity.HasIndex(e => new { e.TenantId, e.CompanyRegistrationNumber }).IsUnique();
                entity.HasIndex(e => new { e.TenantId, e.CompanyVatNumber }).IsUnique();
            });

            // LocalizationSettings configuration
            builder.Entity<LocalizationSettings>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId).IsUnique();
                entity.Property(e => e.DefaultLanguage).IsRequired().HasMaxLength(10);
                entity.Property(e => e.SupportedLanguages)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? new List<string>() : JsonSerializer.Deserialize<List<string>>(v)!,
                        JsonCollectionComparer<List<string>>());
                entity.Property(e => e.DefaultCurrency).IsRequired().HasMaxLength(3);
                entity.Property(e => e.SupportedCurrencies)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? new List<string>() : JsonSerializer.Deserialize<List<string>>(v)!,
                        JsonCollectionComparer<List<string>>());
                entity.Property(e => e.DefaultTimeZone).IsRequired().HasMaxLength(50);
                entity.Property(e => e.SupportedTimeZones)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? new List<string>() : JsonSerializer.Deserialize<List<string>>(v)!,
                        JsonCollectionComparer<List<string>>());
                entity.Property(e => e.DefaultDateFormat).IsRequired().HasMaxLength(20);
                entity.Property(e => e.DefaultTimeFormat).IsRequired().HasMaxLength(20);
                entity.Property(e => e.DefaultDecimalPlaces).IsRequired();
                entity.Property(e => e.NumberFormat).IsRequired().HasMaxLength(50);
                entity.Property(e => e.DateFormatOptions)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(v)!,
                        JsonCollectionComparer<Dictionary<string, string>>());
                entity.Property(e => e.TimeFormatOptions)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(v)!,
                        JsonCollectionComparer<Dictionary<string, string>>());
                entity.Property(e => e.CurrencySymbols)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(v)!,
                        JsonCollectionComparer<Dictionary<string, string>>());

                entity.HasIndex(e => e.DefaultLanguage);
                entity.HasIndex(e => e.DefaultCurrency);
            });

            // ReceiptTemplate configuration
            builder.Entity<ReceiptTemplate>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TemplateName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.TemplateType).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Language).IsRequired().HasMaxLength(10);
                entity.Property(e => e.HeaderTemplate).HasMaxLength(2000);
                entity.Property(e => e.FooterTemplate).HasMaxLength(2000);
                entity.Property(e => e.ItemTemplate).HasMaxLength(1000);
                entity.Property(e => e.TaxTemplate).HasMaxLength(500);
                entity.Property(e => e.TotalTemplate).HasMaxLength(500);
                entity.Property(e => e.PaymentTemplate).HasMaxLength(500);
                entity.Property(e => e.CustomerTemplate).HasMaxLength(1000);
                entity.Property(e => e.CompanyTemplate).HasMaxLength(1000);
                entity.Property(e => e.CustomFields)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => v == null ? "{}" : JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(v),
                        JsonCollectionComparer<Dictionary<string, string>>());
                entity.Property(e => e.IsDefault).IsRequired();

                entity.HasIndex(e => e.Language);
                entity.HasIndex(e => e.TemplateType);
                entity.HasIndex(e => e.TemplateName);
                entity.HasIndex(e => e.IsDefault);
            });

            // UserSettings configuration
            builder.Entity<UserSettings>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.Language).IsRequired().HasMaxLength(10);
                entity.Property(e => e.Currency).IsRequired().HasMaxLength(3);
                entity.Property(e => e.DateFormat).IsRequired().HasMaxLength(20);
                entity.Property(e => e.TimeFormat).IsRequired().HasMaxLength(10);
                entity.Property(e => e.CashRegisterId).HasMaxLength(100);
                entity.Property(e => e.DefaultTaxRate).IsRequired();
                entity.Property(e => e.EnableDiscounts).IsRequired();
                entity.Property(e => e.EnableCoupons).IsRequired();
                entity.Property(e => e.AutoPrintReceipts).IsRequired();
                entity.Property(e => e.ReceiptHeader).HasMaxLength(200);
                entity.Property(e => e.TseDeviceId).HasMaxLength(100);
                entity.Property(e => e.FinanzOnlineEnabled).IsRequired();
                entity.Property(e => e.FinanzOnlineUsername).HasMaxLength(100);
                entity.Property(e => e.SessionTimeout).IsRequired();
                entity.Property(e => e.RequirePinForRefunds).IsRequired();
                entity.Property(e => e.MaxDiscountPercentage).IsRequired();
                entity.Property(e => e.Theme).IsRequired().HasMaxLength(10);
                entity.Property(e => e.CompactMode).IsRequired();
                entity.Property(e => e.ShowProductImages).IsRequired();
                entity.Property(e => e.EnableNotifications).IsRequired();
                entity.Property(e => e.LowStockAlert).IsRequired();
                entity.Property(e => e.DailyReportEmail).HasMaxLength(255);
                entity.Property(e => e.DefaultPaymentMethod).IsRequired().HasMaxLength(20);
                entity.Property(e => e.DefaultTableNumber).HasMaxLength(10);
                entity.Property(e => e.DefaultWaiterName).HasMaxLength(100);
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.Property(e => e.UpdatedAt).IsRequired();

                entity.HasIndex(e => e.UserId).IsUnique();
                entity.HasIndex(e => e.Language);
                entity.HasIndex(e => e.Currency);

                // Foreign key relationship
                entity.HasOne(e => e.User)
                      .WithMany()
                      .HasForeignKey(e => e.UserId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<DashboardPreferences>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
                entity.Property(e => e.Widgets)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v)
                            ? new List<DashboardWidget>()
                            : JsonSerializer.Deserialize<List<DashboardWidget>>(v) ?? new List<DashboardWidget>(),
                        JsonCollectionComparer<List<DashboardWidget>>());
                entity.HasIndex(e => new { e.UserId, e.TenantId }).IsUnique();
                entity.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<UserPreferences>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.ThemeMode).IsRequired().HasMaxLength(10);
                entity.Property(e => e.DensityMode).IsRequired().HasMaxLength(20);
                entity.Property(e => e.DefaultPage).IsRequired().HasMaxLength(200);
                entity.Property(e => e.DateFormat).HasMaxLength(20);
                entity.Property(e => e.TimeFormat).HasMaxLength(10);
                entity.Property(e => e.TimeZone).HasMaxLength(64);
                entity.Property(e => e.Language).HasMaxLength(10);
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
                entity.HasIndex(e => e.UserId).IsUnique();
                entity.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<ActivityEvent>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Description).HasMaxLength(2000);
                entity.Property(e => e.Severity).IsRequired().HasMaxLength(20);
                entity.Property(e => e.DedupKey).HasMaxLength(120);
                entity.Property(e => e.ActorUserId).HasMaxLength(450);
                entity.Property(e => e.ActorName).HasMaxLength(200);
                entity.Property(e => e.EntityType).HasMaxLength(100);
                entity.Property(e => e.EntityId).HasMaxLength(100);
                entity.HasIndex(e => new { e.TenantId, e.CreatedAtUtc });
                entity.HasIndex(e => new { e.TenantId, e.Severity });
                entity.HasIndex(e => new { e.TenantId, e.DedupKey })
                    .IsUnique()
                    .HasFilter("\"dedup_key\" IS NOT NULL");
            });

            builder.Entity<ActivityEventRead>(entity =>
            {
                entity.HasKey(e => new { e.ActivityEventId, e.UserId });
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
                entity.HasOne(e => e.ActivityEvent)
                    .WithMany()
                    .HasForeignKey(e => e.ActivityEventId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TenantNotificationConfig>(entity =>
            {
                entity.HasKey(e => e.TenantId);
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
                entity.Property(e => e.Config)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => NotificationConfigJson.Serialize(v),
                        v => NotificationConfigJson.Deserialize(v));
            });

            // GeneratedReceipt configuration
            builder.Entity<GeneratedReceipt>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TemplateId).IsRequired();
                entity.Property(e => e.Language).IsRequired().HasMaxLength(10);
                entity.Property(e => e.TemplateType).IsRequired().HasMaxLength(50);
                entity.Property(e => e.GeneratedContent).IsRequired().HasColumnType("text");
                entity.Property(e => e.GeneratedAt).IsRequired();

                entity.HasIndex(e => e.TemplateId);
                entity.HasIndex(e => e.Language);
                entity.HasIndex(e => e.TemplateType);
                entity.HasIndex(e => e.GeneratedAt);

                // Foreign key relationship
                entity.HasOne(e => e.Template)
                      .WithMany()
                      .HasForeignKey(e => e.TemplateId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            // TSE Device configuration — explicit column names only (no schema change); avoids convention drift and BaseEntity is_active vs IsActive mismatch on this legacy table.
            builder.Entity<TseDevice>(entity =>
            {
                entity.ToTable("TseDevices");
                entity.HasKey(e => e.Id);

                // BaseEntity columns - explicit mapping for this mixed-schema legacy table
                entity.Property(e => e.Id)
                    .HasColumnName("id");

                entity.Property(e => e.CreatedAt)
                    .HasColumnName("created_at");

                entity.Property(e => e.UpdatedAt)
                    .HasColumnName("updated_at");

                entity.Property(e => e.CreatedBy)
                    .HasColumnName("created_by")
                    .HasMaxLength(450);

                entity.Property(e => e.UpdatedBy)
                    .HasColumnName("updated_by")
                    .HasMaxLength(450);

                // Legacy PascalCase column in TseDevices table (overrides BaseEntity [Column("is_active")])
                entity.Property(e => e.IsActive)
                    .HasColumnName("IsActive");

                // TseDevice-specific columns - explicit names to avoid future naming-convention drift
                entity.Property(e => e.SerialNumber)
                    .HasColumnName("SerialNumber")
                    .IsRequired()
                    .HasMaxLength(100);

                entity.Property(e => e.DeviceType)
                    .HasColumnName("DeviceType")
                    .IsRequired()
                    .HasMaxLength(50);

                entity.Property(e => e.VendorId)
                    .HasColumnName("VendorId");

                entity.Property(e => e.ProductId)
                    .HasColumnName("ProductId");

                entity.Property(e => e.IsConnected)
                    .HasColumnName("IsConnected");

                entity.Property(e => e.LastConnectionTime)
                    .HasColumnName("LastConnectionTime");

                entity.Property(e => e.LastSignatureTime)
                    .HasColumnName("LastSignatureTime");

                entity.Property(e => e.CertificateStatus)
                    .HasColumnName("CertificateStatus")
                    .HasMaxLength(50);

                entity.Property(e => e.MemoryStatus)
                    .HasColumnName("MemoryStatus")
                    .HasMaxLength(50);

                entity.Property(e => e.CanCreateInvoices)
                    .HasColumnName("CanCreateInvoices");

                entity.Property(e => e.ErrorMessage)
                    .HasColumnName("ErrorMessage")
                    .HasMaxLength(500);

                entity.Property(e => e.TimeoutSeconds)
                    .HasColumnName("TimeoutSeconds");

                // Legacy column is character varying(50); CLR is Guid. Without conversion
                // Npgsql emits uuid comparisons → "operator does not exist: character varying = uuid".
                entity.Property(e => e.KassenId)
                    .HasColumnName("KassenId")
                    .HasMaxLength(50)
                    .HasColumnType("character varying(50)")
                    .HasConversion(TseDeviceKassenIdConverter);

                entity.Property(e => e.FinanzOnlineUsername)
                    .HasColumnName("FinanzOnlineUsername")
                    .HasMaxLength(100);

                entity.Property(e => e.FinanzOnlineEnabled)
                    .HasColumnName("FinanzOnlineEnabled");

                entity.Property(e => e.LastFinanzOnlineSync)
                    .HasColumnName("LastFinanzOnlineSync");

                entity.Property(e => e.PendingInvoices)
                    .HasColumnName("PendingInvoices");

                entity.Property(e => e.PendingReports)
                    .HasColumnName("PendingReports");

                // Failover / multi-device registry (PascalCase to match legacy TseDevices columns)
                entity.Property(e => e.TenantId)
                    .HasColumnName("TenantId");

                entity.Property(e => e.CashRegisterId)
                    .HasColumnName("CashRegisterId");

                entity.Property(e => e.DeviceId)
                    .HasColumnName("DeviceId")
                    .HasMaxLength(200);

                entity.Property(e => e.Provider)
                    .HasColumnName("Provider")
                    .HasMaxLength(64);

                entity.Property(e => e.ApiKey)
                    .HasColumnName("ApiKey")
                    .HasMaxLength(4000);

                entity.Property(e => e.ApiSecret)
                    .HasColumnName("ApiSecret")
                    .HasMaxLength(4000);

                entity.Property(e => e.Certificate)
                    .HasColumnName("Certificate")
                    .HasColumnType("text");

                entity.Property(e => e.IsPrimary)
                    .HasColumnName("IsPrimary")
                    .HasDefaultValue(true);

                entity.Property(e => e.PrimaryDeviceId)
                    .HasColumnName("PrimaryDeviceId");

                entity.Property(e => e.IsBackup)
                    .HasColumnName("IsBackup")
                    .HasDefaultValue(false);

                entity.Property(e => e.IsFailoverActive)
                    .HasColumnName("IsFailoverActive")
                    .HasDefaultValue(false);

                entity.Property(e => e.HealthStatus)
                    .HasColumnName("HealthStatus")
                    .HasDefaultValue(TseHealthStatus.Healthy)
                    .HasSentinel(default(TseHealthStatus));

                entity.Property(e => e.HealthScore)
                    .HasColumnName("HealthScore")
                    .HasDefaultValue(100);

                entity.Property(e => e.LastHealthCheck)
                    .HasColumnName("LastHealthCheck");

                entity.Property(e => e.HealthMessage)
                    .HasColumnName("HealthMessage")
                    .HasMaxLength(1000);

                entity.Property(e => e.IssuedAt)
                    .HasColumnName("IssuedAt");

                entity.Property(e => e.ExpiresAt)
                    .HasColumnName("ExpiresAt");

                entity.Property(e => e.ExpiryWarningSentAt)
                    .HasColumnName("ExpiryWarningSentAt");

                entity.Property(e => e.ScheduledRenewalAt)
                    .HasColumnName("ScheduledRenewalAt");

                entity.Property(e => e.SignaturkarteProgramCompliantAtUtc)
                    .HasColumnName("SignaturkarteProgramCompliantAtUtc");

                entity.Property(e => e.SignaturkarteProgramCompliantBy)
                    .HasColumnName("SignaturkarteProgramCompliantBy")
                    .HasMaxLength(128);

                entity.Property(e => e.SignaturkarteProgramNote)
                    .HasColumnName("SignaturkarteProgramNote")
                    .HasMaxLength(500);

                entity.Property(e => e.LastFailoverAt)
                    .HasColumnName("LastFailoverAt");

                entity.Property(e => e.LastFailoverReason)
                    .HasColumnName("LastFailoverReason")
                    .HasMaxLength(500);

                entity.Property(e => e.FailoverCount)
                    .HasColumnName("FailoverCount")
                    .HasDefaultValue(0);

                entity.HasIndex(e => e.SerialNumber)
                    .IsUnique();

                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("IX_TseDevices_TenantId");

                entity.HasIndex(e => e.CashRegisterId)
                    .HasDatabaseName("IX_TseDevices_CashRegisterId");

                entity.HasIndex(e => e.PrimaryDeviceId)
                    .HasDatabaseName("IX_TseDevices_PrimaryDeviceId");

                entity.HasIndex(e => new { e.TenantId, e.IsPrimary, e.IsActive })
                    .HasDatabaseName("IX_TseDevices_Tenant_Primary_Active");

                entity.HasIndex(e => new { e.TenantId, e.IsFailoverActive })
                    .HasDatabaseName("IX_TseDevices_Tenant_FailoverActive");

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.PrimaryDevice)
                    .WithMany(e => e.BackupDevices)
                    .HasForeignKey(e => e.PrimaryDeviceId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<TseFailoverLog>(entity =>
            {
                entity.ToTable("tse_failover_logs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.PrimaryDeviceId).HasColumnName("primary_device_id").IsRequired();
                entity.Property(e => e.BackupDeviceId).HasColumnName("backup_device_id");
                entity.Property(e => e.FailoverType).HasColumnName("failover_type").IsRequired().HasMaxLength(32);
                entity.Property(e => e.TriggerReason).HasColumnName("trigger_reason").IsRequired().HasMaxLength(64);
                entity.Property(e => e.PreviousStatus).HasColumnName("previous_status").HasMaxLength(64);
                entity.Property(e => e.NewStatus).HasColumnName("new_status").HasMaxLength(64);
                entity.Property(e => e.IsSuccessful).HasColumnName("is_successful");
                entity.Property(e => e.ErrorMessage).HasColumnName("error_message").HasMaxLength(2000);
                entity.Property(e => e.StartedAt).HasColumnName("started_at").IsRequired();
                entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
                entity.Property(e => e.PerformedBy).HasColumnName("performed_by").HasMaxLength(450);
                entity.Property(e => e.Notes).HasColumnName("notes").HasMaxLength(1000);

                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_tse_failover_logs_tenant_id");
                entity.HasIndex(e => e.PrimaryDeviceId).HasDatabaseName("idx_tse_failover_logs_primary_device");
                entity.HasIndex(e => e.BackupDeviceId).HasDatabaseName("idx_tse_failover_logs_backup_device");
                entity.HasIndex(e => new { e.TenantId, e.StartedAt })
                    .HasDatabaseName("idx_tse_failover_logs_tenant_started");
                entity.HasIndex(e => new { e.TenantId, e.IsSuccessful })
                    .HasDatabaseName("idx_tse_failover_logs_tenant_success");

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.PrimaryDevice)
                    .WithMany()
                    .HasForeignKey(e => e.PrimaryDeviceId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.BackupDevice)
                    .WithMany()
                    .HasForeignKey(e => e.BackupDeviceId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.PerformedByUser)
                    .WithMany()
                    .HasForeignKey(e => e.PerformedBy)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<TseDeviceHealthSample>(entity =>
            {
                entity.ToTable("tse_device_health_samples");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.DeviceId).HasColumnName("device_id").IsRequired();
                entity.Property(e => e.TenantId).HasColumnName("tenant_id");
                entity.Property(e => e.CheckedAtUtc).HasColumnName("checked_at_utc").IsRequired();
                entity.Property(e => e.HealthScore).HasColumnName("health_score").IsRequired();
                entity.Property(e => e.HealthStatus).HasColumnName("health_status").IsRequired()
                    .HasConversion<string>().HasMaxLength(32);
                entity.Property(e => e.Message).HasColumnName("message").HasMaxLength(500);
                entity.Property(e => e.IsPrimary).HasColumnName("is_primary");
                entity.Property(e => e.IsBackup).HasColumnName("is_backup");
                entity.Property(e => e.ResponseTimeMs).HasColumnName("response_time_ms");

                entity.HasIndex(e => new { e.DeviceId, e.CheckedAtUtc })
                    .HasDatabaseName("idx_tse_health_samples_device_checked");
                entity.HasIndex(e => new { e.TenantId, e.CheckedAtUtc })
                    .HasDatabaseName("idx_tse_health_samples_tenant_checked");

                entity.HasOne(e => e.Device)
                    .WithMany()
                    .HasForeignKey(e => e.DeviceId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            // DailyClosing configuration
            builder.Entity<DailyClosing>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.Property(e => e.CashRegisterId).IsRequired().HasMaxLength(50);
                entity.Property(e => e.UserId).IsRequired();
                entity.Property(e => e.CashierName)
                    .HasColumnName("cashier_name")
                    .HasMaxLength(200)
                    .HasDefaultValue(string.Empty);
                entity.Property(e => e.ShiftNumber)
                    .HasColumnName("shift_number")
                    .HasDefaultValue(0);
                entity.Property(e => e.ClosingType).IsRequired().HasMaxLength(20);
                entity.Property(e => e.DayKind)
                    .HasColumnName("day_kind")
                    .IsRequired()
                    .HasMaxLength(20)
                    .HasDefaultValue(DailyClosingDayKinds.Normal);
                entity.Property(e => e.IsBackdated)
                    .HasColumnName("is_backdated")
                    .HasDefaultValue(false);
                entity.Property(e => e.LateCreationReason)
                    .HasColumnName("late_creation_reason")
                    .HasMaxLength(500);
                entity.Property(e => e.Trigger)
                    .HasColumnName("trigger")
                    .IsRequired()
                    .HasMaxLength(20)
                    .HasDefaultValue(DailyClosingTriggers.Manual);
                entity.Property(e => e.CashCountNote)
                    .HasColumnName("cash_count_note")
                    .HasMaxLength(200);
                entity.Property(e => e.CashCount)
                    .HasColumnName("cash_count")
                    .HasColumnType("decimal(18,2)");
                entity.Property(e => e.CashDifference)
                    .HasColumnName("cash_difference")
                    .HasColumnType("decimal(18,2)");
                entity.Property(e => e.OpenOrdersCount)
                    .HasColumnName("open_orders_count")
                    .HasDefaultValue(0);
                entity.Property(e => e.OpenOrdersForced)
                    .HasColumnName("open_orders_forced")
                    .HasDefaultValue(false);
                entity.Property(e => e.TotalAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalTaxAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TseSignature).HasColumnType("text");
                entity.Property(e => e.TseSignatureTimestamp)
                    .HasMaxLength(50)
                    .HasColumnName("tse_signature_timestamp");
                entity.Property(e => e.CertificateThumbprint)
                    .HasMaxLength(64)
                    .HasColumnName("certificate_thumbprint");
                entity.HasIndex(e => e.CertificateThumbprint)
                    .HasFilter("\"certificate_thumbprint\" IS NOT NULL");
                entity.Property(e => e.PreviousSignature).HasColumnType("text");
                entity.Property(e => e.Environment).HasMaxLength(20);
                entity.Property(e => e.JwsHeader).HasColumnType("text");
                entity.Property(e => e.JwsPayload).HasColumnType("text");
                entity.Property(e => e.JwsSignature).HasColumnType("text");
                entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
                entity.Property(e => e.FinanzOnlineStatus).HasMaxLength(20);
                entity.Property(e => e.FinanzOnlineError).HasMaxLength(500);
                entity.Property(e => e.FinanzOnlineReferenceId).HasMaxLength(100);
                entity.Property(e => e.FiskalyReceiptId)
                    .HasMaxLength(80)
                    .HasColumnName("fiskaly_receipt_id");
                entity.Property(e => e.FiskalyStatus)
                    .HasMaxLength(20)
                    .HasColumnName("fiskaly_status");
                entity.Property(e => e.FiskalyError)
                    .HasMaxLength(500)
                    .HasColumnName("fiskaly_error");
                entity.Property(e => e.FiskalySubmittedAtUtc).HasColumnName("fiskaly_submitted_at_utc");
                entity.HasIndex(e => new { e.TenantId, e.FiskalyStatus })
                    .HasDatabaseName("IX_DailyClosings_tenant_id_fiskaly_status");
                // Tenant-scoped closing history / range queries by register and date.
                entity.HasIndex(e => new { e.TenantId, e.CashRegisterId, e.ClosingDate })
                    .HasDatabaseName("idx_daily_closings_tenant_register_date");
                entity.HasIndex(e => new { e.CashRegisterId, e.ClosingDate, e.ClosingType })
                    .IsUnique()
                    .HasFilter("\"Status\" = 'Completed'");
                entity.HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId);
                entity.HasOne(e => e.CashRegister).WithMany().HasForeignKey(e => e.CashRegisterId);
            });

            builder.Entity<Monatsbeleg>(entity =>
            {
                entity.ToTable("monatsbeleg");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.Property(e => e.CashRegisterId).HasColumnName("cash_register_id").IsRequired();
                entity.Property(e => e.TotalCash).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalCard).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalVoucher).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalOther).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalGross).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalTax).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxRate20).HasColumnName("tax_rate_20").HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxRate10).HasColumnName("tax_rate_10").HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxRate0).HasColumnName("tax_rate_0").HasColumnType("decimal(18,2)");
                entity.Property(e => e.TseSignature).HasColumnType("text");
                entity.Property(e => e.PreviousSignature).HasColumnType("text");
                entity.Property(e => e.Environment).IsRequired().HasMaxLength(20);
                entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc");
                entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc");
                entity.Property(e => e.DailyClosingId).HasColumnName("daily_closing_id");
                entity.HasIndex(e => new { e.CashRegisterId, e.Year, e.Month })
                    .IsUnique()
                    .HasDatabaseName("ix_monatsbeleg_per_register_month");
                entity.HasOne(e => e.CashRegister).WithMany().HasForeignKey(e => e.CashRegisterId);
                entity.HasOne(e => e.DailyClosing).WithMany().HasForeignKey(e => e.DailyClosingId);
            });

            builder.Entity<Jahresbeleg>(entity =>
            {
                entity.ToTable("jahresbeleg");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.Property(e => e.CashRegisterId).HasColumnName("cash_register_id").IsRequired();
                entity.Property(e => e.TotalCash).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalCard).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalVoucher).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalOther).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalGross).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalTax).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxRate20).HasColumnName("tax_rate_20").HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxRate10).HasColumnName("tax_rate_10").HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxRate0).HasColumnName("tax_rate_0").HasColumnType("decimal(18,2)");
                entity.Property(e => e.MonthlyReferences).HasColumnType("text");
                entity.Property(e => e.TseSignature).HasColumnType("text");
                entity.Property(e => e.PreviousSignature).HasColumnType("text");
                entity.Property(e => e.Environment).IsRequired().HasMaxLength(20);
                entity.Property(e => e.IsDecemberMonatsbeleg).HasColumnName("is_december_monatsbeleg");
                entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc");
                entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc");
                entity.Property(e => e.DailyClosingId).HasColumnName("daily_closing_id");
                entity.HasIndex(e => new { e.CashRegisterId, e.Year })
                    .IsUnique()
                    .HasDatabaseName("ix_jahresbeleg_per_register_year");
                entity.HasOne(e => e.CashRegister).WithMany().HasForeignKey(e => e.CashRegisterId);
                entity.HasOne(e => e.DailyClosing).WithMany().HasForeignKey(e => e.DailyClosingId);
            });

            builder.Entity<TagesberichtReport>(entity =>
            {
                entity.ToTable("tagesbericht_reports");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ViennaBusinessDate).HasColumnType("date");
                entity.Property(e => e.SnapshotJson).HasColumnType("jsonb").IsRequired();
                entity.Property(e => e.SnapshotHash).IsRequired().HasMaxLength(64);
                entity.Property(e => e.SnapshotSchemaVersion).IsRequired().HasMaxLength(20);
                entity.Property(e => e.ReportStatus).IsRequired().HasMaxLength(30);
                entity.Property(e => e.CorrectionKind).IsRequired().HasMaxLength(30);
                entity.Property(e => e.ReportRevisionReason).HasMaxLength(200);
                entity.Property(e => e.RebuildCause).HasMaxLength(80);
                entity.Property(e => e.CorrectionType).IsRequired().HasMaxLength(40);
                entity.Property(e => e.SubmissionImpact).IsRequired().HasMaxLength(40);
                entity.Property(e => e.StoreLabel).HasMaxLength(200);
                entity.Property(e => e.OperatorUserIdScope).HasMaxLength(450);
                entity.Property(e => e.CreatedByUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.FinalizedByUserId).HasMaxLength(450);
                entity.Property(e => e.LastSubmissionStatusCode).HasMaxLength(40);
                entity.Property(e => e.LastSubmissionError).HasMaxLength(500);
                entity.Property(e => e.SnapshotGrossSalesAmount).HasColumnType("decimal(18,2)");
                entity.HasIndex(e => new { e.ViennaBusinessDate, e.CashRegisterId, e.ReportStatus });
                entity.HasIndex(e => new { e.OriginalReportId, e.ReportVersion });
                entity.HasOne(e => e.CashRegister).WithMany().HasForeignKey(e => e.CashRegisterId);
            });

            builder.Entity<MonatsberichtReport>(entity =>
            {
                entity.ToTable("monatsbericht_reports");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ViennaMonthStart).HasColumnType("date");
                entity.Property(e => e.SnapshotJson).HasColumnType("jsonb").IsRequired();
                entity.Property(e => e.SnapshotHash).IsRequired().HasMaxLength(64);
                entity.Property(e => e.SnapshotSchemaVersion).IsRequired().HasMaxLength(20);
                entity.Property(e => e.ScopeKind).IsRequired().HasMaxLength(20);
                entity.Property(e => e.ReportStatus).IsRequired().HasMaxLength(30);
                entity.Property(e => e.CorrectionKind).IsRequired().HasMaxLength(30);
                entity.Property(e => e.ReportRevisionReason).HasMaxLength(200);
                entity.Property(e => e.RebuildCause).HasMaxLength(80);
                entity.Property(e => e.CorrectionType).IsRequired().HasMaxLength(40);
                entity.Property(e => e.SubmissionImpact).IsRequired().HasMaxLength(40);
                entity.Property(e => e.StoreLabel).HasMaxLength(200);
                entity.Property(e => e.CreatedByUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.FinalizedByUserId).HasMaxLength(450);
                entity.Property(e => e.LastSubmissionStatusCode).HasMaxLength(40);
                entity.Property(e => e.LastSubmissionError).HasMaxLength(500);
                entity.Property(e => e.SnapshotGrossSalesAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.UpstreamReviewRequired).HasDefaultValue(false);
                entity.Property(e => e.UpstreamReviewReasonCode).HasMaxLength(80);
                entity.HasIndex(e => new { e.ViennaMonthStart, e.ScopeKind, e.ReportStatus });
                entity.HasIndex(e => new { e.OriginalReportId, e.ReportVersion });
                entity.HasOne(e => e.CashRegister).WithMany().HasForeignKey(e => e.CashRegisterId).IsRequired(false);
            });

            builder.Entity<JahresberichtReport>(entity =>
            {
                entity.ToTable("jahresbericht_reports");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ViennaYearStart).HasColumnType("date");
                entity.Property(e => e.SnapshotJson).HasColumnType("jsonb").IsRequired();
                entity.Property(e => e.SnapshotHash).IsRequired().HasMaxLength(64);
                entity.Property(e => e.SnapshotSchemaVersion).IsRequired().HasMaxLength(20);
                entity.Property(e => e.ScopeKind).IsRequired().HasMaxLength(20);
                entity.Property(e => e.ReportStatus).IsRequired().HasMaxLength(30);
                entity.Property(e => e.CorrectionKind).IsRequired().HasMaxLength(30);
                entity.Property(e => e.ReportRevisionReason).HasMaxLength(200);
                entity.Property(e => e.RebuildCause).HasMaxLength(80);
                entity.Property(e => e.CorrectionType).IsRequired().HasMaxLength(40);
                entity.Property(e => e.SubmissionImpact).IsRequired().HasMaxLength(40);
                entity.Property(e => e.StoreLabel).HasMaxLength(200);
                entity.Property(e => e.CreatedByUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.FinalizedByUserId).HasMaxLength(450);
                entity.Property(e => e.LastSubmissionStatusCode).HasMaxLength(40);
                entity.Property(e => e.LastSubmissionError).HasMaxLength(500);
                entity.Property(e => e.SnapshotGrossSalesAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.UpstreamReviewRequired).HasDefaultValue(false);
                entity.Property(e => e.UpstreamReviewReasonCode).HasMaxLength(80);
                entity.HasIndex(e => new { e.ViennaYearStart, e.ScopeKind, e.ReportStatus });
                entity.HasIndex(e => new { e.OriginalReportId, e.ReportVersion });
                entity.HasOne(e => e.CashRegister).WithMany().HasForeignKey(e => e.CashRegisterId).IsRequired(false);
            });

            builder.Entity<PeriodenberichtRun>(entity =>
            {
                entity.ToTable("periodenbericht_runs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.PeriodPreset).IsRequired().HasMaxLength(50);
                entity.Property(e => e.PeriodStartLocalDate).HasColumnType("date");
                entity.Property(e => e.PeriodEndLocalDate).HasColumnType("date");
                entity.Property(e => e.ScopeKind).IsRequired().HasMaxLength(20);
                entity.Property(e => e.CashierId).HasMaxLength(450);
                entity.Property(e => e.QueryParametersJson).HasColumnType("jsonb").IsRequired();
                entity.Property(e => e.QueryParametersHash).IsRequired().HasMaxLength(64);
                entity.Property(e => e.SnapshotJson).HasColumnType("jsonb").IsRequired();
                entity.Property(e => e.SnapshotHash).IsRequired().HasMaxLength(64);
                entity.Property(e => e.SnapshotSchemaVersion).IsRequired().HasMaxLength(20);
                entity.Property(e => e.GrossTotalAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxTotalAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.RefundAmountTotal).HasColumnType("decimal(18,2)");
                entity.Property(e => e.WarningsJson).HasColumnType("jsonb").IsRequired();
                entity.Property(e => e.CreatedByUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.ExportProfileKey).HasMaxLength(50);
                entity.Property(e => e.CorrelationId).HasMaxLength(100);
                entity.HasIndex(e => e.CreatedAtUtc);
                entity.HasIndex(e => new { e.PeriodStartLocalDate, e.PeriodEndLocalDate, e.ScopeKind });
                entity.HasIndex(e => e.QueryParametersHash);
                entity.HasOne(e => e.CashRegister).WithMany().HasForeignKey(e => e.CashRegisterId).IsRequired(false);
            });

            // TseSignature configuration
            builder.Entity<TseSignature>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.Property(e => e.Signature).IsRequired().HasColumnType("text");
                entity.Property(e => e.CashRegisterId).IsRequired();
                entity.Property(e => e.InvoiceNumber).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Amount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.SignatureType).IsRequired().HasMaxLength(50);
                entity.Property(e => e.TseDeviceId);
                entity.Property(e => e.CertificateNumber).HasMaxLength(100);
                entity.Property(e => e.JwsHeader).HasColumnType("text");
                entity.Property(e => e.JwsPayload).HasColumnType("text");
                entity.Property(e => e.JwsSignature).HasColumnType("text");
                // B-tree unique index exceeds PG btree max index row size (~2704 B) for long compact JWS; hash supports equality lookups only.
                entity.HasIndex(e => e.Signature)
                    .HasDatabaseName("IX_TseSignatures_Signature_Hash")
                    .HasMethod("hash");
                entity.HasIndex(e => new { e.CashRegisterId, e.CreatedAt });
                entity.HasOne(e => e.CashRegister).WithMany().HasForeignKey(e => e.CashRegisterId);
            });

            // FinanzOnlineError configuration
            builder.Entity<FinanzOnlineError>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ErrorType).IsRequired().HasMaxLength(50);
                entity.Property(e => e.ErrorMessage).IsRequired().HasMaxLength(500);
                entity.Property(e => e.ReferenceId).HasMaxLength(100);
                entity.Property(e => e.ResolvedBy).HasMaxLength(100);
                entity.Property(e => e.ResolutionNotes).HasMaxLength(500);
                entity.Property(e => e.CashRegisterId).HasMaxLength(50);
                entity.Property(e => e.InvoiceNumber).HasMaxLength(100);
                entity.Property(e => e.Status).HasMaxLength(20);
                entity.HasIndex(e => new { e.ErrorType, e.OccurredAt });
                entity.HasIndex(e => e.ReferenceId);
                entity.HasOne(e => e.CashRegister).WithMany().HasForeignKey(e => e.CashRegisterId);
            });

            builder.Entity<FinanzOnlineOutboxMessage>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasMaxLength(64);
                entity.Property(e => e.BranchId).HasMaxLength(64);
                entity.Property(e => e.AggregateType).IsRequired().HasMaxLength(50);
                entity.Property(e => e.MessageType).IsRequired().HasMaxLength(80);
                entity.Property(e => e.BusinessKey).IsRequired().HasMaxLength(120);
                entity.Property(e => e.IdempotencyKey).IsRequired().HasMaxLength(120);
                entity.Property(e => e.PayloadHash).IsRequired().HasMaxLength(128);
                entity.Property(e => e.Mode).IsRequired().HasMaxLength(10);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(30);
                entity.Property(e => e.LastErrorCode).HasMaxLength(80);
                entity.Property(e => e.LastErrorMessage).HasMaxLength(500);
                entity.Property(e => e.FailureCategory).HasMaxLength(40);
                entity.Property(e => e.TransmissionId).HasMaxLength(120);
                entity.Property(e => e.ExternalReferenceId).HasMaxLength(120);
                entity.Property(e => e.ExternalStatus).HasMaxLength(40);
                entity.Property(e => e.ProtocolCode).HasMaxLength(80);
                entity.Property(e => e.ProtocolPayloadHash).HasMaxLength(128);
                entity.Property(e => e.ProtocolSummary).HasMaxLength(500);
                entity.Property(e => e.ProcessingToken).HasMaxLength(64);
                entity.Property(e => e.CorrelationId).HasMaxLength(120);
                entity.Property(e => e.ResolutionReason).HasMaxLength(500);
                entity.Property(e => e.ResolvedByUserId).HasMaxLength(64);

                entity.HasIndex(e => e.IdempotencyKey).IsUnique();
                entity.HasIndex(e => new { e.Status, e.NextAttemptAt });
                entity.HasIndex(e => new { e.AggregateType, e.AggregateId, e.MessageType });
                entity.HasIndex(e => new { e.TenantId, e.BranchId, e.BusinessKey, e.MessageType });
                entity.HasIndex(e => new { e.TenantId, e.BranchId, e.MessageType, e.BusinessKey, e.PayloadHash, e.Mode })
                    .IsUnique();
                entity.HasIndex(e => e.TransmissionId).HasFilter("\"TransmissionId\" IS NOT NULL");
            });

            builder.Entity<RksvSpecialReceiptFinanzOnlineSubmission>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.RawResponseSnapshot).HasColumnType("jsonb");
                entity.HasIndex(e => e.PaymentId).IsUnique();
                entity.HasIndex(e => new { e.CashRegisterId, e.Kind });

                entity.HasOne<PaymentDetails>()
                    .WithMany()
                    .HasForeignKey(e => e.PaymentId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Receipt>()
                    .WithMany()
                    .HasForeignKey(e => e.ReceiptId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne<CashRegister>()
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<RksvAusfallEpisode>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => new { e.TenantId, e.Status });
                entity.HasIndex(e => e.DeviceId);
                entity.HasIndex(e => e.OutboxMessageId);
                entity.Property(e => e.IsActiveOutage).HasDefaultValue(false);
                entity.HasIndex(e => new { e.TenantId, e.CashRegisterId, e.IsActiveOutage });
            });

            // Cart configuration - Güvenlik ve performans için index'ler
            builder.Entity<Cart>(entity =>
            {
                entity.HasKey(e => e.CartId);
                entity.HasAlternateKey(e => e.Id);
                entity.Property(e => e.CartId).IsRequired().HasMaxLength(50);
                entity.Property(e => e.TableNumber);
                entity.Property(e => e.WaiterName).HasMaxLength(100);
                entity.Property(e => e.CustomerId);
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.Notes).HasMaxLength(500);
                entity.Property(e => e.ExpiresAt).IsRequired();
                entity.Property(e => e.Status).IsRequired();

                // Foreign key relationships - Model'de ForeignKey attribute kullanıldığı için sadece User konfigürasyonu
                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                // Customer navigation property model'de ForeignKey attribute ile konfigüre edildi
                // Bu şekilde shadow property oluşmaz
            });

            // CartItem configuration
            builder.Entity<CartItem>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.CartId).IsRequired().HasMaxLength(50);
                entity.Property(e => e.ProductId).IsRequired();
                entity.Property(e => e.Quantity).IsRequired();
                entity.Property(e => e.UnitPrice).IsRequired().HasColumnType("decimal(18,2)");
                entity.Property(e => e.Notes).HasMaxLength(500);
                entity.Property(e => e.AppliedPricingRuleId).HasColumnName("applied_pricing_rule_id");

                // Foreign key relationships
                entity.HasOne(e => e.Cart)
                    .WithMany(c => c.Items)
                    .HasForeignKey(e => e.CartId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<PricingRule>()
                    .WithMany()
                    .HasForeignKey(e => e.AppliedPricingRuleId)
                    .OnDelete(DeleteBehavior.SetNull);

                // Product relationship removed to prevent shadow property conflicts
                // entity.HasOne(e => e.Product)
                //     .WithMany()
                //     .HasForeignKey(e => e.ProductId)
                //     .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<PricingRule>(entity =>
            {
                entity.Property(e => e.TargetScope).HasConversion<int>();
                entity.Property(e => e.ActionType).HasConversion<int>();
                entity.HasIndex(e => new { e.IsActive, e.ValidFromDate, e.ValidToDate });
                entity.HasIndex(e => e.CashRegisterId);
                entity.HasOne<CashRegister>()
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<CartItemModifier>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.CartItemId).IsRequired();
                entity.Property(e => e.ModifierId).IsRequired();
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Price).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Quantity).IsRequired();
                entity.HasOne(e => e.CartItem)
                    .WithMany(ci => ci.Modifiers)
                    .HasForeignKey(e => e.CartItemId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.ToTable("cart_item_modifiers");
            });

            // Order configuration
            builder.Entity<Order>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.OrderId).IsRequired().HasMaxLength(50);
                entity.Property(e => e.TableNumber);
                entity.Property(e => e.WaiterName).HasMaxLength(100);
                entity.Property(e => e.CustomerName).HasMaxLength(100);
                entity.Property(e => e.CustomerPhone).HasMaxLength(20);
                entity.Property(e => e.Notes).HasMaxLength(500);
                entity.Property(e => e.LocationData)
                    .HasColumnName("location_data")
                    .HasColumnType("jsonb")
                    .HasConversion(
                        value => value == null ? null : JsonSerializer.Serialize(value),
                        value => string.IsNullOrWhiteSpace(value)
                            ? null
                            : JsonSerializer.Deserialize<OrderLocationData>(value),
                        JsonCollectionComparer<OrderLocationData>());
                entity.Property(e => e.OrderDate).IsRequired();
                entity.Property(e => e.Status).IsRequired();
                entity.Property(e => e.Subtotal).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.DiscountAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.CustomerId);
                entity.Property(e => e.IdempotencyKey).HasMaxLength(64);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id");
                entity.Property(e => e.IsPreorder).HasColumnName("is_preorder").HasDefaultValue(false);
                entity.Property(e => e.PreorderStatus).HasColumnName("preorder_status").HasMaxLength(20);
                entity.Property(e => e.PreorderNumber).HasColumnName("preorder_number").HasMaxLength(20);
                entity.Property(e => e.PreorderPaidAmount).HasColumnName("preorder_paid_amount").HasColumnType("decimal(18,2)");
                entity.Property(e => e.PreorderRemainingAmount).HasColumnName("preorder_remaining_amount").HasColumnType("decimal(18,2)");
                entity.Property(e => e.PreorderPickupDeadline).HasColumnName("preorder_pickup_deadline");
                entity.Property(e => e.PreorderPickupWeeks).HasColumnName("preorder_pickup_weeks");
                entity.Property(e => e.PreorderReadyAt).HasColumnName("preorder_ready_at");
                entity.Property(e => e.PreorderCollectedAt).HasColumnName("preorder_collected_at");
                entity.Property(e => e.PreorderCustomerNotes).HasColumnName("preorder_customer_notes");
                entity.Property(e => e.SourcePaymentId).HasColumnName("source_payment_id");
                entity.Property(e => e.LastPreorderPaymentId).HasColumnName("last_preorder_payment_id");
                entity.Property(e => e.ReceiptNumber).HasColumnName("receipt_number").HasMaxLength(256);
                entity.HasIndex(e => e.IdempotencyKey).IsUnique().HasFilter("\"idempotency_key\" IS NOT NULL");
                entity.HasIndex(e => e.SourcePaymentId)
                    .IsUnique()
                    .HasFilter("\"source_payment_id\" IS NOT NULL");
                entity.HasIndex(e => new { e.TenantId, e.IsPreorder, e.PreorderStatus });
                entity.HasIndex(e => new { e.TenantId, e.ReceiptNumber })
                    .HasFilter("\"is_preorder\" = TRUE AND \"receipt_number\" IS NOT NULL");
                entity.HasIndex(e => new { e.TenantId, e.PreorderNumber })
                    .IsUnique()
                    .HasFilter("\"is_preorder\" = TRUE AND \"preorder_number\" IS NOT NULL");
            });

            // OrderItem configuration
            builder.Entity<OrderItem>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.OrderId).IsRequired().HasMaxLength(50);
                entity.Property(e => e.ProductId).IsRequired();
                entity.Property(e => e.ProductName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Quantity).IsRequired();
                entity.Property(e => e.UnitPrice).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxRate).HasColumnType("decimal(5,2)");
                entity.Property(e => e.TaxAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.DiscountAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.SpecialNotes).HasMaxLength(500);
                entity.Property(e => e.ProductCategory).HasMaxLength(100);

                // Add mapping to prevent shadow OrderId1 property
                entity.HasOne(e => e.Order)
                      .WithMany(o => o.Items)
                      .HasForeignKey(e => e.OrderId)
                      .HasPrincipalKey(o => o.OrderId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // TableOrder configuration - Masa siparişleri için - Basit konfigürasyon
            builder.Entity<TableOrder>(entity =>
            {
                entity.HasKey(e => e.TableOrderId); // TableOrderId'yi primary key yap
                entity.Property(e => e.Id).HasColumnName("Id"); // PostgreSQL: migration "Id" oluşturdu, BaseEntity "id" bekliyordu
                entity.Property(e => e.CreatedAt).HasColumnName("CreatedAt"); // BaseEntity'den gelen CreatedAt'i CreatedAt sütununa map et
                entity.Property(e => e.UpdatedAt).HasColumnName("UpdatedAt"); // BaseEntity'den gelen UpdatedAt'i UpdatedAt sütununa map et
                entity.Property(e => e.CreatedBy).HasColumnName("CreatedBy"); // BaseEntity'den gelen CreatedBy'i CreatedBy sütununa map et
                entity.Property(e => e.UpdatedBy).HasColumnName("UpdatedBy"); // BaseEntity'den gelen UpdatedBy'i UpdatedBy sütununa map et
                entity.Property(e => e.IsActive).HasColumnName("IsActive"); // BaseEntity'den gelen IsActive'i IsActive sütununa map et
                entity.Property(e => e.TableOrderId).IsRequired().HasMaxLength(50);
                entity.Property(e => e.TableNumber).IsRequired();
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.WaiterName).HasMaxLength(100);
                entity.Property(e => e.CustomerName).HasMaxLength(100);
                entity.Property(e => e.CustomerPhone).HasMaxLength(20);
                entity.Property(e => e.Notes).HasMaxLength(500);
                entity.Property(e => e.Status).IsRequired();
                entity.Property(e => e.Subtotal).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalAmount).HasColumnType("decimal(18,2)");
                entity.Property(e => e.OrderStartTime).IsRequired();
                entity.Property(e => e.CartId).HasMaxLength(50);
                entity.Property(e => e.SessionId).HasMaxLength(100);
                entity.Property(e => e.StatusHistory).HasMaxLength(1000);
            });

            // TableOrderItem configuration - Basit konfigürasyon
            builder.Entity<TableOrderItem>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("Id"); // Id property'sini Id sütununa map et (PostgreSQL case sensitivity için)
                entity.Property(e => e.CreatedAt).HasColumnName("CreatedAt"); // BaseEntity'den gelen CreatedAt'i CreatedAt sütununa map et
                entity.Property(e => e.UpdatedAt).HasColumnName("UpdatedAt"); // BaseEntity'den gelen UpdatedAt'i UpdatedAt sütununa map et
                entity.Property(e => e.CreatedBy).HasColumnName("CreatedBy"); // BaseEntity'den gelen CreatedBy'i CreatedBy sütununa map et
                entity.Property(e => e.UpdatedBy).HasColumnName("UpdatedBy"); // BaseEntity'den gelen UpdatedBy'i UpdatedBy sütununa map et
                entity.Property(e => e.IsActive).HasColumnName("IsActive"); // BaseEntity'den gelen IsActive'i IsActive sütununa map et
                entity.Property(e => e.TableOrderId).IsRequired().HasMaxLength(50);
                entity.Property(e => e.ProductId).IsRequired();
                entity.Property(e => e.ProductName).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Quantity).IsRequired();
                entity.Property(e => e.UnitPrice).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalPrice).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Notes).HasMaxLength(500);
                entity.Property(e => e.TaxType).IsRequired();
                entity.Property(e => e.TaxRate).HasColumnType("decimal(5,2)");
                entity.Property(e => e.Status).IsRequired();

                // Foreign key ilişkisi - TableOrderId string olarak tanımlanmış
                entity.HasOne(e => e.TableOrder)
                      .WithMany(o => o.Items)
                      .HasForeignKey(e => e.TableOrderId)
                      .HasPrincipalKey(o => o.TableOrderId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TableOrderItemModifier>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TableOrderItemId).IsRequired();
                entity.Property(e => e.ModifierId).IsRequired();
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Price).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Quantity).IsRequired();
                entity.HasOne(e => e.TableOrderItem)
                    .WithMany(ti => ti.Modifiers)
                    .HasForeignKey(e => e.TableOrderItemId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.ToTable("table_order_item_modifiers");
            });

            // Receipt configuration
            builder.Entity<Receipt>(entity =>
            {
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => e.ReceiptNumber).IsUnique();
                entity.HasIndex(e => e.PaymentId);
                entity.Property(e => e.ReceiptNumber).IsRequired().HasColumnType("text");
                entity.Property(e => e.JwsHeader).HasColumnType("text");
                entity.Property(e => e.JwsPayload).HasColumnType("text");
                entity.Property(e => e.JwsSignature).HasColumnType("text");
                entity.Property(e => e.SignatureValue).HasColumnType("text");
                entity.Property(e => e.PrevSignatureValue).HasColumnType("text");
                entity.Property(e => e.CountryCodeAtIssue)
                    .HasColumnName("country_code_at_issue")
                    .HasMaxLength(2);
                entity.Property(e => e.VatRegimeAtIssue)
                    .HasColumnName("vat_regime_at_issue")
                    .HasConversion<string>()
                    .HasMaxLength(VatRegimeNames.MaxLength);
                entity.Property(e => e.IsOutageReceipt).HasDefaultValue(false);
            });

            builder.Entity<DeReceiptSequence>(entity =>
            {
                entity.ToTable("de_receipt_sequences");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.CashRegisterId).IsRequired();
                entity.Property(e => e.NextSequence).IsRequired();

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => e.CashRegisterId).IsUnique()
                    .HasDatabaseName("IX_de_receipt_sequences_cash_register_id");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("IX_de_receipt_sequences_tenant_id");
            });

            builder.Entity<DeTseSignature>(entity =>
            {
                entity.ToTable("de_tse_signatures");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.PaymentDetailsId).IsRequired();
                entity.Property(e => e.TssId).HasMaxLength(64).IsRequired();
                entity.Property(e => e.TransactionId).HasMaxLength(64).IsRequired();
                entity.Property(e => e.Signature).IsRequired();
                entity.Property(e => e.SignatureAlgorithm).HasMaxLength(32);
                entity.Property(e => e.CertificateSerial).HasMaxLength(128);
                entity.Property(e => e.SignedAtUtc).IsRequired();

                entity.HasOne(e => e.Payment)
                    .WithMany()
                    .HasForeignKey(e => e.PaymentDetailsId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => e.PaymentDetailsId).IsUnique()
                    .HasDatabaseName("IX_de_tse_signatures_payment_details_id");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("IX_de_tse_signatures_tenant_id");
            });

            builder.Entity<PeppolParticipant>(entity =>
            {
                entity.ToTable("peppol_participants");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.ParticipantId).HasMaxLength(255).IsRequired();
                entity.Property(e => e.ApEnvironment).HasMaxLength(8).IsRequired();
                entity.Property(e => e.LegalEntityId).HasMaxLength(255);
                entity.Property(e => e.EIdentifierScheme).HasMaxLength(64);
                entity.Property(e => e.EIdentifierValue).HasMaxLength(255);
                entity.Property(e => e.CreatedAtUtc).IsRequired();
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => new { e.TenantId, e.ParticipantId }).IsUnique()
                    .HasDatabaseName("IX_peppol_participants_tenant_id_participant_id");
            });

            builder.Entity<EinvoiceSubmission>(entity =>
            {
                entity.ToTable("einvoice_submissions");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.InvoiceId).IsRequired();
                entity.Property(e => e.Status).HasMaxLength(16).IsRequired();
                entity.Property(e => e.CorrelationId).IsRequired();
                entity.Property(e => e.FailureReason).HasMaxLength(512);
                entity.Property(e => e.ProviderMessageId).HasMaxLength(255);
                entity.Property(e => e.ProviderStatus).HasMaxLength(64);
                entity.Property(e => e.ProviderAttemptCount).HasDefaultValue(0).IsRequired();
                entity.Property(e => e.CreatedAtUtc).IsRequired();
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Invoice>()
                    .WithMany()
                    .HasForeignKey(e => e.InvoiceId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("IX_einvoice_submissions_tenant_id");
                entity.HasIndex(e => e.InvoiceId)
                    .HasDatabaseName("IX_einvoice_submissions_invoice_id");
                entity.HasIndex(e => e.CorrelationId)
                    .HasDatabaseName("IX_einvoice_submissions_correlation_id");
            });

            builder.Entity<ChReceiptSequence>(entity =>
            {
                entity.ToTable("ch_receipt_sequences");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.CashRegisterId).IsRequired();
                entity.Property(e => e.NextSequence).IsRequired();

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => e.CashRegisterId).IsUnique()
                    .HasDatabaseName("IX_ch_receipt_sequences_cash_register_id");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("IX_ch_receipt_sequences_tenant_id");
            });

            builder.Entity<EuReceiptSequence>(entity =>
            {
                entity.ToTable("eu_receipt_sequences");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.CashRegisterId).IsRequired();
                entity.Property(e => e.NextSequence).IsRequired();

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.CashRegister)
                    .WithMany()
                    .HasForeignKey(e => e.CashRegisterId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => e.CashRegisterId).IsUnique()
                    .HasDatabaseName("IX_eu_receipt_sequences_cash_register_id");
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("IX_eu_receipt_sequences_tenant_id");
            });

            // Receipt sequence: one row per (CashRegisterId, date).
            builder.Entity<ReceiptSequence>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => new { e.CashRegisterId, e.SequenceDate }).IsUnique();
                entity.Property(e => e.CashRegisterId).IsRequired().HasColumnName("cash_register_id");
                entity.Property(e => e.SequenceDate).IsRequired();
                entity.Property(e => e.NextSequence).IsRequired();
                entity.Property(e => e.UpdatedAt).IsRequired();
            });

            // Signature chain state: one row per cash register (UUID); FOR UPDATE when signing.
            builder.Entity<SignatureChainState>(entity =>
            {
                entity.HasKey(e => e.Id);
                // Raw chain bootstrap inserts omit tenant_id. The live database defaults it to the platform tenant.
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired()
                    .HasDefaultValue(SystemTenantIds.Platform);
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => e.CashRegisterId).IsUnique();
                entity.Property(e => e.CashRegisterId).IsRequired().HasColumnName("cash_register_id");
                entity.Property(e => e.LastSignature).HasColumnType("text");
                entity.Property(e => e.LastCounter).IsRequired();
                entity.Property(e => e.LastTurnoverCounterCents).IsRequired().HasColumnName("last_turnover_counter_cents");
                entity.Property(e => e.UpdatedAt).IsRequired();
            });

            // Sprint 5: Legal hold – date range; audit cleanup must not delete logs whose date falls within an active hold.
            builder.Entity<LegalHold>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.FromDate).IsRequired();
                entity.Property(e => e.ToDate).IsRequired();
                entity.Property(e => e.IsActive).IsRequired();
                entity.Property(e => e.CreatedAt).IsRequired();
            });

            builder.Entity<AuditReportSchedule>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.CreatedByUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
                entity.Property(e => e.FiltersJson).IsRequired().HasColumnType("jsonb");
                entity.Property(e => e.ScheduleCron).IsRequired().HasMaxLength(100);
                entity.Property(e => e.RecipientsJson).IsRequired().HasColumnType("jsonb");
                entity.Property(e => e.Format).IsRequired().HasMaxLength(20);
                entity.Property(e => e.IsActive).IsRequired();
                entity.Property(e => e.CreatedAtUtc).IsRequired();
                entity.HasIndex(e => new { e.TenantId, e.IsActive, e.NextRunUtc });
            });

            builder.Entity<OperationalReportSchedule>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.CreatedByUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.ReportType).IsRequired().HasMaxLength(80);
                entity.Property(e => e.FiltersJson).IsRequired().HasColumnType("jsonb");
                entity.Property(e => e.ScheduleCron).IsRequired().HasMaxLength(100);
                entity.Property(e => e.RecipientsJson).IsRequired().HasColumnType("jsonb");
                entity.Property(e => e.Format).IsRequired().HasMaxLength(20);
                entity.Property(e => e.IsActive).IsRequired();
                entity.Property(e => e.CreatedAtUtc).IsRequired();
                entity.HasIndex(e => new { e.TenantId, e.IsActive, e.NextRunUtc });
            });

            builder.Entity<DepExportHistory>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.CashRegisterId).IsRequired();
                entity.Property(e => e.FromUtc).IsRequired();
                entity.Property(e => e.ToUtc).IsRequired();
                entity.Property(e => e.ExportedAt).IsRequired();
                entity.Property(e => e.ExportedByUserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.FileName).IsRequired().HasMaxLength(260);
                entity.Property(e => e.FileSizeBytes).IsRequired();
                entity.Property(e => e.SignatureCount).IsRequired();
                entity.Property(e => e.GroupCount).IsRequired();
                entity.Property(e => e.LegacyJwsCount).IsRequired();
                entity.Property(e => e.Status).IsRequired().HasMaxLength(32);
                entity.Property(e => e.StoragePath).HasMaxLength(1024);
                entity.Property(e => e.DownloadToken).HasMaxLength(64);
                entity.Property(e => e.DownloadCount).IsRequired().HasDefaultValue(0);
                entity.Property(e => e.IsSimulated).IsRequired().HasDefaultValue(false);
                entity.Property(e => e.SimulationNote).HasMaxLength(500);
                entity.Property(e => e.ValidationStatus).HasMaxLength(16);
                entity.Property(e => e.ValidationReportJson).HasColumnType("jsonb");
                entity.Property(e => e.ArchivePath).HasMaxLength(1024);
                entity.Property(e => e.ArchiveChecksum).HasMaxLength(64);
                entity.Property(e => e.PurgeReason).HasMaxLength(200);
                entity.HasIndex(e => new { e.TenantId, e.CashRegisterId, e.ExportedAt });
                entity.HasIndex(e => e.ExportedAt);
                entity.HasIndex(e => e.ScheduleId).HasFilter("\"schedule_id\" IS NOT NULL");
                entity.HasIndex(e => e.DownloadToken)
                    .IsUnique()
                    .HasFilter("\"download_token\" IS NOT NULL");
                entity.HasIndex(e => new { e.TenantId, e.ExpiresAt });
                entity.HasIndex(e => new { e.TenantId, e.ValidationStatus });
                entity.HasIndex(e => new { e.TenantId, e.ArchivedAt });
                entity.HasIndex(e => e.RetentionUntil)
                    .HasFilter("\"retention_until\" IS NOT NULL AND \"purged_at\" IS NULL");
            });

            builder.Entity<FiskalyOperationHistory>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.TenantName).HasMaxLength(200);
                entity.Property(e => e.OperationType).IsRequired().HasMaxLength(32);
                entity.Property(e => e.Status).IsRequired().HasMaxLength(16);
                entity.Property(e => e.CashRegisterId).IsRequired();
                entity.Property(e => e.CashRegisterName).HasMaxLength(160);
                entity.Property(e => e.ReceiptNumber).HasMaxLength(64);
                entity.Property(e => e.ReceiptId).HasMaxLength(80);
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.UserDisplayName).HasMaxLength(200);
                entity.Property(e => e.RequestPayloadJson).HasColumnType("jsonb");
                entity.Property(e => e.ResponsePayloadJson).HasColumnType("jsonb");
                entity.Property(e => e.ErrorCode).HasMaxLength(64);
                entity.Property(e => e.RetryCount).IsRequired().HasDefaultValue(0);
                entity.Property(e => e.CreatedAtUtc).IsRequired();
                entity.Property(e => e.ErrorReviewStatus).IsRequired().HasMaxLength(16).HasDefaultValue(FiskalyErrorReviewStatuses.Open);
                entity.Property(e => e.ErrorReviewedByUserId).HasMaxLength(450);
                entity.HasIndex(e => new { e.TenantId, e.CreatedAtUtc });
                entity.HasIndex(e => new { e.TenantId, e.OperationType, e.CreatedAtUtc });
                entity.HasIndex(e => new { e.TenantId, e.Status, e.CreatedAtUtc });
                entity.HasIndex(e => new { e.TenantId, e.ErrorReviewStatus, e.CreatedAtUtc });
                entity.HasIndex(e => e.ReceiptNumber);
                entity.HasOne<FiskalyOperationHistory>()
                    .WithMany()
                    .HasForeignKey(e => e.RetriedFromId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<ReportPdf>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.ReportType).IsRequired().HasMaxLength(32);
                entity.Property(e => e.ReportId).IsRequired();
                entity.Property(e => e.PdfPath).IsRequired().HasMaxLength(500);
                entity.Property(e => e.GeneratedAt).IsRequired();
                entity.Property(e => e.GeneratedByUserId)
                    .IsRequired()
                    .HasConversion(AspNetUserIdConverter);
                entity.Property(e => e.FileSizeBytes).IsRequired();
                entity.Property(e => e.Language).IsRequired().HasMaxLength(8);
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => new { e.TenantId, e.ReportType, e.ReportId, e.Language }).IsUnique();
            });

            builder.Entity<DepExportSchedule>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.CashRegisterId).IsRequired();
                entity.Property(e => e.ScheduleType).IsRequired().HasMaxLength(16);
                entity.Property(e => e.DayOfMonth).IsRequired();
                entity.Property(e => e.TimeOfDay).IsRequired().HasMaxLength(5);
                entity.Property(e => e.IsActive).IsRequired();
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.HasIndex(e => new { e.TenantId, e.IsActive, e.NextRunAt });
                entity.HasIndex(e => e.CashRegisterId);
            });

            builder.Entity<DepExportCompliancePeriod>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.PeriodType).IsRequired().HasMaxLength(16);
                entity.Property(e => e.PeriodStart).IsRequired();
                entity.Property(e => e.PeriodEnd).IsRequired();
                entity.Property(e => e.Status).IsRequired().HasMaxLength(16);
                entity.Property(e => e.ExportedBy).HasMaxLength(450);
                entity.Property(e => e.FileName).HasMaxLength(260);
                entity.Property(e => e.FileHash).HasMaxLength(64);
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.HasIndex(e => new { e.TenantId, e.PeriodType, e.PeriodStart, e.PeriodEnd }).IsUnique();
                entity.HasIndex(e => new { e.TenantId, e.Status });
                entity.HasIndex(e => e.HistoryId).HasFilter("\"history_id\" IS NOT NULL");
                entity.HasOne<DepExportHistory>()
                    .WithMany()
                    .HasForeignKey(e => e.HistoryId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<DepExportComplianceScoreSnapshot>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.Score).IsRequired();
                entity.Property(e => e.Grade).IsRequired().HasMaxLength(1);
                entity.Property(e => e.CalculatedAt).IsRequired();
                entity.Property(e => e.FactorsJson).IsRequired().HasColumnType("jsonb");
                entity.Property(e => e.CriticalIssuesJson).IsRequired().HasColumnType("jsonb");
                entity.Property(e => e.WarningsJson).IsRequired().HasColumnType("jsonb");
                entity.HasIndex(e => new { e.TenantId, e.CalculatedAt });
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<DepExportAuditEntry>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).IsRequired();
                entity.Property(e => e.Action).IsRequired().HasMaxLength(32);
                entity.Property(e => e.ExportName).IsRequired().HasMaxLength(260);
                entity.Property(e => e.UserEmail).HasMaxLength(256);
                entity.Property(e => e.UserId).HasMaxLength(450);
                entity.Property(e => e.UserRole).HasMaxLength(50);
                entity.Property(e => e.ActionAt).IsRequired();
                entity.Property(e => e.IpAddress).HasMaxLength(45);
                entity.Property(e => e.UserAgent).HasMaxLength(500);
                entity.Property(e => e.Details).HasColumnType("text");
                entity.HasIndex(e => new { e.TenantId, e.ActionAt });
                entity.HasIndex(e => new { e.TenantId, e.Action });
                entity.HasIndex(e => e.ExportHistoryId);
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<BackupRuntimeExecutionPreference>(entity =>
            {
                entity.ToTable("backup_runtime_execution_preferences");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Mode).IsRequired();
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
                entity.Property(e => e.UpdatedByUserId).HasMaxLength(450);
            });

            builder.Entity<BackupSettings>(entity =>
            {
                entity.ToTable("backup_settings");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ScheduleCron).IsRequired().HasMaxLength(120);
                entity.Property(e => e.RetentionDays).IsRequired();
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
            });

            builder.Entity<BackupRetentionPolicySettings>(entity =>
            {
                entity.ToTable("backup_retention_policy_settings");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.HotRetentionDays).IsRequired();
                entity.Property(e => e.WarmRetentionDays).IsRequired();
                entity.Property(e => e.ColdRetentionYears).IsRequired();
                entity.Property(e => e.ColdStorageEnabled).IsRequired();
                entity.Property(e => e.LegalRetentionEnforced).IsRequired();
                entity.Property(e => e.CloudProvider).IsRequired().HasMaxLength(32);
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
                entity.Property(e => e.UpdatedByUserId).HasMaxLength(450);
            });

            builder.Entity<BackupScheduleConfiguration>(entity =>
            {
                entity.ToTable("backup_schedule_configurations");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.TenantId).IsUnique();
                entity.Property(e => e.ScheduleCron).IsRequired().HasMaxLength(120);
                entity.Property(e => e.RetentionDays).IsRequired();
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<DevelopmentModeSettings>(entity =>
            {
                entity.ToTable("development_mode_settings");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Enabled).IsRequired();
                entity.Property(e => e.BypassLicense).IsRequired();
                entity.Property(e => e.BypassNtpCheck).IsRequired();
                entity.Property(e => e.BypassTseCheck).IsRequired();
                entity.Property(e => e.SimulateOffline).IsRequired();
                entity.Property(e => e.ForceOnline).IsRequired();
                entity.Property(e => e.ValidDays).IsRequired();
                entity.Property(e => e.Features)
                    .HasColumnType("jsonb")
                    .HasConversion(
                        v => JsonSerializer.Serialize(v),
                        v => string.IsNullOrEmpty(v) ? Array.Empty<string>() : JsonSerializer.Deserialize<string[]>(v) ?? Array.Empty<string>(),
                        JsonCollectionComparer<string[]>())
                    .IsRequired();
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
                entity.HasData(new global::KasseAPI_Final.Models.DevelopmentModeSettings
                {
                    Id = global::KasseAPI_Final.Models.DevelopmentModeSettings.SingletonId,
                    Enabled = true,
                    BypassLicense = true,
                    BypassNtpCheck = true,
                    BypassTseCheck = false,
                    SimulateOffline = false,
                    ForceOnline = true,
                    ValidDays = 365,
                    Features = [],
                    UpdatedAtUtc = new DateTime(2026, 6, 11, 12, 0, 0, DateTimeKind.Utc),
                    UpdatedByUserId = null,
                });
            });

            builder.Entity<RksvRuntimeConfig>(entity =>
            {
                entity.ToTable("rksv_runtime_config");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Mode).HasMaxLength(32).IsRequired();
                entity.Property(e => e.TseMode).HasMaxLength(32).IsRequired();
                entity.Property(e => e.FinanzOnlineMode).HasMaxLength(32).IsRequired();
                entity.Property(e => e.ShowDemoLabel).IsRequired();
                entity.Property(e => e.BypassTseInDevelopment).IsRequired();
                entity.Property(e => e.UpdatedAtUtc).IsRequired();
            });

            builder.Entity<BackupRun>(entity =>
            {
                entity.ToTable("backup_runs");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.RequestedAt);
                entity.HasIndex(e => e.Status);
                entity.HasIndex(e => e.TenantId)
                    .HasDatabaseName("ix_backup_runs_tenant_id")
                    .HasFilter("tenant_id IS NOT NULL");
                entity.HasIndex(e => e.Strategy)
                    .HasDatabaseName("ix_backup_runs_strategy");
                entity.Property(e => e.RequestedFromIp).HasMaxLength(128);
                entity.Property(e => e.DownloadCount).HasDefaultValue(0);
                entity.HasIndex(e => e.LegalHold)
                    .HasDatabaseName("ix_backup_runs_legal_hold")
                    .HasFilter("legal_hold = TRUE");
                entity.HasIndex(e => e.NextRetryAtUtc)
                    .HasDatabaseName("ix_backup_runs_next_retry_at")
                    .HasFilter("next_retry_at_utc IS NOT NULL");
                entity.HasIndex(e => e.LeaseExpiresAtUtc)
                    .HasDatabaseName("ix_backup_runs_lease_expires_stale_reaper")
                    .HasFilter("status IN (1, 2)");
                entity.HasIndex(e => e.IdempotencyKey)
                    .IsUnique()
                    .HasFilter("idempotency_key IS NOT NULL");
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasMany(e => e.Artifacts)
                    .WithOne(a => a.BackupRun!)
                    .HasForeignKey(a => a.BackupRunId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany(e => e.Verifications)
                    .WithOne(v => v.BackupRun!)
                    .HasForeignKey(v => v.BackupRunId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<BackupArtifact>(entity =>
            {
                entity.ToTable("backup_artifacts");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.BackupRunId);
                entity.HasIndex(e => e.StorageTier)
                    .HasDatabaseName("ix_backup_artifacts_storage_tier");
                entity.Property(e => e.CloudLocator).HasMaxLength(512);
                entity.Property(e => e.CloudProvider).HasMaxLength(32);
                entity.HasIndex(e => e.ContentHashSha256)
                    .HasDatabaseName("ix_backup_artifacts_content_hash")
                    .HasFilter("content_hash_sha256 IS NOT NULL");
            });

            builder.Entity<BackupVerification>(entity =>
            {
                entity.ToTable("backup_verifications");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.BackupRunId);
                entity.HasIndex(e => e.StartedAt);
            });

            builder.Entity<RestoreVerificationRun>(entity =>
            {
                entity.ToTable("restore_verification_runs");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.IdempotencyKey).HasMaxLength(200);
                entity.HasIndex(e => e.RequestedAt);
                entity.HasIndex(e => e.Status);
                entity.HasIndex(e => e.LeaseExpiresAtUtc)
                    .HasDatabaseName("ix_restore_verification_runs_lease_expires_stale_reaper")
                    .HasFilter("status = 1");
                entity.HasIndex(e => e.SourceBackupRunId);
                entity.HasOne(e => e.SourceBackupRun)
                    .WithMany()
                    .HasForeignKey(e => e.SourceBackupRunId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(e => e.SourceBackupArtifactId);
                entity.HasOne(e => e.SourceBackupArtifact)
                    .WithMany()
                    .HasForeignKey(e => e.SourceBackupArtifactId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(e => e.IdempotencyKey)
                    .IsUnique()
                    .HasDatabaseName("ux_restore_verification_runs_idempotency_key")
                    .HasFilter("idempotency_key IS NOT NULL");
                entity.Property(e => e.PostRestoreL4ContinuityProofState).HasConversion<int>();
            });

            builder.Entity<ManualRestoreRequest>(entity =>
            {
                entity.ToTable("manual_restore_requests");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.Status);
                entity.HasIndex(e => e.RequestedAt);
                entity.HasIndex(e => e.BackupRunId);
                entity.HasOne(e => e.BackupRun)
                    .WithMany()
                    .HasForeignKey(e => e.BackupRunId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.RestoreVerificationRun)
                    .WithMany()
                    .HasForeignKey(e => e.RestoreVerificationRunId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<PaymentReversalApproval>(entity =>
            {
                entity.ToTable("payment_reversal_approvals");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => new { e.TenantId, e.PaymentId, e.Status });
                entity.HasIndex(e => e.IdempotencyKey)
                    .HasDatabaseName("ix_payment_reversal_approvals_idempotency_key")
                    .HasFilter("idempotency_key IS NOT NULL");
                entity.Property(e => e.Operation).HasConversion<int>();
                entity.Property(e => e.Status).HasConversion<int>();
            });

            builder.Entity<SuspiciousTransactionAlert>(entity =>
            {
                entity.ToTable("suspicious_transaction_alerts");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => new { e.TenantId, e.DedupKey, e.DetectedAtUtc });
                entity.HasIndex(e => new { e.TenantId, e.Status, e.DetectedAtUtc });
                entity.Property(e => e.AlertType).HasConversion<int>();
                entity.Property(e => e.Severity).HasConversion<int>();
                entity.Property(e => e.Status).HasConversion<int>();
            });

            builder.Entity<RiskScore>(entity =>
            {
                entity.ToTable("risk_scores");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
                entity.Property(e => e.ActionType).IsRequired().HasMaxLength(128);
                entity.Property(e => e.RiskLevel).IsRequired().HasMaxLength(32);
                entity.Property(e => e.Reason).IsRequired().HasColumnType("text");
                entity.Property(e => e.Resolution).HasColumnType("text");
                entity.Property(e => e.DetailsJson).HasColumnType("jsonb");
                entity.Property(e => e.ResolvedBy).HasMaxLength(450);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_risk_scores_tenant_id");
                entity.HasIndex(e => e.UserId).HasDatabaseName("idx_risk_scores_user_id");
                entity.HasIndex(e => e.CreatedAt).HasDatabaseName("idx_risk_scores_created_at");
                entity.HasIndex(e => new { e.TenantId, e.IsResolved, e.Score })
                    .HasDatabaseName("idx_risk_scores_tenant_resolved_score");
                entity.HasOne<Tenant>()
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TseBackupRecord>(entity =>
            {
                entity.ToTable("tse_backups");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Payload).IsRequired();
                entity.Property(e => e.EncryptionKind).IsRequired().HasMaxLength(32);
                entity.Property(e => e.CreatedBy).HasMaxLength(450);
                entity.Property(e => e.Notes).HasMaxLength(256);
                entity.HasIndex(e => e.TenantId).HasDatabaseName("idx_tse_backups_tenant_id");
                entity.HasIndex(e => e.CreatedAt).HasDatabaseName("idx_tse_backups_created_at");
                entity.HasIndex(e => new { e.TenantId, e.CreatedAt })
                    .HasDatabaseName("idx_tse_backups_tenant_created");
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Vouchers (Gutscheine): configured last so FK delete behaviors are not overridden by model conventions.
            builder.Entity<Voucher>(entity =>
            {
                entity.ToTable("vouchers");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.CodeHash).HasColumnName("code_hash").IsRequired().HasMaxLength(64);
                entity.Property(e => e.MaskedCode).HasColumnName("masked_code").IsRequired().HasMaxLength(32);
                entity.Property(e => e.InitialAmount).HasColumnName("initial_amount").HasColumnType("decimal(18,2)").IsRequired();
                entity.Property(e => e.RemainingAmount).HasColumnName("remaining_amount").HasColumnType("decimal(18,2)").IsRequired();
                entity.Property(e => e.Currency).HasColumnName("currency").IsRequired().HasMaxLength(3);
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasConversion<int>();
                entity.Property(e => e.ValidFromUtc).HasColumnName("valid_from_utc").IsRequired();
                entity.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at_utc").IsRequired();
                entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
                entity.Property(e => e.CancelledAtUtc).HasColumnName("cancelled_at_utc");
                entity.Property(e => e.CancellationReason).HasColumnName("cancellation_reason").HasMaxLength(500);
                entity.Property(e => e.InternalNote).HasColumnName("internal_note").HasMaxLength(500);
                entity.Property(e => e.CustomerId).HasColumnName("customer_id");

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Customer)
                    .WithMany()
                    .HasForeignKey(e => e.CustomerId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => e.CustomerId);
                entity.HasIndex(e => e.Status);
                entity.HasIndex(e => e.ExpiresAtUtc);
                entity.HasIndex(e => e.CodeHash);
                entity.HasIndex(e => new { e.TenantId, e.CodeHash }).IsUnique();
                entity.HasIndex(e => e.CreatedAtUtc);
            });

            builder.Entity<VoucherLedgerEntry>(entity =>
            {
                entity.ToTable("voucher_ledger_entries");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.Property(e => e.VoucherId).HasColumnName("voucher_id").IsRequired();
                entity.Property(e => e.PaymentId).HasColumnName("payment_id");
                entity.Property(e => e.ReceiptId).HasColumnName("receipt_id");
                entity.Property(e => e.Type).HasColumnName("type").IsRequired().HasConversion<int>();
                entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("decimal(18,2)").IsRequired();
                entity.Property(e => e.BalanceAfter).HasColumnName("balance_after").HasColumnType("decimal(18,2)").IsRequired();
                entity.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id").IsRequired().HasMaxLength(450);
                entity.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
                entity.Property(e => e.CorrelationId).HasColumnName("correlation_id").HasMaxLength(100);
                entity.Property(e => e.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(128);

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Voucher)
                    .WithMany(v => v.LedgerEntries)
                    .HasForeignKey(e => e.VoucherId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Payment)
                    .WithMany()
                    .HasForeignKey(e => e.PaymentId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.Receipt)
                    .WithMany()
                    .HasForeignKey(e => e.ReceiptId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => e.VoucherId);
                entity.HasIndex(e => e.PaymentId);
                entity.HasIndex(e => e.ReceiptId);
                entity.HasIndex(e => e.CreatedAtUtc);
                entity.HasIndex(e => e.IdempotencyKey).IsUnique().HasFilter("\"idempotency_key\" IS NOT NULL");
            });

            builder.Entity<ReceiptItem>(entity =>
            {
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
            });

            builder.Entity<ReceiptTaxLine>(entity =>
            {
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
            });

            builder.Entity<FinanzOnlineSubmission>(entity =>
            {
                entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired();
                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.TenantId);
                entity.HasIndex(e => e.InvoiceId);
            });

            // Defensive: every ITenantEntity must have TenantId as PK or as the leading column of an index.
            // Explicit HasIndex calls above already cover current entities; this catches regressions.
            EnsureTenantIdIndexesForITenantEntities(builder);

            // Global query filter: fail-closed — no ambient tenant means no tenant-scoped rows (never expose all tenants).
            // Customer is excluded here and gets a dedicated filter below that also passes system rows (walk-in guest)
            // so the single shared guest customer stays resolvable under every tenant (POS payments, RKSV special receipts).
            //
            // EF Core may log PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning when a required
            // navigation points at a filtered principal (especially Customer, whose filter includes IsSystem).
            // Those are expected when both ends share the same tenant filter — EF cannot prove captured
            // ICurrentTenantAccessor expressions are equivalent. Fix only true mismatches: mark the navigation
            // optional (FK stays required) as with Benefit* → Customer and LicenseReminder → LicenseSale.
            //
            // Do not implement ITenantEntity on cross-tenant scheduler tables (e.g. AuditReportSchedule,
            // DepExportSchedule) without updating hosted services to IgnoreQueryFilters() when discovering due work.
            foreach (var entityType in builder.Model.GetEntityTypes()
                .Where(t => t.ClrType?.GetInterface(nameof(ITenantEntity)) != null
                    && t.ClrType != typeof(Customer)))
            {
                var clrType = entityType.ClrType!;
                var filter = (LambdaExpression)typeof(AppDbContext)
                    .GetMethod(nameof(CreateTenantQueryFilter), BindingFlags.Instance | BindingFlags.NonPublic)!
                    .MakeGenericMethod(clrType)
                    .Invoke(this, null)!;
                builder.Entity(clrType).HasQueryFilter(filter);
                _logger.LogDebug("Added query filter for {EntityType}", clrType.Name);
            }

            // Customer: tenant filter with a system-row exemption (guest/walk-in is a single global row shared across tenants).
            builder.Entity<Customer>().HasQueryFilter(c =>
                c.IsSystem || (_tenantAccessor.TenantId != null && c.TenantId == _tenantAccessor.TenantId));

            _logger.LogDebug("AppDbContext model configuration completed with TableOrder support");
        }

        /// <summary>
        /// Ensures each <see cref="ITenantEntity"/> has an index that starts with <c>TenantId</c>
        /// (or a TenantId-only primary key). Does not add a redundant standalone index when a composite
        /// already leads with TenantId.
        /// </summary>
        private static void EnsureTenantIdIndexesForITenantEntities(ModelBuilder builder)
        {
            foreach (var entityType in builder.Model.GetEntityTypes())
            {
                var clr = entityType.ClrType;
                if (clr is null || clr.GetInterface(nameof(ITenantEntity)) is null)
                    continue;

                var tenantProp = entityType.FindProperty(nameof(ITenantEntity.TenantId));
                if (tenantProp is null)
                    continue;

                var pk = entityType.FindPrimaryKey();
                if (pk is not null
                    && pk.Properties.Count == 1
                    && pk.Properties[0] == tenantProp)
                    continue;

                var hasLeadingTenantIndex = entityType.GetIndexes()
                    .Any(ix => ix.Properties.Count > 0 && ix.Properties[0] == tenantProp);
                if (hasLeadingTenantIndex)
                    continue;

                builder.Entity(clr).HasIndex(nameof(ITenantEntity.TenantId));
            }
        }

        private Expression<Func<TEntity, bool>> CreateTenantQueryFilter<TEntity>()
            where TEntity : class, ITenantEntity =>
            e => _tenantAccessor.TenantId != null && e.TenantId == _tenantAccessor.TenantId;

        /// <summary>
        /// <c>timestamptz</c> columns: Npgsql rejects non-UTC <see cref="DateTime"/> on parameters and on many write paths.
        /// Before save, coerce every mapped <see cref="DateTime"/> / <see cref="DateTime?"/> on those columns to UTC.
        /// <list type="bullet">
        /// <item><description><strong>Instant semantics</strong> (default): <see cref="PostgreSqlUtcDateTime.InstantToPersistUtc"/> — Local→UTC; Unspecified→UTC kind (UTC clock ticks; use <see cref="DateTime.UtcNow"/> at source).</description></item>
        /// <item><description><strong>Vienna calendar anchor</strong> (e.g. daily closing label): <see cref="PostgreSqlUtcDateTime.ViennaCalendarAnchorToPersistUtc"/> — Unspecified date is that calendar day at 00:00 in Europe/Vienna.</description></item>
        /// <item><description>Properties mapped to PostgreSQL <c>date</c> only (not <c>timestamptz</c>) are skipped.</description></item>
        /// </list>
        /// Production registers <see cref="NpgsqlTimestamptzUtcParameterInterceptor"/> (see <c>Program.cs</c> <c>AddInterceptors</c> or <see cref="AppDbContextNpgsqlExtensions.UseAppNpgsql"/>) so ADO parameters are UTC even when the change tracker coerces <see cref="DateTime.Kind"/>.
        /// Test seam: <see cref="ApplyTimestamptzWriteNormalizationForTests"/> — the InMemory provider often resets tracked <see cref="DateTime.Kind"/> to <see cref="DateTimeKind.Unspecified"/>; assert normalized instants via ticks or use PostgreSQL integration tests for kind round-trips.
        /// </summary>
        internal void ApplyTimestamptzWriteNormalizationForTests() => NormalizeTimestamptzDateTimesBeforeSave();

        private void NormalizeTimestamptzDateTimesBeforeSave()
        {
            foreach (var entry in ChangeTracker.Entries())
            {
                if (entry.State != EntityState.Added && entry.State != EntityState.Modified)
                    continue;

                var entityClrType = entry.Metadata.ClrType;

                foreach (var meta in entry.Metadata.GetProperties())
                {
                    if (meta.IsShadowProperty())
                        continue;
                    if (!IsTimestamptzDateTimeProperty(meta))
                        continue;

                    var clr = meta.ClrType;
                    if (clr == typeof(DateTime))
                    {
                        var current = (DateTime)entry.CurrentValues[meta.Name]!;
                        entry.CurrentValues[meta.Name] = NormalizeTimestamptzDateTime(current, entityClrType, meta.Name);
                    }
                    else if (clr == typeof(DateTime?))
                    {
                        var nullable = (DateTime?)entry.CurrentValues[meta.Name];
                        if (!nullable.HasValue)
                            continue;
                        entry.CurrentValues[meta.Name] = NormalizeTimestamptzDateTime(nullable.Value, entityClrType, meta.Name);
                    }
                }
            }
        }

        /// <summary>Explicit <c>timestamptz</c> properties that store an Austria business-calendar day (00:00 Vienna), not a raw UTC instant.</summary>
        private static readonly (Type EntityType, string PropertyName)[] ViennaCalendarTimestamptzProperties =
        {
            (typeof(DailyClosing), nameof(DailyClosing.ClosingDate)),
        };

        private static bool IsViennaCalendarTimestamptzProperty(Type entityClrType, string propertyName)
        {
            foreach (var (t, p) in ViennaCalendarTimestamptzProperties)
            {
                if (p != propertyName)
                    continue;
                if (t.IsAssignableFrom(entityClrType))
                    return true;
            }

            return false;
        }

        private static DateTime NormalizeTimestamptzDateTime(DateTime value, Type entityClrType, string propertyName)
        {
            if (IsViennaCalendarTimestamptzProperty(entityClrType, propertyName))
                return PostgreSqlUtcDateTime.ViennaCalendarAnchorToPersistUtc(value);
            return PostgreSqlUtcDateTime.InstantToPersistUtc(value);
        }

        private static bool IsTimestamptzDateTimeProperty(IProperty property)
        {
            var clr = property.ClrType;
            var underlying = Nullable.GetUnderlyingType(clr) ?? clr;
            if (underlying != typeof(DateTime))
                return false;

            string? storeType = null;
            try
            {
                storeType = property.GetColumnType();
            }
            catch (InvalidCastException)
            {
                // In-memory tests: no relational type mapping; treat DateTime like Npgsql timestamptz (same normalization rules).
                return true;
            }

            // Skip only columns that are clearly not timestamptz (calendar date or local timestamp).
            if (string.Equals(storeType, "date", StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.IsNullOrWhiteSpace(storeType)
                && storeType.Contains("timestamp", StringComparison.OrdinalIgnoreCase)
                && storeType.Contains("without time zone", StringComparison.OrdinalIgnoreCase))
                return false;

            // PostgreSQL timestamptz, Npgsql defaults, InMemory (unknown/opaque store types), etc.
            return true;
        }

        /// <summary>
        /// Invariant 1–2: Audit log is append-only. Any attempt to UPDATE existing AuditLog rows is rejected (anti-tamper).
        /// No audit record may be modified. DELETE is only allowed via the dedicated retention method DeleteAuditLogsOlderThanAsync.
        /// </summary>
        public override int SaveChanges()
        {
            NormalizeTimestamptzDateTimesBeforeSave();
            StampTenantIdsOnInsert();
            StampAuditUserEmail();
            NormalizeCategoriesBeforeSave();
            EnforceAuditLogAppendOnly();
            return base.SaveChanges();
        }

        /// <summary>
        /// Invariant 1–2: Async variant – enforces audit log append-only (no updates to existing audit rows).
        /// </summary>
        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            NormalizeTimestamptzDateTimesBeforeSave();
            StampTenantIdsOnInsert();
            await StampAuditUserEmailAsync(cancellationToken);
            NormalizeCategoriesBeforeSave();
            EnforceAuditLogAppendOnly();
            return await base.SaveChangesAsync(cancellationToken);
        }

        /// <summary>Auto-generates category keys on insert; blocks key/fiscal category mutation after creation.</summary>
        private void NormalizeCategoriesBeforeSave()
        {
            foreach (var entry in ChangeTracker.Entries<Category>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (string.IsNullOrWhiteSpace(entry.Entity.Key))
                        entry.Entity.Key = CategoryKey.FromDisplayName(entry.Entity.Name);

                    if (entry.Entity.FiscalCategory == RksvProductCategory.Unspecified)
                        entry.Entity.FiscalCategory = CategoryKey.InferFiscalCategory(entry.Entity.Name, entry.Entity.Description);
                }
                else if (entry.State == EntityState.Modified)
                {
                    if (entry.Property(c => c.Key).IsModified)
                        entry.Property(c => c.Key).CurrentValue = entry.Property(c => c.Key).OriginalValue;

                    if (entry.Property(c => c.FiscalCategory).IsModified)
                        entry.Property(c => c.FiscalCategory).CurrentValue = entry.Property(c => c.FiscalCategory).OriginalValue;
                }
            }
        }

        /// <summary>Sets <see cref="ITenantEntity.TenantId"/> on new rows from ambient tenant or owning cash register / receipt / invoice.</summary>
        private void StampTenantIdsOnInsert()
        {
            var pending = ChangeTracker.Entries<ITenantEntity>()
                .Where(e => e.State == EntityState.Added && e.Entity.TenantId == Guid.Empty)
                .ToList();
            if (pending.Count == 0)
                return;

            if (_tenantAccessor.TenantId is Guid ambient && ambient != Guid.Empty)
            {
                foreach (var entry in pending)
                    entry.Entity.TenantId = ambient;
            }

            pending = pending.Where(e => e.Entity.TenantId == Guid.Empty).ToList();
            if (pending.Count == 0)
                return;

            var cashRegisterIds = pending
                .Select(e => TryGetCashRegisterId(e.Entity))
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Distinct()
                .ToList();

            if (cashRegisterIds.Count > 0)
            {
                var tenantByRegister = CashRegisters.AsNoTracking()
                    .Where(cr => cashRegisterIds.Contains(cr.Id))
                    .Select(cr => new { cr.Id, cr.TenantId })
                    .ToDictionary(x => x.Id, x => x.TenantId);

                foreach (var entry in pending)
                {
                    if (entry.Entity.TenantId != Guid.Empty)
                        continue;
                    var registerId = TryGetCashRegisterId(entry.Entity);
                    if (registerId.HasValue && tenantByRegister.TryGetValue(registerId.Value, out var tenantId))
                        entry.Entity.TenantId = tenantId;
                }
            }

            pending = pending.Where(e => e.Entity.TenantId == Guid.Empty).ToList();
            if (pending.Count == 0)
                return;

            var tenantByReceipt = ChangeTracker.Entries<Receipt>()
                .Where(e => e.Entity.TenantId != Guid.Empty)
                .ToDictionary(e => e.Entity.ReceiptId, e => e.Entity.TenantId);

            var receiptIds = pending
                .Select(e => TryGetReceiptId(e.Entity))
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Where(id => !tenantByReceipt.ContainsKey(id))
                .Distinct()
                .ToList();

            if (receiptIds.Count > 0)
            {
                foreach (var row in Receipts.AsNoTracking()
                             .Where(r => receiptIds.Contains(r.ReceiptId))
                             .Select(r => new { r.ReceiptId, r.TenantId }))
                {
                    tenantByReceipt[row.ReceiptId] = row.TenantId;
                }
            }

            foreach (var entry in pending)
            {
                if (entry.Entity.TenantId != Guid.Empty)
                    continue;
                var receiptId = TryGetReceiptId(entry.Entity);
                if (receiptId.HasValue && tenantByReceipt.TryGetValue(receiptId.Value, out var tenantId))
                    entry.Entity.TenantId = tenantId;
            }

            pending = pending.Where(e => e.Entity.TenantId == Guid.Empty).ToList();
            var invoiceIds = pending
                .Select(e => e.Entity)
                .OfType<FinanzOnlineSubmission>()
                .Select(f => f.InvoiceId)
                .Distinct()
                .ToList();

            if (invoiceIds.Count == 0)
                return;

            var tenantByInvoice = Invoices.AsNoTracking()
                .Where(i => invoiceIds.Contains(i.Id))
                .Select(i => new { i.Id, i.TenantId })
                .ToDictionary(x => x.Id, x => x.TenantId);

            foreach (var entry in pending)
            {
                if (entry.Entity is not FinanzOnlineSubmission submission || submission.TenantId != Guid.Empty)
                    continue;
                if (tenantByInvoice.TryGetValue(submission.InvoiceId, out var tenantId))
                    submission.TenantId = tenantId;
            }
        }

        private static Guid? TryGetCashRegisterId(ITenantEntity entity) => entity switch
        {
            CashierShift cs => cs.CashRegisterId,
            OfflineTransaction ot => ot.CashRegisterId,
            OfflineOrder oo => oo.CashRegisterId,
            CardPaymentTransaction ct => ct.CashRegisterId,
            DailyClosing dc => dc.CashRegisterId,
            Monatsbeleg mb => mb.CashRegisterId,
            MonatsbelegAutoRun mar => mar.CashRegisterId,
            Jahresbeleg jb => jb.CashRegisterId,
            TseSignature ts => ts.CashRegisterId,
            SignatureChainState sc => sc.CashRegisterId,
            Receipt r => r.CashRegisterId,
            Invoice inv => inv.CashRegisterId,
            KitchenOrder ko => ko.CashRegisterId,
            _ => null
        };

        private static Guid? TryGetReceiptId(ITenantEntity entity) => entity switch
        {
            ReceiptItem item => item.ReceiptId,
            ReceiptTaxLine line => line.ReceiptId,
            _ => null
        };

        private static WorkingHoursSettings DeserializeWorkingHours(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return WorkingHoursSettings.CreateDefault();

            var parsed = JsonSerializer.Deserialize<WorkingHoursSettings>(json)
                         ?? WorkingHoursSettings.CreateDefault();
            parsed.Normalize();
            return parsed;
        }

        private static AutoTagesabschlussSettings DeserializeAutoTagesabschluss(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return AutoTagesabschlussSettings.CreateDefault();

            var parsed = JsonSerializer.Deserialize<AutoTagesabschlussSettings>(json)
                         ?? AutoTagesabschlussSettings.CreateDefault();
            parsed.Normalize();
            return parsed;
        }

        /// <summary>
        /// Copies the actor email onto new audit rows so the stored search vector can include it.
        /// Existing rows stay immutable.
        /// </summary>
        private void StampAuditUserEmail()
        {
            var pending = PendingAuditRowsMissingEmail();
            if (pending.Count == 0)
                return;

            var ids = AuditActorIds(pending);
            if (ids.Count == 0)
                return;

            var byId = TrackedUserEmails(ids);
            var missing = ids.Where(id => !byId.ContainsKey(id)).ToList();
            if (missing.Count > 0)
            {
                var emails = Users.AsNoTracking().IgnoreQueryFilters()
                    .Where(u => missing.Contains(u.Id) && u.Email != null)
                    .Select(u => new { u.Id, u.Email })
                    .ToList();
                foreach (var email in emails)
                    byId[email.Id] = email.Email!;
            }

            ApplyAuditEmails(pending, byId);
        }

        private async Task StampAuditUserEmailAsync(CancellationToken cancellationToken)
        {
            var pending = PendingAuditRowsMissingEmail();
            if (pending.Count == 0)
                return;

            var ids = AuditActorIds(pending);
            if (ids.Count == 0)
                return;

            var byId = TrackedUserEmails(ids);
            var missing = ids.Where(id => !byId.ContainsKey(id)).ToList();
            if (missing.Count > 0)
            {
                var emails = await Users.AsNoTracking().IgnoreQueryFilters()
                    .Where(u => missing.Contains(u.Id) && u.Email != null)
                    .Select(u => new { u.Id, u.Email })
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                foreach (var email in emails)
                    byId[email.Id] = email.Email!;
            }

            ApplyAuditEmails(pending, byId);
        }

        private Dictionary<string, string> TrackedUserEmails(List<string> ids)
        {
            var idSet = ids.ToHashSet(StringComparer.Ordinal);
            return ChangeTracker.Entries<ApplicationUser>()
                .Where(e => e.State != EntityState.Deleted
                    && idSet.Contains(e.Entity.Id)
                    && !string.IsNullOrWhiteSpace(e.Entity.Email))
                .ToDictionary(e => e.Entity.Id, e => e.Entity.Email!, StringComparer.Ordinal);
        }

        private List<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<AuditLog>> PendingAuditRowsMissingEmail() =>
            ChangeTracker.Entries<AuditLog>()
                .Where(e => e.State == EntityState.Added && string.IsNullOrWhiteSpace(e.Entity.UserEmail))
                .ToList();

        private static List<string> AuditActorIds(
            List<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<AuditLog>> pending) =>
            pending
                .Select(e => e.Entity.UserId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct()
                .ToList();

        private static void ApplyAuditEmails(
            List<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<AuditLog>> pending,
            Dictionary<string, string> byId)
        {
            foreach (var entry in pending)
            {
                if (!byId.TryGetValue(entry.Entity.UserId, out var email))
                    continue;
                entry.Entity.UserEmail = email.Length <= 256 ? email : email[..256];
            }
        }

        /// <summary>Invariant 1–2: Reject any UPDATE to AuditLog; records are immutable after insert.</summary>
        private void EnforceAuditLogAppendOnly()
        {
            var modifiedAuditLogs = ChangeTracker.Entries<AuditLog>()
                .Where(e => e.State == EntityState.Modified)
                .ToList();
            if (modifiedAuditLogs.Any())
            {
                throw new InvalidOperationException(
                    "Audit log is append-only. Updating existing audit records is not allowed for compliance. " +
                    $"Attempted to modify {modifiedAuditLogs.Count} audit log entry/entries.");
            }
        }
    }
}
