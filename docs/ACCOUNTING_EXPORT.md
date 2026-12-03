# Accounting CSV export

Receipt-level booking file for Austrian accounting software. The file is a neutral import profile. BMD and RZL map the columns once in their CSV / ASCII import assistant. It is not a vendor-native booking file and it does not post to a ledger by itself.

**Last updated:** 2026-12-03

## Endpoint

`GET /api/admin/accounting/export?fromUtc=&toUtc=&format=csv`

| Item | Value |
|------|--------|
| Permission | `report.export` |
| Tenant | Ambient JWT tenant. A missing tenant returns HTTP 404. |
| `fromUtc` | Inclusive UTC instant. Required. |
| `toUtc` | Exclusive UTC instant. Required. |
| Range | At most 366 days. Otherwise HTTP 400 `RANGE_TOO_LARGE`. |
| `format` | `csv` only. Otherwise HTTP 400 `INVALID_FORMAT`. |
| Row cap | 100,000 receipts. Otherwise HTTP 400 `EXPORT_TOO_LARGE`. |
| Response | `text/csv; charset=utf-8`, streamed, UTF-8 BOM, `Content-Disposition` attachment `buchungen-YYYYMMDD.csv`. |

FA downloads the same range from `/reporting/sales-detailed` (**Buchhaltungs-CSV**). That button is shown only when the user has `report.export`.

The product sales report (`GET /api/admin/reports/sales-detailed`) is a display rollup. It is not this booking file. It omits refunds and stornos. This export keeps them.

## Which receipts are included

| Included | Excluded |
|----------|----------|
| Active fiscal sales | RKSV special receipts (Startbeleg, Monatsbeleg, Jahresbeleg, Nullbeleg, Schlussbeleg) |
| Storno rows, with negative amounts | Inactive rows |
| Refund rows, with negative amounts | Receipts outside the UTC window |

Amounts come from the receipt header (`TotalAmount`, `TaxAmount`). VAT columns come from `TaxDetails`. When `TaxDetails` is empty and tax is not zero, the whole tax amount is placed in **USt20** and the tax code is `UST20`. Net is gross minus header tax.

Dates are the Europe/Vienna calendar day of `CreatedAt`, formatted `dd.MM.yyyy`. Payment method is the single method stored on the receipt (`Bar`, `Karte`, `Überweisung`, `Scheck`, `Gutschein`, `Mobil`). Split tenders are not expanded.

`Konto` and `Gegenkonto` are empty. The accountant fills the revenue and tender accounts in the BMD or RZL import profile. Regkasse does not guess a chart of accounts.

## Dialect `regkasse-buchungen-v1`

| Setting | Value |
|---------|--------|
| Separator | Semicolon (`;`) |
| Encoding | UTF-8 with BOM |
| Decimal mark | Comma, two fraction digits, no thousands separator |
| Date | `dd.MM.yyyy` |
| Header | First row, German column names below |
| Quote | Fields that contain `;`, `"`, or a line break are quoted. A leading `=`, `+`, `@`, or tab is prefixed with `'` so a spreadsheet does not treat the cell as a formula. |

| Column | Meaning | BMD / RZL mapping |
|--------|---------|-------------------|
| `Satzart` | Always `BU` (one booking line) | BMD record type, if the assistant asks for one |
| `Belegdatum` | Vienna calendar date | Belegdatum / Datum |
| `Belegnummer` | Receipt number | Belegnr / Beleg |
| `Buchungstext` | `Verkauf {number}`, `Storno {number}`, or `Rückerstattung {number}` | Buchungstext / Text |
| `BetragBrutto` | Signed gross | Betrag (gross) |
| `BetragNetto` | Signed net | Netto |
| `USt20` | Signed 20% VAT (`TaxTypes.Standard`) | Steuer column for 20% |
| `USt10` | Signed 10% VAT | Steuer column for 10% |
| `USt13` | Signed 13% VAT | Steuer column for 13% |
| `USt0` | Signed 0% VAT amount (usually `0,00`) | Steuer column for 0% |
| `USt49` | Signed 4.9% VAT | Steuer column for 4.9% |
| `Steuercode` | Regkasse symbol, not a BMD numeric key | Map once to the mandant's tax key |
| `Zahlungsart` | German tender label | Gegenkonto hint / Zahlungsart |
| `Konto` | Empty | Revenue account |
| `Gegenkonto` | Empty | Tender or debtor account |

`Steuercode` values:

| Code | When |
|------|------|
| `UST20` | Only 20% VAT is non-zero, or tax details were missing |
| `UST10` | Only 10% |
| `UST13` | Only 13% |
| `UST0` | No VAT |
| `UST49` | Only 4.9% |
| `MULTI` | More than one VAT rate on the receipt |

Do not type these symbols into BMD as if they were the firm's Steuerschlüssel. Map them in the import assistant.

## Sample

```csv
Satzart;Belegdatum;Belegnummer;Buchungstext;BetragBrutto;BetragNetto;USt20;USt10;USt13;USt0;USt49;Steuercode;Zahlungsart;Konto;Gegenkonto
BU;15.06.2026;AT-1;Verkauf AT-1;120,00;100,00;20,00;0,00;0,00;0,00;0,00;UST20;Bar;;
BU;15.06.2026;AT-1-S;Storno AT-1-S;-120,00;-100,00;-20,00;0,00;0,00;0,00;0,00;UST20;Karte;;
```

## Import notes

**BMD:** Use the CSV / Fremdprogramm booking import. Set the separator to semicolon and the encoding to UTF-8. Map `BetragBrutto` or `BetragNetto` to the amount field your profile expects, and map `Steuercode` to the mandant's tax key. Leave account columns for the profile defaults when the file leaves them blank.

**RZL:** Use the ASCII/CSV booking import with the same separator, encoding, and decimal comma. Map date, document number, text, amount, and tax the same way.

Re-importing the same period creates duplicate bookings unless the accounting package matches on `Belegnummer`. This export does not send a reversal batch of its own.
