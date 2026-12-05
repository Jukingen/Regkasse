# Tenant UI config

Per-tenant cashier UI for Storno, Gutschein, the cart column, category order, the table list, pinned favorites, and tips. The values live on the existing vertical-profile overlay. They are cashier gates, not fiscal flags, not a new database table, and not the platform feature-flag catalog in [`FEATURE_FLAGS.md`](FEATURE_FLAGS.md).

Profile catalog and merge rules: [`VERTICAL_PROFILES.md`](VERTICAL_PROFILES.md).

**Last updated:** 2026-12-05. Category order, table count, table names, pinned favorites, hidden categories, quick cash amounts, and tip options are part of the same overlay.

## What it is

| Setting | JSON | Default | Effect |
|---------|------|---------|--------|
| Storno | `posFeatures.storno` | enabled | Hides **Storno / Rückerstattung** on the POS payment modal and rejects the matching POS calls. |
| Gutschein | `posFeatures.voucher` | enabled | Hides the voucher entry on the POS payment modal and rejects voucher validation and redemption. |
| Warenkorb | `posChrome.cartPosition` | `left` | `left` or `right`. On a wide POS layout the cart column moves to that side. |
| Hidden categories | `posChrome.hiddenCategories` | `[]` | Category ids omitted from the POS category list. |
| Quick cash | `posChrome.quickCashButtons` | `[10, 20, 50]` | Euro amounts on the cash tender buttons. Positive amounts, at most two decimal places. |
| Category order | `posChrome.categoryOrder` | `[]` | Optional category keys or names. Listed categories come first. The rest keep SortOrder, then name. The product list uses the same order when every category is shown. |
| Table count | `posChrome.tableCount` | `10` | Whole number from 1 to 50. The POS table row and the F7 cycle use this count. |
| Table names | `posChrome.tableNames` | `[]` | Optional labels in table order. A missing or blank slot stays **Tisch N**. |
| Favorites | `posChrome.favoriteProductIds` | `[]` | Up to 5 product ids pinned at the top of the POS product list. Ids that are not in the catalog are skipped. |
| Trinkgeld | `posFeatures.tips` | `false` | Shows tip percentages and a custom amount on the POS payment modal. Absent means off. |
| Tip percentages | `posChrome.tipOptions` | `[5, 10, 15]` | Percent buttons. Greater than 0 and at most 100, at most two decimal places. |

A missing key, or any value that is not JSON `false`, leaves Storno and Gutschein enabled. The cart is on the right only when `cartPosition` is exactly `right`.

These switches do not change RKSV, the signature chain, or Admin payment screens (`/api/admin/payments` is not gated).

## How to configure it

FA route: `/settings/pos-layout` (German title **Kassenlayout**). Settings hub → Kassenlayout.

1. Open the page. The form loads the ambient tenant.
2. Set **Storno**, **Gutschein**, and **Warenkorb** (**Links** or **Rechts**). The **Vorschau** updates before save. On a phone the preview stacks the areas.
3. Click **Speichern**. The toast is **Kassenlayout gespeichert.**
4. Reload the page. The saved values stay.

A user with read permission and without write permission sees the form locked and the German note that they can view the layout but cannot change it.

POS picks the values up on the next `GET /api/pos/vertical-profile` (login and profile refresh). The shared POS host does not change.

## How it works

Storage is one row per tenant in `tenant_vertical_overrides.overrides_json`. `PUT` writes the cashier flags and the `posChrome` keys below and keeps the rest of the overlay (other `posFeatures`, field lists, `posLayout`):

```json
{
  "posFeatures": {
    "storno": false,
    "voucher": true,
    "tips": false
  },
  "posChrome": {
    "cartPosition": "right",
    "hiddenCategories": ["category-id"],
    "quickCashButtons": [10, 20, 50],
    "categoryOrder": ["food", "drinks"],
    "tableCount": 12,
    "tableNames": ["Terrasse", "Bar"],
    "favoriteProductIds": ["product-id"],
    "tipOptions": [5, 10, 15]
  }
}
```

`VerticalProfileService` deep-merges that object onto the tenant's vertical profile. Objects merge. Arrays and scalars replace the base value.

| Call | Who | Result |
|------|-----|--------|
| `GET /api/admin/pos-ui` | ambient tenant, `settings.view` | `{ "storno": true, "voucher": true, "cartPosition": "left", "hiddenCategories": [], "quickCashButtons": [10, 20, 50], "categoryOrder": [], "tableCount": 10, "tableNames": [], "favoriteProductIds": [], "tips": false, "tipOptions": [5, 10, 15] }` |
| `PUT /api/admin/pos-ui` | ambient tenant, `pos.ui.manage` | Same shape. Body fields: `storno`, `voucher`, `cartPosition`, `hiddenCategories`, `quickCashButtons`, `categoryOrder`, `tableCount`, `tableNames`, `favoriteProductIds`, `tips`, `tipOptions`. |
| `GET /api/pos/vertical-profile` | POS JWT tenant | Effective profile, including `posFeatures` and `posChrome`. |

A blank name slot stays aligned, so `Terrasse,,Fenster` names table 1 and table 3. More names than `tableCount`, a name longer than 40 characters, a count outside 1–50, more than 5 favorite ids, a favorite id longer than 80 characters, or a category-order entry longer than 100 characters returns HTTP 400 `INVALID_VERTICAL_PROFILE_OVERRIDES`. `PUT` with `cartPosition` other than `left` or `right` returns the same code. A missing ambient tenant returns HTTP 404 `TENANT_NOT_FOUND`. A successful write audits `TENANT_VERTICAL_PROFILE_CHANGED` with the old and new override JSON.

POS reads the profile in `VerticalProfileContext` (`frontend/contexts/VerticalProfileContext.tsx`) through `apiClient.get('/pos/vertical-profile')`. The payment modal shows **Storno / Rückerstattung** only when the cashier also has `payment.cancel` and `refund.create`, and `posFeatures.storno` is not `false`. The voucher block is shown only after a payment method is selected, and only when `posFeatures.voucher` is not `false`. **Trinkgeld** is shown only when `posFeatures.tips` is `true`. The selected amount is sent as `tipAmount` and appended to the payment note. It is not a catalog line and does not change the signed receipt total.

On a POS width of 768 or more, and when the layout is not `taxi`, the split row is `row` (cart first, left) or `row-reverse` (cart on the right). Narrow widths stack. The taxi layout is not flipped.

When the flag is `false`, the server returns HTTP 400 `FEATURE_DISABLED` and does not call the fiscal service:

| POS call | Flag |
|----------|------|
| `POST /api/pos/payment` with storno or refund | `storno` |
| `POST /api/pos/payment/{id}/cancel` | `storno` |
| `POST /api/pos/payment/{id}/refund` | `storno` |
| `POST /api/pos/storno` | `storno` (`StornoResponse.DiagnosticCode`) |
| `PUT /api/pos/orders/{id}/preorder-status` when the new status is cancelled through storno | `storno` |
| `POST /api/pos/payment` that redeems a voucher | `voucher` |
| `POST /api/pos/vouchers/validate` | `voucher` |

The JSON body on the payment and voucher routes is `{ "code": "FEATURE_DISABLED", "feature": "storno", "message": "storno is disabled for this tenant." }`. The storno route uses `StornoResponse` with `DiagnosticCode` `FEATURE_DISABLED`.

## Permissions

| Permission | Use |
|------------|-----|
| `settings.view` | FA route guard and sidebar for `/settings/pos-layout`. `GET /api/admin/pos-ui`. |
| `pos.ui.manage` | `PUT /api/admin/pos-ui`. The save button stays disabled without it. |

`Manager` (Mandanten-Admin) has both. `SuperAdmin` has both through the full catalog. `Cashier` does not have `pos.ui.manage` and cannot save the page. Cashiers still see the POS result of the saved flags.
