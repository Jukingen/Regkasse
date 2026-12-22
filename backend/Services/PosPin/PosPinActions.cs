namespace KasseAPI_Final.Services.PosPin;

/// <summary>Canonical POS PIN override action keys stored in <c>tenant_settings</c>.</summary>
public static class PosPinActions
{
    public const string Nullbeleg = "nullbeleg";
    public const string Startbeleg = "startbeleg";
    public const string Tagesbeleg = "tagesbeleg";
    public const string Monatsbeleg = "monatsbeleg";
    public const string Jahresbeleg = "jahresbeleg";
    public const string SpecialReceiptsView = "specialReceiptsView";
    public const string CashDrawerOpen = "cashDrawerOpen";
    public const string CashDrawerClose = "cashDrawerClose";
    public const string Storno = "storno";
    public const string Refund = "refund";
    public const string DiscountAboveLimit = "discountAboveLimit";

    public static readonly IReadOnlyList<string> All =
    [
        Nullbeleg,
        Startbeleg,
        Tagesbeleg,
        Monatsbeleg,
        Jahresbeleg,
        SpecialReceiptsView,
        CashDrawerOpen,
        CashDrawerClose,
        Storno,
        Refund,
        DiscountAboveLimit,
    ];

    public static bool IsKnown(string? action) =>
        !string.IsNullOrWhiteSpace(action)
        && All.Contains(action.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string Normalize(string action) =>
        All.First(a => string.Equals(a, action.Trim(), StringComparison.OrdinalIgnoreCase));
}
