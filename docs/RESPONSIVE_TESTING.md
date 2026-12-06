# POS responsive testing

Manual and automated checks for the cash-register layout after the Phase 1–2 responsive fixes.

**Last updated:** 2026-12-06

## Automated coverage

| Check | Where |
|-------|--------|
| Breakpoints (`isPosSplitLayout`, cart width, table pane height) | `frontend/__tests__/breakpoints.test.ts` |
| Table strip range + scroll cue math | `frontend/__tests__/tableStripRange.test.ts` |
| Payment keyboard behavior helper | `frontend/__tests__/paymentKeyboard.test.ts` |
| Tip / FavoritesBar touch-target guards | `frontend/__tests__/tipSelection.test.tsx`, `frontend/__tests__/FavoritesBar.swipeable.test.ts` |
| Live layout (phone / landscape / tablet / 50 tables) | `frontend/tests/e2e/pos-responsive-layout.spec.ts` |

Run unit tests:

```bash
cd frontend && npm run test && npm run typecheck
```

Run the layout E2E suite (Development API + Fake TSE; see [`E2E_GUIDE.md`](E2E_GUIDE.md)):

```bash
cd frontend && npx playwright test tests/e2e/pos-responsive-layout.spec.ts
```

These layout cases live under the **POS** Expo app (`frontend/`), not `frontend-admin`.

## Breakpoint expectations

| Viewport | Expected layout |
|----------|-----------------|
| 360×740 phone portrait | `pos-stack-layout` |
| 844×390 phone landscape | `pos-stack-layout` (`height < 600`) |
| 768×1024 tablet | `pos-split-layout` or `pos-split-layout-cart-right` |
| ≥1024 desktop | split; cart width 380 |

## iOS keyboard — PaymentModal (manual)

No iOS Simulator was available in the CI/agent environment for this change. Use a Mac + Simulator (or a physical iPhone) as follows:

1. Start the Development API and Expo web or the iOS client (`npm run dev:backend`, then POS against that API).
2. Sign in as a cashier on slug `dev`.
3. Open **Kassa**, add a product, tap **Zahlen**.
4. Choose **Bar** so the cash amount field appears.
5. Tap **Erhaltener Betrag** (cash received) so the soft keyboard opens.
6. Confirm:
   - The cash field and the **Zahlen** footer stay above the keyboard.
   - Scrolling the payment sheet still reaches tip / payment method controls.
7. Dismiss the keyboard and close the modal without leaving a half-paid cart.

Expected implementation: `KeyboardAvoidingView` with iOS `behavior="padding"` (`frontend/utils/paymentKeyboard.ts`, `PaymentModal.tsx`).

## Touch targets

Cashier FavoritesBar cards and tenant **Beliebte Produkte** chips must keep `minHeight: 44`. Tip percent / none buttons and quick-cash presets use the same floor.
