namespace KasseAPI_Final.DTOs;

public sealed class CreateSammelbelegRequest
{
    public Guid EpisodeId { get; set; }
    public Guid CashRegisterId { get; set; }
}

public sealed class CreateSammelbelegResponse
{
    public bool Created { get; set; }
    public Guid EpisodeId { get; set; }
    public Guid CashRegisterId { get; set; }
    public Guid? PaymentId { get; set; }
    public string? ReceiptNumber { get; set; }
    public decimal GrossTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public int OutageReceiptCount { get; set; }
}

public sealed class SammelbelegPreviewDto
{
    public Guid EpisodeId { get; set; }
    public Guid CashRegisterId { get; set; }
    public DateTimeOffset? BeginnUtc { get; set; }
    public bool IsActiveOutage { get; set; }
    public int OutageReceiptCount { get; set; }
    public decimal GrossTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public Guid? SammelbelegPaymentId { get; set; }
    public string? SammelbelegReceiptNumber { get; set; }
    public bool CanCreate { get; set; }
}
