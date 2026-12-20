using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using KasseAPI_Final.Converters;
using KasseAPI_Final.Models;

namespace KasseAPI_Final.DTOs
{
    /// <summary>
    /// POS payment create request. Authoritative inputs: <see cref="CustomerId"/>, <see cref="Items"/>, <see cref="Payment"/>, <see cref="CashRegisterId"/> (register FK).
    /// <see cref="TotalAmount"/> is a client gross hint; the server recomputes totals from catalog pricing and rejects on mismatch (not authoritative).
    /// <see cref="Steuernummer"/> is optional; when empty or invalid, the server substitutes from company profile — do not treat the raw request field as sole fiscal authority.
    /// When <see cref="IsStorno"/> or <see cref="IsRefund"/> is set, this request performs a fiscal reversal linked by <see cref="OriginalReceiptNumber"/> (RKSV: Storno vs partial refund).
    /// </summary>
    public class CreatePaymentRequest : IValidatableObject
    {
        [Required]
        public Guid CustomerId { get; set; }

        /// <summary>Required for normal sales; may be empty when <see cref="IsStorno"/> or <see cref="IsRefund"/> is true.</summary>
        public List<PaymentItemRequest> Items { get; set; } = new();

        [Required]
        public PaymentMethodRequest Payment { get; set; } = new();

        /// <summary>
        /// Optional split tenders. When two or more rows are present, their applied amounts
        /// must equal <see cref="TotalAmount"/>. A single-method <see cref="Payment"/> remains valid.
        /// Not part of the RKSV signature or the TSE payload.
        /// </summary>
        public List<PaymentMethodRequest>? Payments { get; set; }

        [Required]
        public int TableNumber { get; set; }

        /// <summary>
        /// Normal sale: client gross hint for parity with server catalog totals.
        /// Refund via create: positive refund gross amount.
        /// Storno via create: must match original receipt gross total (parity).
        /// </summary>
        public decimal TotalAmount { get; set; }

        /// <summary>
        /// Optional VAT-ID hint. The shape is the tenant country profile
        /// (<c>vatIdPattern</c> on <c>GET /api/admin/countries</c>), enforced by
        /// <c>ITaxStrategy.ValidateVatId</c>. This property does not publish a country regex.
        /// </summary>
        public string? Steuernummer { get; set; }

        /// <summary>Required: POS cash register row (FK). Must not be empty GUID.</summary>
        [Required]
        public Guid CashRegisterId { get; set; }

        public string? Notes { get; set; }

        /// <summary>
        /// Cash tendered by the customer. Stored on the payment row with the computed change.
        /// Not part of the RKSV signature or the TSE payload.
        /// </summary>
        public decimal? CashGiven { get; set; }

        /// <summary>
        /// Optional tip in EUR collected with this sale. Not part of the RKSV signature
        /// or the TSE payload. The fiscal total stays the catalog lines.
        /// </summary>
        [Range(0, 100000)]
        public decimal? TipAmount { get; set; }

        /// <summary>Optional idempotency key for this payment attempt. When retried with the same key, the existing payment result is returned.</summary>
        [MaxLength(64)]
        public string? IdempotencyKey { get; set; }

        /// <summary>Offline order replay: pre-reserved BelegNr from <see cref="Services.Offline.ISequenceReservationService"/>.</summary>
        [MaxLength(256)]
        public string? ReservedReceiptNumber { get; set; }

        /// <summary>Optional explicit customer classification; when omitted, derived from customer id (e.g. walk-in sentinel).</summary>
        public CustomerKind? CustomerKind { get; set; }

        /// <summary>True: full receipt cancellation (Storno); mutually exclusive with <see cref="IsRefund"/>.</summary>
        public bool IsStorno { get; set; }

        /// <summary>True: partial return (Refund); mutually exclusive with <see cref="IsStorno"/>.</summary>
        public bool IsRefund { get; set; }

        /// <summary>Original sale BelegNr / receipt number; required when <see cref="IsStorno"/> or <see cref="IsRefund"/>.</summary>
        [MaxLength(256)]
        public string? OriginalReceiptNumber { get; set; }

        /// <summary>RKSV Storno reason; required when <see cref="IsStorno"/>.</summary>
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public StornoReason? StornoReason { get; set; }

        /// <summary>
        /// When true on a normal sale, a Vorbestellung row is created after the fiscal receipt.
        /// Ignored for storno/refund. Does not change TSE signing.
        /// </summary>
        public bool IsPreorder { get; set; }

        [MaxLength(2000)]
        public string? PreorderCustomerNotes { get; set; }

        /// <summary>
        /// Operational remaining amount due later (not part of this TSE total).
        /// This sale still fiscalizes <see cref="TotalAmount"/> / catalog lines.
        /// </summary>
        [Range(0, 999999)]
        public decimal PreorderRemainingAmount { get; set; }

        /// <summary>
        /// When set, this sale pays remaining balance on an existing Vorbestellung.
        /// Creates a new fiscal receipt; mutually exclusive with <see cref="IsPreorder"/>.
        /// </summary>
        public Guid? PreorderBalanceOrderId { get; set; }

        /// <summary>
        /// Optional non-fiscal prescription reference. Accepted only when the tenant vertical
        /// profile has patientRecord=true. Not part of the RKSV signature chain.
        /// </summary>
        [MaxLength(255)]
        public string? PrescriptionReference { get; set; }

        /// <summary>
        /// Optional taxi origin. Accepted only when the tenant vertical profile id is <c>taxi</c>.
        /// Not part of the RKSV signature chain.
        /// </summary>
        [MaxLength(255)]
        public string? RouteFrom { get; set; }

        /// <summary>
        /// Optional taxi destination. Accepted only when the tenant vertical profile id is <c>taxi</c>.
        /// </summary>
        [MaxLength(255)]
        public string? RouteTo { get; set; }

        /// <summary>
        /// Optional taxi distance in kilometres. Accepted only when the tenant vertical profile id is <c>taxi</c>.
        /// </summary>
        [Range(0, 999999.99)]
        public decimal? RouteKm { get; set; }

        /// <summary>
        /// Optional taxi trip start (UTC). Accepted only when the tenant vertical profile id is <c>taxi</c>.
        /// </summary>
        public DateTime? TripStartedAtUtc { get; set; }

        /// <inheritdoc />
        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (IsStorno && IsRefund)
            {
                yield return new ValidationResult(
                    "IsStorno and IsRefund cannot both be true.",
                    [nameof(IsStorno), nameof(IsRefund)]);
            }

            if (IsStorno || IsRefund)
            {
                if (string.IsNullOrWhiteSpace(OriginalReceiptNumber))
                {
                    yield return new ValidationResult(
                        "OriginalReceiptNumber is required for storno or refund.",
                        [nameof(OriginalReceiptNumber)]);
                }

                if (IsStorno && !StornoReason.HasValue)
                {
                    yield return new ValidationResult(
                        "StornoReason is required when IsStorno is true.",
                        [nameof(StornoReason)]);
                }

                if (IsStorno && StornoReason == global::KasseAPI_Final.Models.StornoReason.None)
                {
                    yield return new ValidationResult(
                        "StornoReason must be a concrete RKSV value (not None).",
                        [nameof(StornoReason)]);
                }
            }

            if (!IsStorno && !IsRefund)
            {
                if (Items == null || Items.Count == 0)
                    yield return new ValidationResult("At least one payment line item is required.", [nameof(Items)]);
                if (TotalAmount < 0.01m)
                    yield return new ValidationResult("Total amount must be greater than 0.", [nameof(TotalAmount)]);
            }
            else if (IsRefund)
            {
                if (TotalAmount < 0.01m)
                    yield return new ValidationResult("Refund amount (TotalAmount) must be greater than zero.", [nameof(TotalAmount)]);
            }
            else if (IsStorno)
            {
                if (TotalAmount < 0.01m)
                    yield return new ValidationResult("TotalAmount must be greater than zero for storno parity.", [nameof(TotalAmount)]);
            }

            if (IsPreorder && PreorderBalanceOrderId is Guid balanceId && balanceId != Guid.Empty)
            {
                yield return new ValidationResult(
                    "IsPreorder and PreorderBalanceOrderId cannot both be set.",
                    [nameof(IsPreorder), nameof(PreorderBalanceOrderId)]);
            }

            if (PreorderRemainingAmount < 0)
            {
                yield return new ValidationResult(
                    "PreorderRemainingAmount cannot be negative.",
                    [nameof(PreorderRemainingAmount)]);
            }
        }
    }

    /// <summary>
    /// Dedicated POS full-receipt storno body for <c>POST /api/pos/payment/storno</c>.
    /// Items are not required; server derives reversal lines from the original sale.
    /// </summary>
    public class CreateStornoPaymentRequest
    {
        [Required]
        public Guid CustomerId { get; set; }

        [Required]
        public PaymentMethodRequest Payment { get; set; } = new();

        [Required]
        public int TableNumber { get; set; }

        [Required]
        [Range(typeof(decimal), "0.01", "79228162514264337593543950335", ParseLimitsInInvariantCulture = true, ErrorMessage = "Total amount must be greater than 0.")]
        public decimal TotalAmount { get; set; }

        [Required]
        public Guid CashRegisterId { get; set; }

        [Required]
        [MaxLength(256)]
        public string OriginalReceiptNumber { get; set; } = string.Empty;

        [Required]
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public StornoReason StornoReason { get; set; }

        [MaxLength(64)]
        public string? IdempotencyKey { get; set; }

        public string? Notes { get; set; }

        public CreatePaymentRequest ToCreatePaymentRequest() => new()
        {
            CustomerId = CustomerId,
            Items = [],
            Payment = Payment,
            TableNumber = TableNumber,
            TotalAmount = TotalAmount,
            CashRegisterId = CashRegisterId,
            OriginalReceiptNumber = OriginalReceiptNumber,
            StornoReason = StornoReason,
            IdempotencyKey = IdempotencyKey,
            Notes = Notes,
            IsStorno = true,
            IsRefund = false,
        };
    }

    /// <summary>
    /// Phase 2 deprecated: Satır bazlı extra/modifier. Yeni akış: add-on = ayrı PaymentItem (productId). Legacy compat için hâlâ kabul edilir.
    /// </summary>
    public class PaymentItemModifierRequest
    {
        [Required]
        public Guid ModifierId { get; set; }

        /// <summary>Miktar (varsayılan 1).</summary>
        [Range(1, int.MaxValue)]
        public int Quantity { get; set; } = 1;

        /// <summary>Opsiyonel: FE gönderirse DB fiyatı ile karşılaştırılır; uyuşmazsa 400. Hesaplama her zaman DB fiyatı ile yapılır. 2 dp.</summary>
        [Range(0, double.MaxValue, ErrorMessage = "PriceDelta must be >= 0 when provided")]
        public decimal? PriceDelta { get; set; }

        /// <summary>Opsiyonel modifier grup ID (katalog ilişkisi doğrulaması için).</summary>
        public Guid? GroupId { get; set; }
    }

    /// <summary>
    /// Ödeme kalemi request'i. Primary: productId, quantity, taxType (one line per product). Legacy: ModifierIds/Modifiers for old carts only.
    /// </summary>
    public class PaymentItemRequest
    {
        [Required]
        public Guid ProductId { get; set; }

        [Required]
        [Range(1, int.MaxValue, ErrorMessage = "Quantity must be greater than 0")]
        public int Quantity { get; set; }

        /// <summary>Vergi tipi. standard, reduced, special, zerorate.</summary>
        [Required]
        [JsonConverter(typeof(TaxTypeJsonConverter))]
        public TaxType TaxType { get; set; } = TaxType.Standard;

        /// <summary>Phase 2 legacy: Add-ons should be separate PaymentItem lines. Kept for read/write compatibility with old clients.</summary>
        [Obsolete("Add-ons as separate items (productId). Kept for backward compat.", false)]
        public List<Guid> ModifierIds { get; set; } = new();

        /// <summary>Phase 2 legacy: Add-ons as separate items. Kept for backward compat.</summary>
        [Obsolete("Add-ons as separate items. Kept for backward compat.", false)]
        public List<PaymentItemModifierRequest>? Modifiers { get; set; }

        /// <summary>
        /// Optional IMEI for a single IMEI-tracked unit. Not part of the RKSV payload.
        /// Required when the catalog product has <c>imeiTracked=true</c> and quantity is 1.
        /// </summary>
        [MaxLength(20)]
        public string? Imei { get; set; }

        /// <summary>
        /// Optional IMEI list when an IMEI-tracked line has quantity &gt; 1.
        /// Count must match <see cref="Quantity"/>. Not part of the RKSV payload.
        /// </summary>
        public List<string>? Imeis { get; set; }

        /// <summary>
        /// Optional catalog variant. Metadata only: not stored on payment_details
        /// and not part of the RKSV receipt, TSE payload, or DEP export.
        /// </summary>
        public Guid? VariantId { get; set; }
    }

    /// <summary>
    /// Ödeme yöntemi request'i
    /// </summary>
    public class PaymentMethodRequest
    {
        [Required]
        public string Method { get; set; } = "cash"; // cash, card, voucher

        /// <summary>
        /// Client hint only. Signing is decided by <c>TseOptions.RequiresFiscalSignature</c>
        /// (<c>Tse:TseMode</c> not Off). A POS client cannot skip TSE by sending false.
        /// </summary>
        [Required]
        public bool TseRequired { get; set; } = true;

        public decimal? Amount { get; set; }

        /// <summary>
        /// Cash handed over for this tender. Used by split cash rows; single cash sales still use
        /// <see cref="CreatePaymentRequest.CashGiven"/>. Not part of the RKSV/TSE payload.
        /// </summary>
        public decimal? Tendered { get; set; }

        /// <summary>Plaintext voucher code for single-voucher payment (never stored on <see cref="PaymentDetails"/>).</summary>
        [MaxLength(128)]
        public string? VoucherCode { get; set; }

        /// <summary>Optional multi-voucher split; amounts must sum to the fiscal sale total when method is voucher.</summary>
        public List<VoucherRedemptionRequestItem>? VoucherRedemptions { get; set; }

        /// <summary>Confirmed card payment intent id when method is card (Stripe-ready two-step flow).</summary>
        public Guid? CardPaymentIntentId { get; set; }

        /// <summary>POS <c>gateway_payment_intents</c> row id to link after fiscal commit.</summary>
        public Guid? OnlinePaymentId { get; set; }

        /// <summary>Provider-agnostic alias for the gateway intent id.</summary>
        public Guid? GatewayIntentId { get; set; }
    }

    /// <summary>
    /// Ödeme sonucu
    /// </summary>
    public class PaymentResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public PaymentDetails? Payment { get; set; }
        public Guid? PaymentId { get; set; }
        public string? TseSignature { get; set; }
        /// <summary>RKSV belegdaten veya NON_FISCAL_DEMO formatında QR payload.</summary>
        public string? QrPayload { get; set; }
        /// <summary>true: tseRequired=false veya demo/soft TSE ile imzalandı.</summary>
        public bool IsDemoFiscal { get; set; }
        /// <summary>TSE provider: "Hardware", "Software", "Demo".</summary>
        public string? TseProvider { get; set; }
        public List<string> Errors { get; set; } = new();

        /// <summary>
        /// Non-sensitive diagnostic code when Success is false (e.g. DEMO_BY_FLAG, DEMO_BY_ROLE). For ops/debug only.
        /// </summary>
        public string? DiagnosticCode { get; set; }

        /// <summary>Profile capability that rejected an optional field (<c>PROFILE_FEATURE_DISABLED</c>).</summary>
        public string? ProfileFeature { get; set; }

        /// <summary>When true (default), invoice was persisted for this payment. When false, payment succeeded but invoice sync failed — operator attention required.</summary>
        public bool InvoicePersisted { get; set; } = true;

        /// <summary>True when the same idempotency key returned an existing committed payment (no new fiscal write).</summary>
        public bool IdempotentReplay { get; set; }

        /// <summary>True if failure is deterministic (e.g. invalid register, missing customer). Replays should not retry.</summary>
        public bool IsDeterministicFailure { get; set; }

        /// <summary>
        /// True when payment was accepted as a server-side offline intent (NonFiscalPending); fiscal receipt is produced later via replay.
        /// </summary>
        public bool NonFiscalOfflineQueued { get; set; }

        /// <summary>Offline intent id when <see cref="NonFiscalOfflineQueued"/> is true.</summary>
        public Guid? OfflineTransactionId { get; set; }

        /// <summary>High-risk reversal requires manager approval before execution.</summary>
        public bool RequiresApproval { get; set; }

        public Guid? ApprovalRequestId { get; set; }

        public DateTime? ApprovalTokenExpiresAtUtc { get; set; }

        public bool ApprovalNotificationSent { get; set; }

        public LimitErrorDto? LimitError { get; set; }

        /// <summary>True when the payment was stored while NTP clock drift was outside tolerance (typically offline replay only).</summary>
        public bool TimeSyncWarning { get; set; }

        /// <summary>
        /// Plaintext ticket codes returned once for print. Not stored and not part of the RKSV payload.
        /// </summary>
        public IReadOnlyList<KasseAPI_Final.Services.Tickets.IssuedTicketDto> IssuedTickets { get; set; } =
            Array.Empty<KasseAPI_Final.Services.Tickets.IssuedTicketDto>();
    }

    /// <summary>
    /// Ödeme istatistikleri
    /// </summary>
    public class PaymentStatistics
    {
        public int TotalPayments { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal AverageAmount { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public Dictionary<string, int> PaymentsByMethod { get; set; } = new();
        public Dictionary<string, decimal> AmountByMethod { get; set; } = new();
        public Dictionary<string, int> PaymentsByTaxType { get; set; } = new();

        // TSE ve FinanzOnline istatistikleri
        public int TseSignedPayments { get; set; }
        public decimal TseSignedAmount { get; set; }
        public int FinanzOnlineSentPayments { get; set; }
        public decimal FinanzOnlineSentAmount { get; set; }
    }
}
