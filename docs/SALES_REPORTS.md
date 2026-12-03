# Sales reports

Display rollups and file downloads for the ambient tenant. They are not RKSV receipts and they do not sign or post anything.

**Last updated:** 2026-12-03

**Related:** [`ACCOUNTING_EXPORT.md`](ACCOUNTING_EXPORT.md) · [`DEMO_GUIDE.md`](DEMO_GUIDE.md) · FA `/reporting/sales-detailed` · POS Tagesumsatz

## FA sales report

Open **Operative Berichte → Detaillierter Umsatz** at `/reporting/sales-detailed` (`report.view`).

1. Pick a date range. The page sends the browser-local start of the first day through the start of the day after the last day, as UTC.
2. Group by **product**, **category**, or **day**.
3. The table shows name, quantity, gross, net, VAT, and an implied VAT rate. Day grouping adds the Vienna business date. Totals sit above the table.

The API is `GET /api/admin/reports/sales-detailed?fromUtc=&toUtc=&groupBy=product|category|day`. Optional `cashRegisterId` limits one register. The page does not send it, so the table is the whole tenant.

| Rule | Detail |
|------|--------|
| Permission | `report.view` to read, `report.export` to download |
| Missing tenant | HTTP 404 |
| Range | `toUtc` must be after `fromUtc`, at most 366 days. Otherwise HTTP 400 `INVALID_RANGE` or `RANGE_TOO_LARGE` |
| `groupBy` | `product` (default), `category`, or `day`. Otherwise HTTP 400 `INVALID_GROUP` |
| Size | JSON stops at 10,000 groups. CSV/XLSX stops at 100,000. Otherwise HTTP 400 `REPORT_TOO_LARGE` |
| Sales included | Active fiscal sales with line items. Refunds, stornos, and RKSV special receipts are omitted |
| Empty names | `Unbekannt` (no product name), `Ohne Kategorie`, `Ohne Positionen` (receipt with no lines) |

## CSV and XLSX

On the same page, **Export** (visible with `report.export`) offers CSV or XLSX for the current range and grouping.

`GET /api/admin/reports/sales-detailed/export?fromUtc=&toUtc=&groupBy=&format=csv|xlsx`

| Item | Value |
|------|--------|
| File | `sales-detailed-YYYYMMDD.csv` or `.xlsx` |
| Columns | `name`, `quantity`, `gross`, `net`, `vat`, `date` |
| CSV | UTF-8 with BOM, semicolon separator, invariant decimals (`0.00`). `date` is `yyyy-MM-dd` for day grouping and empty otherwise |
| Other `format` | HTTP 400 `INVALID_FORMAT` |

## Accounting export (BMD / RZL)

**Buchhaltungs-CSV** on the same page uses the same dates and ignores the grouping. It needs `report.export`.

`GET /api/admin/accounting/export?fromUtc=&toUtc=&format=csv`

The file is `buchungen-YYYYMMDD.csv`, dialect `regkasse-buchungen-v1`: semicolon, UTF-8 BOM, decimal comma, Vienna `dd.MM.yyyy`. One `BU` row per receipt, including storno and refund rows with negative amounts. `Konto` and `Gegenkonto` are empty; the accountant maps them in the BMD CSV assistant or the RZL ASCII/CSV assistant. `Steuercode` is `UST20`, `UST10`, `UST13`, `UST0`, `UST49`, or `MULTI`, not the firm's tax key.

Full column list, sample, and import notes: [`ACCOUNTING_EXPORT.md`](ACCOUNTING_EXPORT.md).

## POS Tagesumsatz

The cashier opens **Tagesumsatz** from the user menu (it is not a tab). The screen calls `GET /api/pos/reports/tagesumsatz` (`report.view`) for the effective cash register and today's Vienna date. Optional query: `date=yyyy-MM-dd`, `cashRegisterId`.

The payload is total sales, receipt count, the top five products, and a VAT breakdown. Pull to refresh. It is not a live feed, and it uses the same sales rules as the FA rollup (refunds and stornos omitted).

## POS UX around the register

Web only. Shortcuts do not fire while typing in a field, with Ctrl/Cmd/Alt/Shift, or on key repeat.

| Key | Action |
|-----|--------|
| F1, `?` | Shortcut help |
| F2 | Customer |
| F3 | Receipt list |
| F4 | Kitchen |
| F5 | Clear cart |
| F6 | Pay |
| F7 | Next table (1–10, then wraps to 1). Ignored while a table switch is loading |
| Esc | Close the top dialog |

Product, cart, receipt, invoice, payment-history, and customer lists show `PosListSkeleton` until the first page arrives. Adding a line updates the cart immediately and restores the previous cart if `POST /api/pos/cart/add-item` fails. That update does not take payment.
