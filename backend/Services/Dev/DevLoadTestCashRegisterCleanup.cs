using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.Dev;

/// <summary>
/// Development-only purge of load-test cash registers (<c>LT-*</c>, <c>K6-*</c>) on the <c>dev</c> tenant,
/// including fiscal rows that the normal hard-delete refuses to touch.
/// Operational demo registers are never selected.
/// </summary>
public static class DevLoadTestCashRegisterCleanup
{
    public const string ConfirmPhrase = "DELETE-LOAD-TEST-CASH-REGISTERS";
    public const string DevTenantSlug = "dev";
    public const int SampleSize = 10;
    private const int ChunkSize = 400;

    private static readonly HashSet<string> ProtectedRegisterNumbers = new(StringComparer.OrdinalIgnoreCase)
    {
        "KASSE-001",
        "KASSE-002",
        "kasse-02-dev",
        "kasse-03-dev",
        "KASSE-TEST-174834",
    };

    public static bool IsLoadTestRegisterNumber(string? registerNumber)
    {
        if (string.IsNullOrWhiteSpace(registerNumber))
            return false;

        var number = registerNumber.Trim();
        if (ProtectedRegisterNumbers.Contains(number))
            return false;

        return number.StartsWith("LT-", StringComparison.OrdinalIgnoreCase)
            || number.StartsWith("K6-", StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<DevLoadTestCashRegisterCleanupPreview> PreviewAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var targets = await SelectTargetsAsync(db, cancellationToken).ConfigureAwait(false);
        if (targets.Count == 0)
        {
            return new DevLoadTestCashRegisterCleanupPreview(0, 0, []);
        }

        var counts = await CountDependentsAsync(db, targets, cancellationToken).ConfigureAwait(false);
        var sample = targets
            .OrderBy(row => row.RegisterNumber, StringComparer.OrdinalIgnoreCase)
            .Take(SampleSize)
            .Select(row => new DevLoadTestCashRegisterCleanupSample(
                row.RegisterNumber,
                counts.ByRegister.GetValueOrDefault(row.Id)))
            .ToList();

        return new DevLoadTestCashRegisterCleanupPreview(targets.Count, counts.Total, sample);
    }

    public static async Task<DevLoadTestCashRegisterCleanupResult> DeleteAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (db.Database.IsRelational())
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);
            var result = await DeleteCoreAsync(db, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }

        return await DeleteCoreAsync(db, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<DevLoadTestCashRegisterCleanupResult> DeleteCoreAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var targets = await SelectTargetsAsync(db, cancellationToken).ConfigureAwait(false);
        if (targets.Any(row => ProtectedRegisterNumbers.Contains(row.RegisterNumber)))
        {
            throw new LoadTestCashRegisterCleanupBlockedException(
                "Refusing to delete a protected demo cash register.");
        }

        if (targets.Count == 0)
            return new DevLoadTestCashRegisterCleanupResult(0, 0);

        var registerIds = targets.Select(row => row.Id).ToList();
        return await DeleteRegisterIdsAsync(db, registerIds, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<DevLoadTestCashRegisterCleanupResult> DeleteRegisterIdsAsync(
        AppDbContext db,
        IReadOnlyList<Guid> registerIds,
        CancellationToken cancellationToken)
    {
        if (registerIds.Count == 0)
            return new DevLoadTestCashRegisterCleanupResult(0, 0);

        await EnsureIsolatedAsync(db, registerIds, cancellationToken).ConfigureAwait(false);

        var paymentIds = await IdsAsync(
            db.PaymentDetails.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)),
            row => row.Id,
            cancellationToken).ConfigureAwait(false);
        var receiptIds = await IdsAsync(
            db.Receipts.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)),
            row => row.ReceiptId,
            cancellationToken).ConfigureAwait(false);
        var kitchenOrderIds = await IdsAsync(
            db.KitchenOrders.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)),
            row => row.Id,
            cancellationToken).ConfigureAwait(false);
        var invoiceIds = await IdsAsync(
            db.Invoices.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)),
            row => row.Id,
            cancellationToken).ConfigureAwait(false);
        var historyIds = await IdsAsync(
            db.DepExportHistories.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)),
            row => row.Id,
            cancellationToken).ConfigureAwait(false);

        var deleted = 0;
        deleted += await DeleteChunksAsync(
            receiptIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.ReceiptItems.IgnoreQueryFilters().Where(row => chunk.Contains(row.ReceiptId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteChunksAsync(
            receiptIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.ReceiptTaxLines.IgnoreQueryFilters().Where(row => chunk.Contains(row.ReceiptId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteChunksAsync(
            paymentIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.DeTseSignatures.IgnoreQueryFilters().Where(row => chunk.Contains(row.PaymentDetailsId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteChunksAsync(
            paymentIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.RksvSpecialReceiptFinanzOnlineSubmissions.IgnoreQueryFilters()
                .Where(row => chunk.Contains(row.PaymentId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.RksvSpecialReceiptFinanzOnlineSubmissions.IgnoreQueryFilters()
                .Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteChunksAsync(
            paymentIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.CardPaymentTransactions.IgnoreQueryFilters()
                .Where(row => row.PaymentId != null && chunk.Contains(row.PaymentId.Value)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteChunksAsync(
            paymentIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.VoucherLedgerEntries.IgnoreQueryFilters()
                .Where(row => row.PaymentId != null && chunk.Contains(row.PaymentId.Value)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteChunksAsync(
            receiptIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.VoucherLedgerEntries.IgnoreQueryFilters()
                .Where(row => row.ReceiptId != null && chunk.Contains(row.ReceiptId.Value)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteChunksAsync(
            paymentIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.RksvColdArchiveItems.IgnoreQueryFilters()
                .Where(row => chunk.Contains(row.PaymentDetailId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.RksvColdArchiveItems.IgnoreQueryFilters()
                .Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteChunksAsync(
            invoiceIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.EinvoiceSubmissions.IgnoreQueryFilters()
                .Where(row => chunk.Contains(row.InvoiceId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteChunksAsync(
            kitchenOrderIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.KitchenOrderItems.IgnoreQueryFilters()
                .Where(row => chunk.Contains(row.KitchenOrderId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);

        await NullPaymentLinksAsync(db, registerIds, paymentIds, receiptIds, cancellationToken).ConfigureAwait(false);

        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.Receipts.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.PaymentDetails.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.TseSignatures.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.CashierShifts.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.Monatsbelege.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.Jahresbelege.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.DailyClosings.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.OfflineOrders.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.OfflineTransactions.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.KitchenOrders.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.CashRegisterOpenRequests.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.MonatsbelegAutoRuns.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.DeReceiptSequences.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.ChReceiptSequences.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.EuReceiptSequences.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.ReceiptSequences.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.SignatureChainState.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.CashRegisterTransactions.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.PaymentMethodDefinitions.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.CardPaymentTransactions.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.Invoices.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.FiskalyOperationHistories.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.DepExportHistories.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.DepExportSchedules.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.OfflineIntentCoverageSamples.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.TagesberichtReports.IgnoreQueryFilters().Where(row => chunk.Contains(row.CashRegisterId)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.MonatsberichtReports.IgnoreQueryFilters()
                .Where(row => row.CashRegisterId != null && chunk.Contains(row.CashRegisterId.Value)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.JahresberichtReports.IgnoreQueryFilters()
                .Where(row => row.CashRegisterId != null && chunk.Contains(row.CashRegisterId.Value)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.PeriodenberichtRuns.IgnoreQueryFilters()
                .Where(row => row.CashRegisterId != null && chunk.Contains(row.CashRegisterId.Value)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.RksvAusfallEpisodes.IgnoreQueryFilters()
                .Where(row => row.CashRegisterId != null && chunk.Contains(row.CashRegisterId.Value)), cancellationToken),
            cancellationToken).ConfigureAwait(false);
        deleted += await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.FinanzOnlineErrors.IgnoreQueryFilters()
                .Where(row => row.CashRegisterId != null && chunk.Contains(row.CashRegisterId.Value)), cancellationToken),
            cancellationToken).ConfigureAwait(false);

        await NullOptionalRegisterPointersAsync(db, registerIds, historyIds, cancellationToken).ConfigureAwait(false);

        var deletedRegisters = await DeleteByRegisterAsync(
            registerIds,
            chunk => ExecuteDeleteOrRemoveAsync(db, db.CashRegisters.IgnoreQueryFilters().Where(row => chunk.Contains(row.Id)), cancellationToken),
            cancellationToken).ConfigureAwait(false);

        return new DevLoadTestCashRegisterCleanupResult(deletedRegisters, deleted);
    }

    private static async Task EnsureIsolatedAsync(
        AppDbContext db,
        IReadOnlyList<Guid> registerIds,
        CancellationToken cancellationToken)
    {
        var registerSet = registerIds.ToHashSet();
        var payments = await db.PaymentDetails.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row => registerIds.Contains(row.CashRegisterId))
            .Select(row => new { row.Id, row.OriginalPaymentId, row.OriginalReceiptId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var paymentIdList = payments.Select(row => row.Id).ToList();
        var paymentIds = paymentIdList.ToHashSet();

        var originalPaymentIds = payments
            .Where(row => row.OriginalPaymentId.HasValue)
            .Select(row => row.OriginalPaymentId!.Value)
            .Distinct()
            .ToList();
        if (originalPaymentIds.Count > 0)
        {
            var originals = await db.PaymentDetails.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => originalPaymentIds.Contains(row.Id))
                .Select(row => row.CashRegisterId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (originals.Any(id => !registerSet.Contains(id)))
                throw SharedReference();
        }

        var inboundStorno = paymentIdList.Count == 0
            ? []
            : await db.PaymentDetails.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => row.OriginalPaymentId != null && paymentIdList.Contains(row.OriginalPaymentId.Value))
                .Select(row => row.CashRegisterId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        if (inboundStorno.Any(id => !registerSet.Contains(id)))
            throw SharedReference();

        var targetReceipts = await db.Receipts.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row => registerIds.Contains(row.CashRegisterId))
            .Select(row => new { row.ReceiptId, row.PaymentId, row.SignatureValue })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var receiptIdList = targetReceipts.Select(row => row.ReceiptId).ToList();
        var receiptIds = receiptIdList.ToHashSet();
        var outsidePaymentIds = targetReceipts
            .Where(row => !paymentIds.Contains(row.PaymentId))
            .Select(row => row.PaymentId)
            .Distinct()
            .ToList();
        if (outsidePaymentIds.Count > 0)
        {
            var outsideRegisters = await db.PaymentDetails.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => outsidePaymentIds.Contains(row.Id))
                .Select(row => row.CashRegisterId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (outsideRegisters.Any(id => !registerSet.Contains(id)))
                throw SharedReference();
        }

        if (paymentIdList.Count > 0)
        {
            var receiptRegisters = await db.Receipts.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => paymentIdList.Contains(row.PaymentId))
                .Select(row => row.CashRegisterId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (receiptRegisters.Any(id => !registerSet.Contains(id)))
                throw SharedReference();
        }

        var signatures = targetReceipts
            .Select(row => row.SignatureValue)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (signatures.Count > 0)
        {
            var previousSignatures = await db.Receipts.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => row.PrevSignatureValue != null && signatures.Contains(row.PrevSignatureValue))
                .Select(row => row.CashRegisterId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var sharedReceipt = previousSignatures.Any(id => !registerSet.Contains(id));
            if (sharedReceipt)
                throw SharedReference();
        }

        var chainSignatures = await db.SignatureChainState.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row => registerIds.Contains(row.CashRegisterId) && row.LastSignature != null && row.LastSignature != "")
            .Select(row => row.LastSignature!)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (chainSignatures.Count > 0)
        {
            var chainRegisters = await db.SignatureChainState.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => row.LastSignature != null && chainSignatures.Contains(row.LastSignature))
                .Select(row => row.CashRegisterId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var sharedChain = chainRegisters.Any(id => !registerSet.Contains(id));
            if (sharedChain)
                throw SharedReference();
        }

        if (paymentIds.Count > 0)
        {
            var voucherIds = await db.VoucherLedgerEntries.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => row.PaymentId != null && paymentIdList.Contains(row.PaymentId.Value))
                .Select(row => row.VoucherId)
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (voucherIds.Count > 0)
            {
                var voucherPayments = await db.VoucherLedgerEntries.IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(row => voucherIds.Contains(row.VoucherId) && row.PaymentId != null)
                    .Select(row => row.PaymentId!.Value)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                var sharedVoucher = voucherPayments.Any(id => !paymentIds.Contains(id));
                if (sharedVoucher)
                    throw SharedReference();
            }
        }

        if (receiptIds.Count > 0)
        {
            var receiptLinks = await db.PaymentDetails.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row => row.OriginalReceiptId != null && receiptIdList.Contains(row.OriginalReceiptId.Value))
                .Select(row => row.CashRegisterId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var outsideReceiptLink = receiptLinks.Any(id => !registerSet.Contains(id));
            if (outsideReceiptLink)
                throw SharedReference();
        }
    }

    private static async Task NullPaymentLinksAsync(
        AppDbContext db,
        IReadOnlyList<Guid> registerIds,
        IReadOnlyList<Guid> paymentIds,
        IReadOnlyList<Guid> receiptIds,
        CancellationToken cancellationToken)
    {
        await DeleteByRegisterAsync(
            registerIds,
            chunk => ClearAsync(
                db,
                db.PaymentDetails.IgnoreQueryFilters()
                    .Where(row => chunk.Contains(row.CashRegisterId) && row.OriginalPaymentId != null),
                row => row.OriginalPaymentId = null,
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        await DeleteByRegisterAsync(
            registerIds,
            chunk => ClearAsync(
                db,
                db.PaymentDetails.IgnoreQueryFilters()
                    .Where(row => chunk.Contains(row.CashRegisterId) && row.OriginalReceiptId != null),
                row => row.OriginalReceiptId = null,
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        if (paymentIds.Count > 0)
        {
            await DeleteChunksAsync(
                paymentIds,
                chunk => ClearAsync(
                    db,
                    db.ProductImeis.IgnoreQueryFilters()
                        .Where(row => row.SoldPaymentId != null && chunk.Contains(row.SoldPaymentId.Value)),
                    row => row.SoldPaymentId = null,
                    cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }

        _ = receiptIds;
    }

    private static async Task NullOptionalRegisterPointersAsync(
        AppDbContext db,
        IReadOnlyList<Guid> registerIds,
        IReadOnlyList<Guid> historyIds,
        CancellationToken cancellationToken)
    {
        await DeleteByRegisterAsync(
            registerIds,
            chunk => ClearAsync(
                db,
                db.TseDevices.IgnoreQueryFilters()
                    .Where(row => row.CashRegisterId != null && chunk.Contains(row.CashRegisterId.Value)),
                row => row.CashRegisterId = null,
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        await DeleteByRegisterAsync(
            registerIds,
            chunk => ClearAsync(
                db,
                db.PricingRules.IgnoreQueryFilters()
                    .Where(row => row.CashRegisterId != null && chunk.Contains(row.CashRegisterId.Value)),
                row => row.CashRegisterId = null,
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        await DeleteByRegisterAsync(
            registerIds,
            chunk => ClearAsync(
                db,
                db.Users.IgnoreQueryFilters()
                    .Where(row => row.CashRegisterId != null && chunk.Contains(row.CashRegisterId.Value)),
                row => row.CashRegisterId = null,
                cancellationToken),
            cancellationToken).ConfigureAwait(false);

        var idStrings = registerIds.Select(id => id.ToString()).ToList();
        await DeleteChunksAsync(
            idStrings,
            chunk => ClearAsync(
                db,
                db.UserSettings.IgnoreQueryFilters()
                    .Where(row => row.CashRegisterId != null && chunk.Contains(row.CashRegisterId)),
                row => row.CashRegisterId = null,
                cancellationToken),
            cancellationToken).ConfigureAwait(false);

        if (historyIds.Count > 0)
        {
            await DeleteChunksAsync(
                historyIds,
                chunk => ClearAsync(
                    db,
                    db.DepExportAuditEntries.IgnoreQueryFilters()
                        .Where(row => row.ExportHistoryId != null && chunk.Contains(row.ExportHistoryId.Value)),
                    row => row.ExportHistoryId = null,
                    cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<List<RegisterTarget>> SelectTargetsAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var tenantId = await db.Tenants.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(tenant => tenant.Slug.ToLower() == DevTenantSlug)
            .Select(tenant => (Guid?)tenant.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (tenantId == null)
            return [];

        var rows = await db.CashRegisters.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(register => register.TenantId == tenantId.Value)
            .Where(register =>
                register.RegisterNumber.ToUpper().StartsWith("LT-")
                || register.RegisterNumber.ToUpper().StartsWith("K6-"))
            .Select(register => new RegisterTarget(register.Id, register.RegisterNumber))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Where(row => IsLoadTestRegisterNumber(row.RegisterNumber))
            .OrderBy(row => row.RegisterNumber, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task<DependentCounts> CountDependentsAsync(
        AppDbContext db,
        IReadOnlyList<RegisterTarget> targets,
        CancellationToken cancellationToken)
    {
        var registerIds = targets.Select(row => row.Id).ToList();
        var byRegister = targets.ToDictionary(row => row.Id, _ => 0);

        async Task AddDirectAsync(IQueryable<Guid> registerIdQuery)
        {
            var ids = await registerIdQuery.ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var id in ids)
            {
                if (byRegister.ContainsKey(id))
                    byRegister[id]++;
            }
        }

        await AddDirectAsync(db.PaymentDetails.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.Receipts.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.TseSignatures.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.DailyClosings.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.CashierShifts.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.OfflineOrders.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.OfflineTransactions.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.KitchenOrders.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.CashRegisterOpenRequests.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.MonatsbelegAutoRuns.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.RksvSpecialReceiptFinanzOnlineSubmissions.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.DeReceiptSequences.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.ChReceiptSequences.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.EuReceiptSequences.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.ReceiptSequences.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.SignatureChainState.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.CashRegisterTransactions.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.PaymentMethodDefinitions.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.Invoices.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.Monatsbelege.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.Jahresbelege.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.TagesberichtReports.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.CardPaymentTransactions.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.FiskalyOperationHistories.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.DepExportHistories.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.DepExportSchedules.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.OfflineIntentCoverageSamples.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.RksvColdArchiveItems.IgnoreQueryFilters().Where(row => registerIds.Contains(row.CashRegisterId)).Select(row => row.CashRegisterId)).ConfigureAwait(false);
        await AddDirectAsync(db.MonatsberichtReports.IgnoreQueryFilters().Where(row => row.CashRegisterId != null && registerIds.Contains(row.CashRegisterId.Value)).Select(row => row.CashRegisterId!.Value)).ConfigureAwait(false);
        await AddDirectAsync(db.JahresberichtReports.IgnoreQueryFilters().Where(row => row.CashRegisterId != null && registerIds.Contains(row.CashRegisterId.Value)).Select(row => row.CashRegisterId!.Value)).ConfigureAwait(false);
        await AddDirectAsync(db.PeriodenberichtRuns.IgnoreQueryFilters().Where(row => row.CashRegisterId != null && registerIds.Contains(row.CashRegisterId.Value)).Select(row => row.CashRegisterId!.Value)).ConfigureAwait(false);
        await AddDirectAsync(db.RksvAusfallEpisodes.IgnoreQueryFilters().Where(row => row.CashRegisterId != null && registerIds.Contains(row.CashRegisterId.Value)).Select(row => row.CashRegisterId!.Value)).ConfigureAwait(false);
        await AddDirectAsync(db.FinanzOnlineErrors.IgnoreQueryFilters().Where(row => row.CashRegisterId != null && registerIds.Contains(row.CashRegisterId.Value)).Select(row => row.CashRegisterId!.Value)).ConfigureAwait(false);

        var receipts = await db.Receipts.IgnoreQueryFilters()
            .Where(row => registerIds.Contains(row.CashRegisterId))
            .Select(row => new { row.ReceiptId, row.CashRegisterId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var receiptToRegister = receipts.ToDictionary(row => row.ReceiptId, row => row.CashRegisterId);
        await AddViaParentAsync(
            db.ReceiptItems.IgnoreQueryFilters().Select(row => row.ReceiptId),
            receiptToRegister,
            byRegister,
            cancellationToken).ConfigureAwait(false);
        await AddViaParentAsync(
            db.ReceiptTaxLines.IgnoreQueryFilters().Select(row => row.ReceiptId),
            receiptToRegister,
            byRegister,
            cancellationToken).ConfigureAwait(false);

        var payments = await db.PaymentDetails.IgnoreQueryFilters()
            .Where(row => registerIds.Contains(row.CashRegisterId))
            .Select(row => new { row.Id, row.CashRegisterId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var paymentToRegister = payments.ToDictionary(row => row.Id, row => row.CashRegisterId);
        await AddViaParentAsync(
            db.DeTseSignatures.IgnoreQueryFilters().Select(row => row.PaymentDetailsId),
            paymentToRegister,
            byRegister,
            cancellationToken).ConfigureAwait(false);

        return new DependentCounts(byRegister.Values.Sum(), byRegister);
    }

    private static async Task AddViaParentAsync(
        IQueryable<Guid> childParentIds,
        IReadOnlyDictionary<Guid, Guid> parentToRegister,
        Dictionary<Guid, int> byRegister,
        CancellationToken cancellationToken)
    {
        if (parentToRegister.Count == 0)
            return;

        var parentIds = parentToRegister.Keys.ToList();
        foreach (var chunk in parentIds.Chunk(ChunkSize))
        {
            var ids = chunk.ToList();
            var matches = await childParentIds
                .Where(id => ids.Contains(id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var parentId in matches)
            {
                if (parentToRegister.TryGetValue(parentId, out var registerId) && byRegister.ContainsKey(registerId))
                    byRegister[registerId]++;
            }
        }
    }

    private static async Task<List<Guid>> IdsAsync<T>(
        IQueryable<T> query,
        System.Linq.Expressions.Expression<Func<T, Guid>> selector,
        CancellationToken cancellationToken)
        where T : class
    {
        return await query.Select(selector).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> ExecuteDeleteOrRemoveAsync<T>(
        AppDbContext db,
        IQueryable<T> query,
        CancellationToken cancellationToken)
        where T : class
    {
        if (db.Database.IsRelational())
            return await query.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        var rows = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
            return 0;

        db.RemoveRange(rows);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count;
    }

    private static async Task<int> ClearAsync<T>(
        AppDbContext db,
        IQueryable<T> query,
        Action<T> clear,
        CancellationToken cancellationToken)
        where T : class
    {
        var rows = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
            return 0;

        foreach (var row in rows)
            clear(row);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count;
    }

    private static async Task<int> DeleteByRegisterAsync(
        IReadOnlyList<Guid> registerIds,
        Func<IReadOnlyList<Guid>, Task<int>> deleteChunk,
        CancellationToken cancellationToken)
        => await DeleteChunksAsync(registerIds, deleteChunk, cancellationToken).ConfigureAwait(false);

    private static async Task<int> DeleteChunksAsync<T>(
        IReadOnlyList<T> ids,
        Func<IReadOnlyList<T>, Task<int>> deleteChunk,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return 0;

        var deleted = 0;
        foreach (var chunk in ids.Chunk(ChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            deleted += await deleteChunk(chunk).ConfigureAwait(false);
        }

        return deleted;
    }

    private static LoadTestCashRegisterCleanupBlockedException SharedReference() =>
        new("Load-test cash register cleanup aborted because a non-load-test register shares a fiscal reference.");

    private sealed record RegisterTarget(Guid Id, string RegisterNumber);

    private sealed record DependentCounts(int Total, Dictionary<Guid, int> ByRegister);
}

public sealed record DevLoadTestCashRegisterCleanupPreview(
    int TotalRegisters,
    int TotalDependentRows,
    IReadOnlyList<DevLoadTestCashRegisterCleanupSample> Sample);

public sealed record DevLoadTestCashRegisterCleanupSample(
    string RegisterNumber,
    int DependentRows);

public sealed record DevLoadTestCashRegisterCleanupResult(
    int DeletedRegisters,
    int DeletedDependentRows);

public sealed class DevLoadTestCashRegisterCleanupRequest
{
    public string? Confirmation { get; set; }
}

public sealed class LoadTestCashRegisterCleanupBlockedException : InvalidOperationException
{
    public LoadTestCashRegisterCleanupBlockedException(string message)
        : base(message)
    {
    }
}
