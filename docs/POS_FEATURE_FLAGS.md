# POS feature flags

POS UI visibility flags. Super Admin turns them on or off globally or per tenant. They do not change payment, TSE, or RKSV signing.

**Related:** [`FEATURE_FLAGS.md`](FEATURE_FLAGS.md) (full catalog, Admin API, FA `/admin/feature-flags`) · [`POS_PIN_OVERRIDE.md`](POS_PIN_OVERRIDE.md) · [`TENANT_UI_CONFIG.md`](TENANT_UI_CONFIG.md) (Storno / Gutschein / cart side, separate from these flags)

**Last updated:** 2026-12-23

---

## 1. Flag list and defaults

POS may read only `PosFeatureFlagAllowlist` (`backend/Services/FeatureFlags/PosFeatureFlagAllowlist.cs`).

| Flag | POS effect | Default |
|------|------------|---------|
| `EnableGastroExtraButtons` | Cash-register **Gastro Extra** button. Visibility only; the button does not call a new API | Off |
| `EnableQuickQuantity` | Long-press quantity selector | On |
| `EnableSplitPayment` | Split payment in `PaymentModal`. Visibility only | On |
| `EnableBarcodeScan` | Barcode scanner in product search and cash-register scan. Retail scan still also needs vertical `barcodeScan` | On |
| `EnableTableOps` | Table merge, move, and split | On |
| `EnablePinOverride` | PIN override UI and **PIN aktiv** indicator. Backend PIN policy is unchanged | On |

Existing cashier features stay visible because the five established flags default to `true` in `FeatureFlagsOptions`. `EnableGastroExtraButtons` stays off until a tenant enables it.

Resolution for these experimental names: tenant override, then global override, then appsettings `FeatureFlags`. Country profile is not consulted.

---

## 2. Allowlist and POS read path

`GET /api/pos/feature-flags` (`product.view`) returns only the allowlist for the JWT tenant. Fiscal, e-invoicing, and payment-path flags (`EnableNewPaymentFlow`) stay omitted. Missing ambient tenant → HTTP 404. Query and body cannot select another tenant.

POS loads the payload after login (`FeatureFlagProvider` / `useFeatureFlag` in `frontend/contexts/FeatureFlagContext.tsx`). Unknown or unloaded flags are `false`.

Super Admin writes overrides at FA `/admin/feature-flags` or `PUT /api/admin/feature-flags` (`system.critical`). Overrides persist in `tenant_settings` under `FeatureFlags:{Name}`. `tenant_id` null is the global row.

---

## 3. How to add a new POS flag

1. Add a constant on `FeatureFlagNames` and include it in `Experimental` and `All`.
2. Add a matching property on `FeatureFlagsOptions`. Use default `true` only when the cashier UI already ships that control and must stay visible.
3. Add the name to `PosFeatureFlagAllowlist.Names` if POS should read it. Keep fiscal, e-invoicing, and payment-path flags off this list.
4. Resolve the flag in `FeatureFlagService` the same way as the other experimental names.
5. Add appsettings keys under `FeatureFlags` in the example / template files.
6. Gate the POS UI with `useFeatureFlag('EnableYourFlag')`. Export a `POS_FEATURE_FLAG_*` constant next to the others in `FeatureFlagContext.tsx`.
7. Add FA copy under `featureFlags.descriptions` in `frontend-admin/src/i18n/locales/{de,en,tr}/featureFlags.json` and a `flagDescription.ts` case.
8. Cover the allowlist in `PosFeatureFlagsControllerTests` and `FeatureFlagServiceTests`. Run the localization validators after the new i18n keys.

Do not use a POS visibility flag to skip `[PosPinOverride]`, payment checks, or fiscal signing.

---

## 4. Tests

```bash
dotnet test backend/KasseAPI_Final.sln --filter "FullyQualifiedName~PosFeatureFlags"
dotnet test backend/KasseAPI_Final.sln --filter "FullyQualifiedName~FeatureFlag"
cd frontend-admin && npx vitest run src/features/feature-flags/__tests__/FeatureFlagsScreen.test.tsx
```
