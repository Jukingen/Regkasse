# Accounting export

Receipt-level booking file for Austrian accounting software. The file is a neutral import profile. BMD and RZL map the columns once in their CSV or Excel import assistant. It is not a vendor-native booking file and it does not post to a ledger by itself.

**Last updated:** 2026-12-03

## Endpoint

`GET /api/admin/accounting/export?fromUtc=&toUtc=&format=csv|xlsx`

| Item | Value |
|------|--------|
| Permission | `report.export` |
| Tenant | Ambient JWT tenant. A missing tenant returns HTTP 404. |
| `fromUtc` | Inclusive UTC instant. Required. |
| `toUtc` | Exclusive UTC instant. Required. |
| Range | At most 366 days. Otherwise HTTP 400 `RANGE_TOO_LARGE`. |
| `format` | `csv` (default) or `xlsx`. Otherwise HTTP 400 `INVALID_FORMAT`. |
| Row cap | 100,000 receipts. Otherwise HTTP 400 `EXPORT_TOO_LARGE`. The check runs before the response starts. |
| CSV response | `text/csv; charset=utf-8`, streamed, UTF-8 BOM, attachment `buchungen-YYYYMMDD.csv`. |
| XLSX response | One worksheet, the same columns, attachment `buchungen-YYYYMMDD.xlsx`. |

The product sales report (`GET /api/admin/reports/sales-detailed`) is a display rollup. It uses `report.view`, including its CSV and XLSX export. It omits refunds and stornos. This booking file keeps them and requires `report.export`.

## Which receipts are included

| Included | Excluded |
|----------|----------|
| Active fiscal sales | RKSV special receipts (Startbeleg, Monatsbeleg, Jahresbeleg, Nullbeleg, Schlussbeleg) |
| Storno rows, with negative amounts | Inactive rows |
| Refund rows, with negative amounts | Receipts outside the UTC window |

One row is one receipt. Amounts come from the receipt header (`TotalAmount`, `TaxAmount`). Net is gross minus header tax. `MwSt-Betrag` is the header tax. `MwSt-Satz` is the single VAT percent on `TaxDetails`. When more than one rate is non-zero, the cell is `MULTI` and `MwSt-Betrag` stays the header total, so gross is never repeated. When `TaxDetails` is empty and tax is not zero, the rate is treated as 20.

Dates are the Europe/Vienna calendar day of `CreatedAt`, formatted `dd.MM.yyyy`. `Kassen-ID` is the cash-register GUID. Payment method is the single method stored on the receipt (`Bar`, `Karte`, `Überweisung`, `Scheck`, `Gutschein`, `Mobil`). Split tenders are not expanded.

There is no revenue account and no contra account. The accountant fills those in the BMD or RZL import profile. Regkasse does not guess a chart of accounts.

## File layout

| Setting | Value |
|---------|--------|
| CSV separator | Semicolon (`;`) |
| CSV encoding | UTF-8 with BOM |
| Decimal mark | Comma, two fraction digits on amounts, no thousands separator |
| Date | `dd.MM.yyyy` |
| Header | First row |
| Quote | CSV fields that contain `;`, `"`, or a line break are quoted. A leading `=`, `+`, `@`, or tab on a text cell is prefixed with `'` so a spreadsheet does not treat the cell as a formula. A leading minus on a signed amount is left as a number. |
| XLSX | One sheet. Cells are text with the same display values as the CSV. |

| Column | Meaning | BMD / RZL mapping |
|--------|---------|-------------------|
| `Datum` | Vienna calendar date | Belegdatum / Datum |
| `Beleg-Nr.` | Receipt number | Belegnr / Beleg |
| `Kassen-ID` | Cash-register GUID | Kostenstelle or a memo field. Not an account number. |
| `Brutto` | Signed gross | Betrag (gross) |
| `Netto` | Signed net | Netto |
| `MwSt-Satz` | `20`, `10`, `13`, `0`, `4,9`, or `MULTI` | Map once to the mandant's Steuerschlüssel. These symbols are not BMD numeric tax keys. |
| `MwSt-Betrag` | Signed VAT amount | Steuerbetrag |
| `Zahlungsart` | German tender label | Gegenkonto hint / Zahlungsart |

`MULTI` means the receipt carries more than one VAT rate. Split that receipt in the accounting package, or book the header totals against the firm's mixed-rate routine. Do not type `MULTI` into BMD as if it were a tax key.

## Sample

```csv
Datum;Beleg-Nr.;Kassen-ID;Brutto;Netto;MwSt-Satz;MwSt-Betrag;Zahlungsart
15.06.2026;AT-1;11111111-1111-1111-1111-111111111111;120,00;100,00;20;20,00;Bar
15.06.2026;AT-1-S;11111111-1111-1111-1111-111111111111;-120,00;-100,00;20;-20,00;Karte
```

## Import notes

**BMD:** Use the CSV or Excel Fremdprogramm booking import. Set the separator to semicolon and the encoding to UTF-8. Map `Brutto` or `Netto` to the amount field the profile expects, and map `MwSt-Satz` to the mandant's tax key. Assign the revenue account and the tender account in the profile, because the file does not contain them.

**RZL:** Use the ASCII/CSV or Excel booking import with the same separator, encoding, and decimal comma. Map date, document number, amount, tax rate, and tax amount the same way.

Re-importing the same period creates duplicate bookings unless the accounting package matches on `Beleg-Nr.`. This export does not send a reversal batch of its own.

## Query shape

Both this export and the product sales report read `payment_details` through the existing index on `(cash_register_id, CreatedAt)`. No additional index is required for the date window. Line items stay in the `PaymentItems` JSON column.
