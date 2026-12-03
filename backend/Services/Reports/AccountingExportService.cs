using System.Globalization;
using System.Text;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Time;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Reports;

/// <summary>
/// Receipt-level booking CSV for Austrian accounting import (BMD / RZL assistants).
/// Column layout is <see cref="Dialect"/>. See docs/ACCOUNTING_EXPORT.md.
/// </summary>
public sealed class AccountingExportService : IAccountingExportService
{
    public const string Dialect = "regkasse-buchungen-v1";

    public static readonly string[] Headers =
    [
        "Satzart",
        "Belegdatum",
        "Belegnummer",
        "Buchungstext",
        "BetragBrutto",
        "BetragNetto",
        "USt20",
        "USt10",
        "USt13",
        "USt0",
        "USt49",
        "Steuercode",
        "Zahlungsart",
        "Konto",
        "Gegenkonto",
    ];

    private static readonly CultureInfo DeAt = CultureInfo.GetCultureInfo("de-AT");

    private readonly AppDbContext _db;

    public AccountingExportService(AppDbContext db)
    {
        _db = db;
    }

    public async Task WriteCsvAsync(
        Stream output,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        var from = FiscalPaymentReportQuery.AsUtc(fromUtc);
        var to = FiscalPaymentReportQuery.AsUtc(toUtc);
        FiscalPaymentReportQuery.EnsureRange(from, to);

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

        await using var writer = new StreamWriter(
            output,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
            bufferSize: 16 * 1024,
            leaveOpen: true);
        await writer.WriteLineAsync(string.Join(';', Headers)).ConfigureAwait(false);

        foreach (var payment in payments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await writer.WriteLineAsync(FormatRow(payment)).ConfigureAwait(false);
        }

        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static string FormatRow(PaymentDetails payment)
    {
        var buckets = FiscalPaymentReportQuery.ReadTaxBuckets(payment.TaxDetails);
        if (buckets.Count == 0 && payment.TaxAmount != 0m)
            buckets[TaxTypes.Standard] = payment.TaxAmount;

        var gross = payment.TotalAmount;
        var vat = payment.TaxAmount;
        var net = gross - vat;
        var cells = new[]
        {
            "BU",
            FormatDate(payment.CreatedAt),
            Csv(payment.ReceiptNumber),
            Csv(BookingText(payment)),
            Money(gross),
            Money(net),
            Money(buckets.GetValueOrDefault(TaxTypes.Standard)),
            Money(buckets.GetValueOrDefault(TaxTypes.Reduced)),
            Money(buckets.GetValueOrDefault(TaxTypes.Special)),
            Money(buckets.GetValueOrDefault(TaxTypes.ZeroRate)),
            Money(buckets.GetValueOrDefault(TaxTypes.ReducedNew)),
            TaxCode(buckets),
            Csv(PaymentMethodLabelDe(payment.PaymentMethodRaw)),
            string.Empty,
            string.Empty,
        };
        return string.Join(';', cells);
    }

    internal static string TaxCode(IReadOnlyDictionary<int, decimal> buckets)
    {
        var nonzero = buckets.Where(pair => pair.Value != 0m).Select(pair => pair.Key).ToList();
        if (nonzero.Count > 1)
            return "MULTI";
        if (nonzero.Count == 0)
            return "UST0";

        return nonzero[0] switch
        {
            TaxTypes.Standard => "UST20",
            TaxTypes.Reduced => "UST10",
            TaxTypes.Special => "UST13",
            TaxTypes.ZeroRate => "UST0",
            TaxTypes.ReducedNew => "UST49",
            _ => "MULTI",
        };
    }

    internal static string BookingText(PaymentDetails payment)
    {
        var number = string.IsNullOrWhiteSpace(payment.ReceiptNumber) ? payment.Id.ToString("N") : payment.ReceiptNumber.Trim();
        if (payment.IsStorno)
            return "Storno " + number;
        if (payment.IsRefund)
            return "Rückerstattung " + number;
        return "Verkauf " + number;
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
