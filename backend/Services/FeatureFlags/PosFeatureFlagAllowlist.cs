namespace KasseAPI_Final.Services.FeatureFlags;

/// <summary>
/// Feature flags the POS may read. Fiscal, e-invoicing, and payment-path flags stay off this list.
/// </summary>
public static class PosFeatureFlagAllowlist
{
    public static readonly IReadOnlyList<string> Names =
    [
        FeatureFlagNames.EnableGastroExtraButtons,
        FeatureFlagNames.EnableQuickQuantity,
        FeatureFlagNames.EnableSplitPayment,
        FeatureFlagNames.EnableBarcodeScan,
        FeatureFlagNames.EnableTableOps,
        FeatureFlagNames.EnablePinOverride,
    ];
}
