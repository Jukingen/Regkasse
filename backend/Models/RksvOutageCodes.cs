namespace KasseAPI_Final.Models;

/// <summary>RKSV SE-outage receipt (Phase 1). Not a Nullbeleg and not a FON submission.</summary>
public static class RksvOutageCodes
{
    public const string OutageReceipt = "OUTAGE_RECEIPT";
    public const string VoucherBlocked = "OUTAGE_VOUCHER_BLOCKED";
    public const string MethodUnsupported = "OUTAGE_METHOD_UNSUPPORTED";
    public const string ReversalBlocked = "OUTAGE_REVERSAL_BLOCKED";

    /// <summary>Exact notice printed on an unsigned fiscal receipt while the signature device is down.</summary>
    public const string ReceiptNoticeDe = "Sicherheitseinrichtung ausgefallen";
}
