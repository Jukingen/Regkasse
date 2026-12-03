# Customer demo guide

Five-minute walkthrough of the local `dev` mandant. Development and Staging only. Do not run the seed against Production.

**Last updated:** 2026-12-03

## Prepare

```bash
npm run dev:backend
npm run seed:demo-polished
```

The script only accepts tenant slug `dev` and `releaseStage` `dev` or `staging`. Re-running it skips rows that already exist (product name, customer number `DEMO-POLISH-nn`, payment idempotency key, voucher note, online-order note).

| Who | Username | Password | Where |
|-----|----------|----------|--------|
| Mandanten-Admin | `admin1` | `DevCashier1!` | FA http://admin.regkasse.local:3000 |
| Cashier | `cashier1` | `DevCashier1!` | POS http://localhost:8081 |
| Kitchen | `chef1` | `DevCashier1!` | POS kitchen |
| Super Admin | `admin@admin.com` | `Admin123!` | FA platform screens |

Development header for API calls: `X-Tenant-Id: dev`.

## What is on the tenant

| Piece | What the guest sees |
|-------|---------------------|
| 10 dishes and drinks | Frittatensuppe, Wiener Schnitzel, Tafelspitz, Käsespätzle, Kaiserschmarrn, Germknödel, Sachertorte, Wiener Melange, Almdudler, Ottakringer Radler |
| 10 customers | `DEMO-POLISH-01` … `10`, German names, Vienna and other Austrian addresses |
| 5 receipts | Cash on tables 1–5, QR from `POST /api/pos/payment`. Card is disabled on this mandant |
| 2 vouchers | 25 EUR and 50 EUR, unused balance, notes `demo-polished-voucher-25` and `demo-polished-voucher-50` |
| 2 online orders | Website orders in `/orders/online`. Notes `demo-polished-online-wolt` and `demo-polished-online-foodora` |
| Tables | Carts on tables 1–5. POS tables 1–10 stay in memory |

Wolt, Foodora, and Lieferando webhooks are not configured on this local tenant (no TEST secrets). Public intake rejects `source=marketplace`. The two website orders are the inbox stand-in. Say that aloud if a guest asks for a live channel order. Real channel steps: [`MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md`](MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md).

## Five minutes

1. **FA, `admin1`.** Open **Operative Berichte → Detaillierter Umsatz** (`/reporting/sales-detailed`). Show product grouping, gross/net/VAT, then the CSV or XLSX export. Mention **Buchhaltungs-CSV** only if the guest cares about the accountant. Guide: [`SALES_REPORTS.md`](SALES_REPORTS.md).
2. **POS, `cashier1`.** This user is assigned to **kasse-03-dev**. `KASSE-001` already has a Schlussbeleg and cannot take another payment. Open table 3, add Wiener Schnitzel and Almdudler, take cash, and show the receipt QR. That QR is the RKSV machine code from the payment, not a picture stored in the seed file.
3. **FA again.** Open `/orders/online` and show the two demo orders (delivery and takeaway). They are not fiscal receipts until a cashier pays the cart.
4. **Vouchers.** Open the voucher list and show the 25 EUR and 50 EUR rows still at their full balance.
5. **Close.** Tagesumsatz on POS (user menu) is the same day's sales for the open register. It is a refresh, not a live ticker.

## If something is empty

| Symptom | Check |
|---------|--------|
| Login rejected | `npm run reset:demo-passwords`, then restart the API |
| No QR on a new sale | Pay on **kasse-03-dev**, the register assigned to `cashier1`. `KASSE-001` is decommissioned. RKSV mode stays Demo with TSE Fake / Simulation in Development. See [`DEMO_TENANT_SETUP.md`](DEMO_TENANT_SETUP.md) |
| Online orders missing | Website intake stops 30 minutes before 22:00 (`ONLINE_ORDERS_CLOSED`). Re-run the seed while the mandant is open |
| Marketplace button does nothing | Expected without provider credentials |
