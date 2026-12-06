using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KasseAPI_Final.Models
{
    [Table("receipts")]
    public class Receipt : ITenantEntity
    {
        [Key]
        [Column("receipt_id")]
        public Guid ReceiptId { get; set; } = Guid.NewGuid();

        [Required]
        [Column("tenant_id")]
        public Guid TenantId { get; set; }

        [ForeignKey(nameof(TenantId))]
        public virtual Tenant? Tenant { get; set; }

        [Required]
        [Column("payment_id")]
        public Guid PaymentId { get; set; }

        [Required]
        [Column("receipt_number", TypeName = "text")]
        public string ReceiptNumber { get; set; } = string.Empty;

        [Required]
        [Column("issued_at")]
        public DateTime IssuedAt { get; set; } = DateTime.UtcNow;

        [Column("cashier_id")]
        [StringLength(50)]
        public string? CashierId { get; set; }

        [Required]
        [Column("cash_register_id")]
        public Guid CashRegisterId { get; set; }

        [Required]
        [Column("sub_total", TypeName = "decimal(10, 2)")]
        public decimal SubTotal { get; set; }

        [Required]
        [Column("tax_total", TypeName = "decimal(10, 2)")]
        public decimal TaxTotal { get; set; }

        [Required]
        [Column("grand_total", TypeName = "decimal(10, 2)")]
        public decimal GrandTotal { get; set; }

        /// <summary>Unsigned fiscal receipt issued while the signature device was down.</summary>
        [Column("is_outage_receipt")]
        public bool IsOutageReceipt { get; set; }

        [Column("qr_code_payload")]
        public string? QrCodePayload { get; set; }

        [Column("signature_value", TypeName = "text")]
        public string? SignatureValue { get; set; }

        [Column("prev_signature_value", TypeName = "text")]
        public string? PrevSignatureValue { get; set; }

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>ISO 3166-1 alpha-2 operating country frozen at issue time. Null on legacy rows.</summary>
        [MaxLength(2)]
        [Column("country_code_at_issue")]
        public string? CountryCodeAtIssue { get; set; }

        /// <summary>VAT regime frozen at issue time. Null on legacy rows.</summary>
        [Column("vat_regime_at_issue")]
        public VatRegime? VatRegimeAtIssue { get; set; }

        // RKSV verification normalization (Phase 1) - nullable
        [MaxLength(50)]
        [Column("signature_format")]
        public string? SignatureFormat { get; set; }

        [Column("jws_header", TypeName = "text")]
        public string? JwsHeader { get; set; }

        [Column("jws_payload", TypeName = "text")]
        public string? JwsPayload { get; set; }

        [Column("jws_signature", TypeName = "text")]
        public string? JwsSignature { get; set; }

        [MaxLength(50)]
        [Column("provider")]
        public string? Provider { get; set; }

        [MaxLength(100)]
        [Column("correlation_id")]
        public string? CorrelationId { get; set; }

        // Navigation Properties
        [ForeignKey("PaymentId")]
        public virtual PaymentDetails? Payment { get; set; }

        public virtual ICollection<ReceiptItem> Items { get; set; } = new List<ReceiptItem>();
        public virtual ICollection<ReceiptTaxLine> TaxLines { get; set; } = new List<ReceiptTaxLine>();
    }
}
