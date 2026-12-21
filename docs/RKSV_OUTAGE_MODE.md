# RKSV outage mode

> **Legal notice:** This document describes how this codebase stores receipts when the signature device or the POS is unavailable. It is not legal advice and does not certify RKSV or FinanzOnline compliance. Primary sources are listed at the end. If they conflict with this page, they win.

Three receipt paths cover an Austrian cash-register outage. They do not replace the FinanzOnline Ausfall / Wiederinbetriebnahme notification. That SOAP path is [`AUSFALL_BENACHRICHTIGUNG_PLAN.md`](AUSFALL_BENACHRICHTIGUNG_PLAN.md).

Handbook summary: [`RKSV_CASH_REGISTER_OPERATIONS.md`](RKSV_CASH_REGISTER_OPERATIONS.md) §14.

---

## When to use each phase

| Phase | Situation | What the cashier does | What the system stores |
|-------|-----------|----------------------|------------------------|
| 1. Outage receipt | POS works. The signature device (TSE / Sicherheitseinrichtung) does not. | Continues cash or card sales on the POS. | One unsigned receipt per sale, notice **Sicherheitseinrichtung ausgefallen**. |
| 2. Sammelbeleg | The signature device is back. The Ausfall episode is closed with Wiederinbetriebnahme. | No extra sale. Recovery signs the collective receipt. | One signed Sammelbeleg for the gross and VAT of that episode's unsigned outage receipts. |
| 3. Nacherfassung | The POS itself cannot be used. Paper receipts were issued by hand. | After the POS is back, opens **Manuelle Erfassung** and re-enters each paper receipt. | One signed sale per paper receipt. The fiscal time is the re-entry time. The paper number and the original sale date are stored beside it. |

Phase 3 is for a total POS failure. It is not a second Sammelbeleg, and it is not used while an Ausfall is still active.

---

## Phase 1 — Outage receipts

### Behavior

While an Ausfall is active for the register (or unscoped for the signature unit), a cash or card sale is stored with `OutageFlag` and the receipt is marked `IsOutageReceipt`. The signature value and the previous-signature link stay empty, so the signature chain does not advance. The receipt notice is the constant `RksvOutageCodes.ReceiptNoticeDe`: **Sicherheitseinrichtung ausgefallen**. The payment result diagnostic code is `OUTAGE_RECEIPT`.

DEP export queries skip rows with `OutageFlag`. Those receipts stay out of the Datenerfassungsprotokoll.

Voucher redemption, storno, refund, and other methods that are not cash or card stop with `OUTAGE_VOUCHER_BLOCKED`, `OUTAGE_REVERSAL_BLOCKED`, or `OUTAGE_METHOD_UNSUPPORTED`.

### POS

The cash-register screen shows the banner **Ausfall aktiv: Beleg ohne TSE-Signatur** (`checkout:posFlow.payment.outageBanner`) while `GET /api/pos/cash-register/{id}/outage-status` reports an active outage.

### FA

The receipt payload exposes `isOutageReceipt` and `outageNotice`. FinanzOnline episode handling stays on the Ausfall screens (`/admin/tse/ausfall`), which is the notification workflow, not this receipt path.

---

## Phase 2 — Sammelbeleg

### Behavior

Wiederinbetriebnahme signs one Sammelbeleg before the receipt outage is cleared. `RksvSammelbelegService` sums the gross and VAT of the episode's uncovered outage receipts and signs that total through the normal TSE signature path. The chain advances by one receipt.

The outage sales stay unsigned. Each covered row records `CoveredBySammelbelegPaymentId`. The Sammelbeleg itself has `RksvSpecialReceiptKind = Sammelbeleg` and is not an outage receipt. It is included in DEP export when special receipts are included. The unsigned outage rows stay excluded.

One Sammelbeleg is created per episode and cash register. A later call for the same pair returns the existing receipt. An episode with no uncovered outage receipts does not create a zero receipt.

If signing fails, the recovery returns `SAMMELBELEG_FAILED` and the receipt outage stays active.

### API

| Call | Permission |
|------|------------|
| `GET /api/rksv/special-receipts/sammelbeleg?cashRegisterId=` | `finanzonline.manage` |
| `POST /api/rksv/special-receipts/sammelbeleg` | `finanzonline.manage` |

Automatic creation runs from Wiederinbetriebnahme. The POST is the same signer for a register that still has uncovered outage receipts.

### FA

`/rksv/sonderbelege` includes the Sammelbeleg section for the selected cash register (`SammelbelegSection`). It lists the episode, gross, receipt count, and the signed receipt number.

### POS

The cashier does not build the Sammelbeleg. After recovery the outage banner clears only when the Sammelbeleg step succeeds and the episode is cleared.

---

## Phase 3 — Manual receipt entry (Nacherfassung)

### Behavior

Each paper receipt becomes its own signed sale. `ManualSaleService` calls `PaymentService.CreatePaymentAsync`, then stores:

| Column | Meaning |
|--------|---------|
| `is_manual_reentry` | This payment re-enters a paper receipt. |
| `manual_receipt_number` | Number written on the paper receipt (max 64). |
| `manual_sale_date` | Calendar day the paper sale happened. |

`CreatedAt` and the TSE signature time stay the re-entry time (`UtcNow`). The sale date is not written back into the signature chain.

The sale is priced from the catalog at re-entry time (walk-in customer, cash or card, counter). An active Ausfall on that register, or an unscoped active Ausfall, returns HTTP 409 `MANUAL_SALE_OUTAGE_ACTIVE`. The row is not stored as an unsigned outage receipt, so a later Sammelbeleg does not pick it up.

A successful re-entry is a normal signed receipt. It does not create a Sammelbeleg.

### API

`POST /api/pos/manual-sale` requires `payment.take`.

```json
{
  "cashRegisterId": "00000000-0000-0000-0000-000000000000",
  "items": [{ "productId": "00000000-0000-0000-0000-000000000000", "quantity": 1 }],
  "paymentMethod": "cash",
  "manualReceiptNumber": "PAPIER-17",
  "saleDate": "2026-03-02",
  "notes": "optional"
}
```

`paymentMethod` is `cash` or `card`. `saleDate` cannot be in the future. `cashRegisterId` is required because the fiscal sale is bound to a register. The response includes the new fiscal `receiptNumber`, `manualReceiptNumber`, `saleDate`, and `signed: true`.

### POS

**Manuelle Erfassung** is on the cash-register home screen when an outage is active, and always for Manager and SuperAdmin. The form asks for the product, quantity, payment method, paper receipt number, and sale date (default today). Success shows **Beleg {number} erfasst.**

### FA

The receipts list (`sale.view`) accepts `manualOnly=true` on `GET /api/Receipts/list`. The filter label is **Manuelle Erfassung**. Matching rows show the tag, the paper receipt number, and the original sale date.

---

## Network-offline queue (not an Ausfall)

A POS that cannot reach the API stores the sale as `NON_FISCAL_PENDING`. That path is **not** the TSE outage receipt path:

| Step | Behavior |
|------|----------|
| While offline | The cashier prints or shows a local customer copy. The signature block is **Sicherheitseinrichtung ausgefallen**. The copy has no RKSV-Beleg-QR, because that QR is the compact JWS and the sale is not signed yet. |
| After reconnect | Replay creates one **signed** receipt per queued sale. POS then prints that signed receipt, including the RKSV QR. There is no receipt-email API. |
| Sammelbeleg | Replay does **not** create a Sammelbeleg. Each replayed sale is already signed and belongs in DEP. A Sammelbeleg after that replay would count the same turnover twice. Sammelbeleg stays the Wiederinbetriebnahme receipt for unsigned Ausfall sales (Phase 2). |

Queue cap, warning, and block behavior: [`TENANT_LIMITS.md`](TENANT_LIMITS.md) § POS TSE offline queue.

## What this mode does not change

- Offline TSE payment intents (`offline_transactions`) and offline order snapshots (`offline_orders`) stay separate. See [`OFFLINE_SYSTEM_INDEX.md`](OFFLINE_SYSTEM_INDEX.md).
- A backdated Tagesabschluss still seals a past Vienna day without backdating the signature. See [`BACKDATED_TAGESABSCHLUSS.md`](BACKDATED_TAGESABSCHLUSS.md).
- FinanzOnline Ausfall / Wiederinbetriebnahme submission stays the notification in [`AUSFALL_BENACHRICHTIGUNG_PLAN.md`](AUSFALL_BENACHRICHTIGUNG_PLAN.md).

---

## Legal references

These links are the primary sources. This repository does not restate the ordinance.

| Source | Use |
|--------|-----|
| [BMF — Registrierkassen](https://www.bmf.gv.at/steuern/selbststaendige-unternehmer/registrierkassen_startseite.html) | Topic hub |
| [BMF Handbuch Registrierkassen (PDF)](https://www.bmf.gv.at/dam/jcr:0af97a40-da60-4c81-8e1e-22c3ecca52a4/BMF_Handbuch_Registrierkassen.pdf) | Cash-register handbook, including failure of the Sicherheitseinrichtung and collective recording after recovery |
| [BMF Registrierkassen-Webservice (PDF)](https://www.bmf.gv.at/dam/jcr:19c193f4-99cd-42ff-9b23-655f2ab5734e/BMF_Registrierkassen_Webservice.pdf) | FinanzOnline `rkdb` notification for Ausfall and Wiederinbetriebnahme |
| [FinanzOnline](https://finanzonline.bmf.gv.at/) | Portal fallback for the notification |
| [RIS](https://www.ris.bka.gv.at/) | Registrierkassensicherheitsverordnung (RKSV) text |

Index of the same URLs: [`RKSV_OFFICIAL_SOURCES.md`](RKSV_OFFICIAL_SOURCES.md).

The product strings **Sicherheitseinrichtung ausgefallen**, **Sammelbeleg**, and **Nacherfassung** are the labels this system prints or shows. They follow the handbook vocabulary. They are not a statement that a given tenant's process meets the ordinance.
