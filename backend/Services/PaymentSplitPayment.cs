using System.Globalization;
using System.Text.Json;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;

namespace KasseAPI_Final.Services;

/// <summary>
/// Optional multi-tender settlement. Fiscal totals stay the catalog lines;
/// split rows are operational and are not part of the RKSV/TSE payload.
/// </summary>
public static class PaymentSplitPayment
{
    public const decimal Tolerance = 0.01m;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static bool IsSplit(CreatePaymentRequest request) =>
        request.Payments is { Count: >= 2 };

    public static PaymentResult? TryNormalize(CreatePaymentRequest request)
    {
        request.Payment ??= new PaymentMethodRequest();
        var incomingCardIntent = request.Payment.CardPaymentIntentId
            ?? request.Payment.OnlinePaymentId
            ?? request.Payment.GatewayIntentId;

        if (request.Payments == null || request.Payments.Count == 0)
            return null;

        if (request.Payments.Count == 1)
        {
            request.Payment = request.Payments[0];
            return null;
        }

        if (request.IsStorno || request.IsRefund)
        {
            return Fail(
                "SPLIT_NOT_ALLOWED_ON_REVERSAL",
                "Split payment is not allowed for storno or refund.");
        }

        decimal applied = 0m;
        PaymentMethodRequest? cash = null;
        PaymentMethodRequest? card = null;

        foreach (var tender in request.Payments)
        {
            var method = NormalizeMethod(tender.Method);
            if (method.Length == 0)
                return Fail("SPLIT_METHOD_REQUIRED", "Each split tender requires a payment method.");
            if (method == "voucher")
            {
                return Fail(
                    "SPLIT_VOUCHER_UNSUPPORTED",
                    "Use the existing voucher settlement for Gutschein payments.");
            }

            if (tender.Amount is not decimal rawAmount || rawAmount <= 0m)
                return Fail("SPLIT_AMOUNT_REQUIRED", "Each split tender requires an amount greater than zero.");

            var amount = decimal.Round(rawAmount, 2, MidpointRounding.AwayFromZero);
            tender.Amount = amount;
            tender.Method = method;

            if (method == "cash")
            {
                if (cash != null)
                    return Fail("SPLIT_DUPLICATE_METHOD", "Each payment method may appear only once in a split.");
                cash = tender;
                var tendered = decimal.Round(tender.Tendered ?? amount, 2, MidpointRounding.AwayFromZero);
                if (tendered + Tolerance < amount)
                    return Fail("SPLIT_CASH_TENDER_SHORT", "Cash tendered cannot be less than the cash amount.");
                tender.Tendered = tendered;
            }
            else
            {
                if (tender.Tendered is decimal extra && extra - amount > Tolerance)
                    return Fail("SPLIT_OVERPAY_NOT_CASH", "Only cash tenders may exceed the amount due.");
                tender.Tendered = amount;
                if (method == "card")
                {
                    if (card != null)
                        return Fail("SPLIT_DUPLICATE_METHOD", "Each payment method may appear only once in a split.");
                    card = tender;
                }
            }

            applied += amount;
        }

        var total = decimal.Round(request.TotalAmount, 2, MidpointRounding.AwayFromZero);
        if (Math.Abs(applied - total) > Tolerance)
        {
            return Fail(
                "SPLIT_TOTAL_MISMATCH",
                "Split payment amounts must equal the sale total.");
        }

        request.Payment = card ?? cash ?? request.Payments[0];
        if (card != null && request.Payment.CardPaymentIntentId is null && incomingCardIntent is Guid intent)
            request.Payment.CardPaymentIntentId = intent;
        if (cash?.Tendered is decimal cashGiven)
            request.CashGiven = cashGiven;

        return null;
    }

    public static string? Serialize(CreatePaymentRequest request)
    {
        if (!IsSplit(request) || request.Payments == null)
            return null;

        var rows = request.Payments.Select(tender => new SplitTenderRow
        {
            Method = NormalizeMethod(tender.Method),
            Amount = decimal.Round(tender.Amount ?? 0m, 2, MidpointRounding.AwayFromZero),
            Tendered = decimal.Round(tender.Tendered ?? tender.Amount ?? 0m, 2, MidpointRounding.AwayFromZero),
        }).ToList();
        return JsonSerializer.Serialize(rows, JsonOptions);
    }

    public static IReadOnlyList<SplitTenderRow> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];
        try
        {
            return JsonSerializer.Deserialize<List<SplitTenderRow>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static bool HasCash(string? json) =>
        Parse(json).Any(row => row.Method == "cash");

    public static decimal AmountForMethod(PaymentDetails payment, PaymentMethod method)
    {
        var split = Parse(payment.SplitTendersJson);
        if (split.Count >= 2)
        {
            var code = method switch
            {
                PaymentMethod.Cash => "cash",
                PaymentMethod.Card => "card",
                PaymentMethod.Voucher => "voucher",
                _ => method.ToString().ToLowerInvariant(),
            };
            return split.Where(row => row.Method == code).Sum(row => row.Amount);
        }

        var raw = ((int)method).ToString(CultureInfo.InvariantCulture);
        return payment.PaymentMethodRaw == raw ? payment.TotalAmount : 0m;
    }

    public static bool MatchesMethod(PaymentDetails payment, PaymentMethod method)
    {
        var split = Parse(payment.SplitTendersJson);
        if (split.Count >= 2)
        {
            var code = method switch
            {
                PaymentMethod.Cash => "cash",
                PaymentMethod.Card => "card",
                PaymentMethod.Voucher => "voucher",
                _ => method.ToString().ToLowerInvariant(),
            };
            return split.Any(row => row.Method == code);
        }

        return payment.PaymentMethodRaw == ((int)method).ToString(CultureInfo.InvariantCulture);
    }

    public static (decimal? CashGiven, decimal? ChangeDue) ResolveCashTender(
        CreatePaymentRequest request,
        decimal totalAmount,
        bool isCashSale)
    {
        if (request.IsStorno || request.IsRefund)
            return (null, null);

        var split = IsSplit(request) ? request.Payments : null;
        var cashTender = split?.FirstOrDefault(t => NormalizeMethod(t.Method) == "cash");
        if (!isCashSale && cashTender == null)
            return (null, null);
        if (request.CashGiven is not decimal tendered)
            return (null, null);

        var cashGiven = decimal.Round(tendered, 2, MidpointRounding.AwayFromZero);
        var applied = cashTender?.Amount ?? totalAmount;
        var due = decimal.Round(cashGiven - applied, 2, MidpointRounding.AwayFromZero);
        return (cashGiven, due < 0m ? 0m : due);
    }

    public static List<ReceiptPaymentDTO> ToReceiptPayments(PaymentDetails? payment, decimal grandTotal)
    {
        if (payment == null)
        {
            return
            [
                new ReceiptPaymentDTO
                {
                    Method = "Cash",
                    Amount = grandTotal,
                    Tendered = grandTotal,
                    Change = 0,
                },
            ];
        }

        var split = Parse(payment.SplitTendersJson);
        if (split.Count >= 2)
        {
            return split.Select(row => new ReceiptPaymentDTO
            {
                Method = ToReceiptMethodName(row.Method),
                Amount = row.Amount,
                Tendered = row.Method == "cash" ? row.Tendered : row.Amount,
                Change = row.Method == "cash"
                    ? Math.Max(0m, decimal.Round(row.Tendered - row.Amount, 2, MidpointRounding.AwayFromZero))
                    : 0m,
            }).ToList();
        }

        var method = payment.PaymentMethod.ToString();
        var tendered = payment.CashGiven ?? grandTotal;
        var change = payment.ChangeDue ?? 0m;
        return
        [
            new ReceiptPaymentDTO
            {
                Method = method,
                Amount = grandTotal,
                Tendered = tendered,
                Change = change,
            },
        ];
    }

    /// <summary>
    /// Receipt disclosures keep the historical enum casing (<c>Cash</c>, <c>Card</c>).
    /// Split JSON still stores lowercase operational codes.
    /// </summary>
    private static string ToReceiptMethodName(string? method)
    {
        var normalized = NormalizeMethod(method);
        return normalized switch
        {
            "cash" => "Cash",
            "card" => "Card",
            "voucher" => "Voucher",
            "transfer" or "banktransfer" => "BankTransfer",
            _ => string.IsNullOrEmpty(normalized)
                ? "Cash"
                : char.ToUpperInvariant(normalized[0]) + normalized[1..],
        };
    }

    private static string NormalizeMethod(string? method) =>
        string.IsNullOrWhiteSpace(method) ? string.Empty : method.Trim().ToLowerInvariant();

    private static PaymentResult Fail(string code, string message) => new()
    {
        Success = false,
        Message = message,
        Errors = { message },
        IsDeterministicFailure = true,
        DiagnosticCode = code,
    };

    public sealed class SplitTenderRow
    {
        public string Method { get; set; } = "cash";
        public decimal Amount { get; set; }
        public decimal Tendered { get; set; }
    }
}
