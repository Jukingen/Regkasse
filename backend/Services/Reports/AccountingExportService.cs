using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Time;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Reports;

/// <summary>
/// Receipt-level booking file for Austrian accounting import (BMD / RZL assistants).
/// Column layout is documented in docs/ACCOUNTING_EXPORT.md.
/// </summary>
public sealed class AccountingExportService : IAccountingExportService
{
    public static readonly string[] Headers =
    [
        "Datum",
        "Beleg-Nr.",
        "Kassen-ID",
        "Brutto",
        "Netto",
        "MwSt-Satz",
        "MwSt-Betrag",
        "Zahlungsart",
    ];

    private static readonly CultureInfo DeAt = CultureInfo.GetCultureInfo("de-AT");

    private readonly AppDbContext _db;

    public AccountingExportService(AppDbContext db)
    {
        _db = db;
    }

    public async Task EnsureExportableAsync(
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default)
    {
        var (from, to) = NormalizeRange(fromUtc, toUtc);
        var count = await FiscalPaymentReportQuery
            .Scoped(_db, from, to, cashRegisterId: null, includeReversals: true)
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);

        if (count > FiscalPaymentReportQuery.MaxExportRows)
        {
            throw new SalesReportValidationException(
                "EXPORT_TOO_LARGE",
                $"The export has {count} receipts, which exceeds the limit of {FiscalPaymentReportQuery.MaxExportRows}.");
        }
    }

    public async Task WriteAsync(
        Stream output,
        DateTime fromUtc,
        DateTime toUtc,
        string? format,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        var kind = NormalizeFormat(format);
        var (from, to) = NormalizeRange(fromUtc, toUtc);

        var payments = await FiscalPaymentReportQuery
            .Scoped(_db, from, to, cashRegisterId: null, includeReversals: true)
            .OrderBy(p => p.CreatedAt)
            .ThenBy(p => p.ReceiptNumber)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (payments.Count > FiscalPaymentReportQuery.MaxExportRows)
        {
            throw new SalesReportValidationException(
                "EXPORT_TOO_LARGE",
                $"The export has {payments.Count} receipts, which exceeds the limit of {FiscalPaymentReportQuery.MaxExportRows}.");
        }

        if (kind == "xlsx")
        {
            await StreamingXlsxWriter.WriteAsync(
                    output,
                    Headers,
                    StreamRows(payments, cancellationToken),
                    cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await using var writer = new StreamWriter(
            output,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
            bufferSize: 16 * 1024,
            leaveOpen: true);
        await writer.WriteLineAsync(string.Join(';', Headers)).ConfigureAwait(false);
        await foreach (var row in StreamRows(payments, cancellationToken).ConfigureAwait(false))
        {
            await writer.WriteLineAsync(string.Join(';', new[]
            {
                row[0],
                Csv(row[1]),
                row[2],
                row[3],
                row[4],
                row[5],
                row[6],
                Csv(row[7]),
            })).ConfigureAwait(false);
        }

        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static string NormalizeFormat(string? format)
    {
        var kind = string.IsNullOrWhiteSpace(format) ? "csv" : format.Trim().ToLowerInvariant();
        if (kind is not ("csv" or "xlsx"))
        {
            throw new SalesReportValidationException(
                "INVALID_FORMAT",
                "format must be csv or xlsx.");
        }

        return kind;
    }

    internal static string[] Cells(PaymentDetails payment)
    {
        var buckets = FiscalPaymentReportQuery.ReadTaxBuckets(payment.TaxDetails);
        if (buckets.Count == 0 && payment.TaxAmount != 0m)
            buckets[TaxTypes.Standard] = payment.TaxAmount;

        var gross = payment.TotalAmount;
        var vat = payment.TaxAmount;
        var net = gross - vat;
        return
        [
            FormatDate(payment.CreatedAt),
            payment.ReceiptNumber ?? string.Empty,
            payment.CashRegisterId.ToString("D"),
            Money(gross),
            Money(net),
            TaxRateLabel(buckets),
            Money(vat),
            PaymentMethodLabelDe(payment.PaymentMethodRaw),
        ];
    }

    internal static string TaxRateLabel(IReadOnlyDictionary<int, decimal> buckets)
    {
        var nonzero = buckets.Where(pair => pair.Value != 0m).Select(pair => pair.Key).Distinct().ToList();
        if (nonzero.Count > 1)
            return "MULTI";
        if (nonzero.Count == 0)
            return "0";

        return TaxTypes.GetTaxRate(nonzero[0]).ToString("0.##", DeAt);
    }

    internal static string PaymentMethodLabelDe(string? raw)
    {
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            && Enum.IsDefined(typeof(PaymentMethod), n))
        {
            return ((PaymentMethod)n) switch
            {
                PaymentMethod.Cash => "Bar",
                PaymentMethod.Card => "Karte",
                PaymentMethod.BankTransfer => "Überweisung",
                PaymentMethod.Check => "Scheck",
                PaymentMethod.Voucher => "Gutschein",
                PaymentMethod.Mobile => "Mobil",
                _ => string.IsNullOrWhiteSpace(raw) ? "—" : raw.Trim(),
            };
        }

        return string.IsNullOrWhiteSpace(raw) ? "—" : raw.Trim();
    }

    private static (DateTime From, DateTime To) NormalizeRange(DateTime fromUtc, DateTime toUtc)
    {
        var from = FiscalPaymentReportQuery.AsUtc(fromUtc);
        var to = FiscalPaymentReportQuery.AsUtc(toUtc);
        FiscalPaymentReportQuery.EnsureRange(from, to);
        return (from, to);
    }

    private static async IAsyncEnumerable<string[]> StreamRows(
        IReadOnlyList<PaymentDetails> payments,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var payment in payments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return Cells(payment);
            await Task.Yield();
        }
    }

    private static string FormatDate(DateTime createdAt)
    {
        var utc = PostgreSqlUtcDateTime.InstantToPersistUtc(createdAt);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, PostgreSqlUtcDateTime.AustriaTimeZone);
        return local.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
    }

    private static string Money(decimal value) =>
        FiscalPaymentReportQuery.Round2(value).ToString("0.00", DeAt);

    private static string Csv(string value)
    {
        var safe = value.Length > 0 && value[0] is '=' or '+' or '@' or '\t'
            ? "'" + value
            : value;
        if (safe.Contains(';') || safe.Contains('"') || safe.Contains('\n') || safe.Contains('\r'))
            return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        return safe;
    }
}
