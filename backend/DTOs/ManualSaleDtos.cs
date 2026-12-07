using System.ComponentModel.DataAnnotations;

namespace KasseAPI_Final.DTOs;

public sealed class ManualSaleItemRequest
{
    [Required]
    public Guid ProductId { get; set; }

    [Range(1, 999)]
    public int Quantity { get; set; }
}

/// <summary>
/// Re-entry of a paper receipt issued while the POS could not be used.
/// Fiscal <c>CreatedAt</c> stays the recovery time. <see cref="SaleDate"/> is the paper day.
/// </summary>
public sealed class CreateManualSaleRequest
{
    [Required]
    [MinLength(1)]
    public List<ManualSaleItemRequest> Items { get; set; } = new();

    [Required]
    [MaxLength(16)]
    public string PaymentMethod { get; set; } = "cash";

    [Required]
    [MaxLength(64)]
    public string ManualReceiptNumber { get; set; } = string.Empty;

    [Required]
    public DateTime SaleDate { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    [Required]
    public Guid CashRegisterId { get; set; }
}

public sealed class ManualSaleResponse
{
    public bool Created { get; set; }
    public Guid PaymentId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public string ManualReceiptNumber { get; set; } = string.Empty;
    public DateTime SaleDate { get; set; }
    public bool Signed { get; set; }
}
