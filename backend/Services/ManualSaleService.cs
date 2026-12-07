using KasseAPI_Final.Constants;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.Pricing;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services;

/// <summary>
/// Nacherfassung: one signed sale per paper receipt. Does not open a Sammelbeleg.
/// The fiscal timestamp stays <see cref="DateTime.UtcNow"/> inside payment creation.
/// </summary>
public sealed class ManualSaleService : IManualSaleService
{
    private readonly AppDbContext _db;
    private readonly IPaymentService _payments;
    private readonly IPricingRuleResolver _pricing;

    public ManualSaleService(AppDbContext db, IPaymentService payments, IPricingRuleResolver pricing)
    {
        _db = db;
        _payments = payments;
        _pricing = pricing;
    }

    public async Task<ManualSaleOutcome> CreateAsync(
        CreateManualSaleRequest request,
        string userId,
        CancellationToken cancellationToken)
    {
        var method = request.PaymentMethod.Trim().ToLowerInvariant();
        if (method is not ("cash" or "card"))
            return ManualSaleOutcome.Fail(400, "MANUAL_SALE_INVALID", "Payment method must be cash or card.");

        var paperNumber = request.ManualReceiptNumber.Trim();
        if (paperNumber.Length == 0)
            return ManualSaleOutcome.Fail(400, "MANUAL_SALE_INVALID", "Manual receipt number is required.");

        var saleDay = request.SaleDate.Date;
        if (saleDay > DateTime.UtcNow.Date)
            return ManualSaleOutcome.Fail(400, "MANUAL_SALE_INVALID", "Sale date cannot be in the future.");

        if (request.CashRegisterId == Guid.Empty)
            return ManualSaleOutcome.Fail(400, "MANUAL_SALE_INVALID", "Cash register is required.");

        if (request.Items.Count == 0 || request.Items.Count > 50)
            return ManualSaleOutcome.Fail(400, "MANUAL_SALE_INVALID", "Provide between 1 and 50 lines.");

        var registerExists = await _db.CashRegisters.AsNoTracking()
            .AnyAsync(r => r.Id == request.CashRegisterId && r.IsActive, cancellationToken);
        if (!registerExists)
            return ManualSaleOutcome.Fail(404, "MANUAL_SALE_NOT_FOUND", "Cash register was not found.");

        var outageActive = await _db.RksvAusfallEpisodes.AsNoTracking().AnyAsync(
            e => e.IsActiveOutage && (e.CashRegisterId == null || e.CashRegisterId == request.CashRegisterId),
            cancellationToken);
        if (outageActive)
        {
            return ManualSaleOutcome.Fail(
                409,
                "MANUAL_SALE_OUTAGE_ACTIVE",
                "Manual re-entry is available after the signature device is back.");
        }

        var guest = await _db.Customers.AsNoTracking()
            .AnyAsync(c => c.Id == WalkInCustomerConstants.GuestCustomerId, cancellationToken);
        if (!guest)
            return ManualSaleOutcome.Fail(400, "MANUAL_SALE_FAILED", "Walk-in customer is not configured.");

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id) && p.IsActive)
            .ToListAsync(cancellationToken);
        if (products.Count != productIds.Count)
            return ManualSaleOutcome.Fail(404, "MANUAL_SALE_NOT_FOUND", "Product was not found.");

        var byId = products.ToDictionary(p => p.Id);
        var lines = new List<PaymentItemRequest>();
        decimal total = 0m;
        var pricedAt = DateTime.UtcNow;
        foreach (var item in request.Items)
        {
            var product = byId[item.ProductId];
            var priced = await _pricing.ResolveUnitGrossAsync(
                product.Price,
                product.Id,
                product.CategoryId,
                request.CashRegisterId,
                pricedAt,
                cancellationToken);
            var lineGross = decimal.Round(priced.UnitPriceGross * item.Quantity, 2, MidpointRounding.AwayFromZero);
            total += lineGross;
            lines.Add(new PaymentItemRequest
            {
                ProductId = product.Id,
                Quantity = item.Quantity,
                TaxType = Enum.IsDefined(typeof(TaxType), product.TaxType)
                    ? (TaxType)product.TaxType
                    : TaxType.Standard,
            });
        }

        var idempotency = BuildIdempotencyKey(request.CashRegisterId, paperNumber);
        var paymentRequest = new CreatePaymentRequest
        {
            CustomerId = WalkInCustomerConstants.GuestCustomerId,
            CashRegisterId = request.CashRegisterId,
            TableNumber = 0,
            TotalAmount = total,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            IdempotencyKey = idempotency,
            Payment = new PaymentMethodRequest
            {
                Method = method,
                TseRequired = true,
            },
            Items = lines,
        };

        var result = await _payments.CreatePaymentAsync(paymentRequest, userId);
        if (!result.Success || result.PaymentId is not Guid paymentId)
        {
            return ManualSaleOutcome.Fail(
                400,
                "MANUAL_SALE_FAILED",
                string.IsNullOrWhiteSpace(result.Message) ? "Manual sale could not be signed." : result.Message);
        }

        var row = await _db.PaymentDetails.FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken);
        if (row == null)
            return ManualSaleOutcome.Fail(404, "MANUAL_SALE_NOT_FOUND", "Payment was not found.");

        if (row.OutageFlag || string.IsNullOrWhiteSpace(row.TseSignature))
        {
            return ManualSaleOutcome.Fail(
                409,
                "MANUAL_SALE_UNSIGNED",
                "Manual re-entry requires a signed receipt.");
        }

        if (string.Equals(row.RksvSpecialReceiptKind, RksvSpecialReceiptKinds.Sammelbeleg, StringComparison.Ordinal))
        {
            return ManualSaleOutcome.Fail(
                400,
                "MANUAL_SALE_FAILED",
                "Manual re-entry cannot be stored as a Sammelbeleg.");
        }

        row.IsManualReentry = true;
        row.ManualReceiptNumber = paperNumber;
        row.ManualSaleDate = saleDay;
        await _db.SaveChangesAsync(cancellationToken);

        return ManualSaleOutcome.Ok(new ManualSaleResponse
        {
            Created = !result.IdempotentReplay,
            PaymentId = paymentId,
            ReceiptNumber = row.ReceiptNumber,
            ManualReceiptNumber = paperNumber,
            SaleDate = saleDay,
            Signed = true,
        });
    }

    private static string BuildIdempotencyKey(Guid cashRegisterId, string paperNumber)
    {
        var raw = "manual-" + cashRegisterId.ToString("N") + "-" + paperNumber;
        return raw.Length <= 64 ? raw : raw[..64];
    }
}
