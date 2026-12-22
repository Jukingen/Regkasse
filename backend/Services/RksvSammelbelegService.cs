using System.Globalization;
using System.Text.Json;
using KasseAPI_Final.Constants;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs;
using KasseAPI_Final.Fiscal;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.Countries;
using KasseAPI_Final.Services.Countries.Strategies;
using KasseAPI_Final.Tenancy;
using KasseAPI_Final.Tse;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services;

/// <summary>
/// RKSV Sammelbeleg: one signed receipt for the gross turnover of unsigned outage receipts.
/// Does not use <see cref="PaymentService"/> and does not change how those outage rows were stored.
/// </summary>
public sealed class RksvSammelbelegService : IRksvSammelbelegService
{
    private readonly AppDbContext _db;
    private readonly ITseService _tseService;
    private readonly IReceiptSequenceService _receiptSequence;
    private readonly IReceiptService _receiptService;
    private readonly ISettingsTenantResolver _tenantResolver;
    private readonly ICompanyProfileProvider _companyProfileProvider;
    private readonly ICountryStrategyContext _countryStrategyContext;
    private readonly IInvoiceStrategyResolver _invoiceStrategyResolver;
    private readonly ILogger<RksvSammelbelegService> _logger;

    public RksvSammelbelegService(
        AppDbContext db,
        ITseService tseService,
        IReceiptSequenceService receiptSequence,
        IReceiptService receiptService,
        ISettingsTenantResolver tenantResolver,
        ICompanyProfileProvider companyProfileProvider,
        ILogger<RksvSammelbelegService> logger,
        ICountryStrategyContext? countryStrategyContext = null,
        IInvoiceStrategyResolver? invoiceStrategyResolver = null,
        ICountryProfileRegistry? countryProfileRegistry = null)
    {
        _db = db;
        _tseService = tseService;
        _receiptSequence = receiptSequence;
        _receiptService = receiptService;
        _tenantResolver = tenantResolver;
        _companyProfileProvider = companyProfileProvider;
        _logger = logger;
        var registry = countryProfileRegistry ?? new CountryProfileRegistry();
        _countryStrategyContext = countryStrategyContext
            ?? new CountryStrategyContext(_db, registry, _tenantResolver);
        _invoiceStrategyResolver = invoiceStrategyResolver
            ?? CountryStrategyWiring.CreateInvoiceResolver(receipts: _receiptService);
    }

    public async Task<IReadOnlyList<SammelbelegPreviewDto>> ListForRegisterAsync(
        Guid cashRegisterId,
        CancellationToken cancellationToken = default)
    {
        var tenantId = await _tenantResolver.ResolveEffectiveTenantIdAsync(cancellationToken).ConfigureAwait(false);
        var episodes = await _db.RksvAusfallEpisodes.AsNoTracking()
            .Where(e =>
                e.TenantId == tenantId
                && e.OperationKind == RksvAusfallOperationKinds.Ausfall
                && (e.CashRegisterId == cashRegisterId
                    || (e.CashRegisterId == null && e.EpisodeType == RksvAusfallEpisodeTypes.Scu)))
            .OrderByDescending(e => e.CreatedAtUtc)
            .Take(50)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var items = new List<SammelbelegPreviewDto>(episodes.Count);
        foreach (var episode in episodes)
        {
            var preview = await BuildPreviewAsync(episode, cashRegisterId, cancellationToken).ConfigureAwait(false);
            if (preview.OutageReceiptCount == 0 && preview.SammelbelegPaymentId == null)
                continue;
            items.Add(preview);
        }

        return items;
    }

    public async Task CreateForRecoveryAsync(
        Guid tenantId,
        Guid? cashRegisterId,
        Guid? relatedAusfallEpisodeId,
        string actorUserId,
        CancellationToken cancellationToken = default)
    {
        var rows = await _db.RksvAusfallEpisodes
            .AsNoTracking()
            .Where(e =>
                e.TenantId == tenantId
                && e.IsActiveOutage
                && e.OperationKind == RksvAusfallOperationKinds.Ausfall)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var row in rows)
        {
            var matchesRelated = relatedAusfallEpisodeId.HasValue && row.Id == relatedAusfallEpisodeId;
            var matchesRegister = cashRegisterId.HasValue && row.CashRegisterId == cashRegisterId;
            var matchesUnscoped = !cashRegisterId.HasValue && row.CashRegisterId == null;
            if (!matchesRelated && !matchesRegister && !matchesUnscoped)
                continue;

            if (row.CashRegisterId is Guid fixedRegister)
            {
                await CreateAsync(row.Id, fixedRegister, actorUserId, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var registers = await UncoveredRegisterIdsAsync(row, cancellationToken)
                .ConfigureAwait(false);
            foreach (var registerId in registers)
                await CreateAsync(row.Id, registerId, actorUserId, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<CreateSammelbelegResponse> CreateAsync(
        Guid episodeId,
        Guid cashRegisterId,
        string actorUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(actorUserId))
            throw new ArgumentException("Actor user id is required.", nameof(actorUserId));

        var countryBinding = await EnsureAustriaAsync(cancellationToken).ConfigureAwait(false);
        var tenantId = await _tenantResolver.ResolveEffectiveTenantIdAsync(cancellationToken).ConfigureAwait(false);
        var episode = await _db.RksvAusfallEpisodes
            .FirstOrDefaultAsync(e => e.Id == episodeId && e.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("Ausfall episode not found.");

        if (!string.Equals(episode.OperationKind, RksvAusfallOperationKinds.Ausfall, StringComparison.Ordinal))
            throw new InvalidOperationException("Sammelbeleg can only be created for an Ausfall episode.");

        if (episode.CashRegisterId is Guid episodeRegister && episodeRegister != cashRegisterId)
            throw new InvalidOperationException("Cash register does not match the Ausfall episode.");

        var existing = await FindExistingAsync(episode.Id, cashRegisterId, cancellationToken).ConfigureAwait(false);
        if (existing != null)
        {
            return new CreateSammelbelegResponse
            {
                Created = false,
                EpisodeId = episode.Id,
                CashRegisterId = cashRegisterId,
                PaymentId = existing.Id,
                ReceiptNumber = existing.ReceiptNumber,
                GrossTotal = existing.TotalAmount,
                TaxTotal = existing.TaxAmount,
                OutageReceiptCount = await CountCoveredAsync(existing.Id, cancellationToken).ConfigureAwait(false),
            };
        }

        var companyProfile = await _companyProfileProvider.GetCompanyProfileAsync(cancellationToken).ConfigureAwait(false);
        var register = await _db.CashRegisters.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == cashRegisterId && r.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("Cash register not found for the current tenant.");

        var guest = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == WalkInCustomerConstants.GuestCustomerId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("Guest customer is not available; cannot create Sammelbeleg.");

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var uncovered = await LoadUncoveredAsync(episode, cashRegisterId, cancellationToken).ConfigureAwait(false);
            if (uncovered.Count == 0)
            {
                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                return new CreateSammelbelegResponse
                {
                    Created = false,
                    EpisodeId = episode.Id,
                    CashRegisterId = cashRegisterId,
                };
            }

            var gross = uncovered.Sum(p => p.TotalAmount);
            var tax = uncovered.Sum(p => p.TaxAmount);
            var taxDetails = SumTaxDetails(uncovered.Select(p => p.TaxDetails));
            var taxJson = JsonSerializer.Serialize(taxDetails);
            var signingTaxJson = RksvTaxSetMapper.SerializeSigningTaxDetailsFromPaymentItemDocuments(
                uncovered.Select(p => p.PaymentItems));
            if (signingTaxJson == "{}")
                signingTaxJson = taxJson;
            var issuedAtUtc = DateTime.UtcNow;
            var receiptNumber = await _receiptSequence.AllocateNextBelegNrInTransactionAsync(
                    tx,
                    cashRegisterId,
                    register.RegisterNumber,
                    issuedAtUtc)
                .ConfigureAwait(false);

            var sig = await FiscalTseSigning.SignAsync(
                    _tseService,
                    new FiscalSigningRequest(
                        cashRegisterId,
                        receiptNumber,
                        gross,
                        register.RegisterNumber,
                        PrevSignatureValue: null,
                        Timestamp: issuedAtUtc,
                        TaxDetailsJson: signingTaxJson,
                        DbTransaction: tx))
                .ConfigureAwait(false);

            var paymentId = Guid.NewGuid();
            var payment = new PaymentDetails
            {
                Id = paymentId,
                CustomerId = guest.Id,
                CustomerName = guest.Name,
                TableNumber = 0,
                CashierId = actorUserId,
                TotalAmount = gross,
                TaxAmount = tax,
                PaymentMethodRaw = ((int)PaymentMethod.Cash).ToString(CultureInfo.InvariantCulture),
                Steuernummer = companyProfile.TaxNumber,
                CashRegisterId = cashRegisterId,
                Notes = Truncate($"Sammelbeleg Ausfall {episode.Id:D}"),
                TseSignature = sig.CompactJws,
                PrevSignatureValueUsed = sig.PrevSignatureValueUsed,
                CertificateThumbprint = sig.CertificateThumbprint,
                TseTimestamp = issuedAtUtc,
                TaxDetails = JsonDocument.Parse(taxJson),
                PaymentItems = JsonDocument.Parse("[]"),
                ReceiptNumber = receiptNumber,
                IsPrinted = false,
                OutageFlag = false,
                RksvSpecialReceiptKind = RksvSpecialReceiptKinds.Sammelbeleg,
                RksvAusfallEpisodeId = episode.Id,
                CreatedAt = issuedAtUtc,
                CreatedBy = actorUserId,
                IsActive = true,
            };
            CompanyProfileMapper.ApplySnapshot(payment, companyProfile);

            var companyAddress = payment.CompanyAddress
                ?? $"{companyProfile.Street}, {companyProfile.ZipCode} {companyProfile.City}";
            var invoice = new Invoice
            {
                Id = Guid.NewGuid(),
                SourcePaymentId = paymentId,
                InvoiceNumber = receiptNumber,
                InvoiceDate = issuedAtUtc,
                DueDate = issuedAtUtc,
                Status = InvoiceStatus.Paid,
                Subtotal = gross - tax,
                TaxAmount = tax,
                TotalAmount = gross,
                PaidAmount = gross,
                RemainingAmount = 0m,
                CustomerName = guest.Name,
                CustomerTaxNumber = payment.Steuernummer,
                CompanyName = payment.CompanyName ?? companyProfile.CompanyName,
                CompanyTaxNumber = payment.Steuernummer,
                CompanyAddress = companyAddress,
                TseSignature = payment.TseSignature,
                KassenId = register.RegisterNumber,
                TseTimestamp = payment.TseTimestamp,
                CashRegisterId = cashRegisterId,
                PaymentMethod = PaymentMethod.Cash,
                PaymentDate = issuedAtUtc,
                InvoiceItems = JsonDocument.Parse("[]"),
                TaxDetails = JsonDocument.Parse(taxJson),
                CreatedAt = DateTime.UtcNow,
                IsActive = true,
            };
            FiscalDocumentCountryStamp.Apply(payment, countryBinding);
            FiscalDocumentCountryStamp.CopyFromPayment(invoice, payment, countryBinding);

            foreach (var sale in uncovered)
                sale.CoveredBySammelbelegPaymentId = paymentId;

            if (episode.CashRegisterId == null || episode.CashRegisterId == cashRegisterId)
                episode.SammelbelegPaymentId = paymentId;

            _db.PaymentDetails.Add(payment);
            _db.Invoices.Add(invoice);
            await _receiptService.AddReceiptFromPaymentToContextAsync(payment).ConfigureAwait(false);
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

            _logger.LogInformation(
                "Sammelbeleg created PaymentId={PaymentId} ReceiptNumber={ReceiptNumber} EpisodeId={EpisodeId} Gross={Gross} OutageReceipts={Count}",
                paymentId,
                receiptNumber,
                episode.Id,
                gross,
                uncovered.Count);

            return new CreateSammelbelegResponse
            {
                Created = true,
                EpisodeId = episode.Id,
                CashRegisterId = cashRegisterId,
                PaymentId = paymentId,
                ReceiptNumber = receiptNumber,
                GrossTotal = gross,
                TaxTotal = tax,
                OutageReceiptCount = uncovered.Count,
            };
        }
        catch
        {
            await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    private async Task<SammelbelegPreviewDto> BuildPreviewAsync(
        RksvAusfallEpisode episode,
        Guid cashRegisterId,
        CancellationToken cancellationToken)
    {
        var existing = await FindExistingAsync(episode.Id, cashRegisterId, cancellationToken).ConfigureAwait(false);
        if (existing != null)
        {
            var covered = await CountCoveredAsync(existing.Id, cancellationToken).ConfigureAwait(false);
            return new SammelbelegPreviewDto
            {
                EpisodeId = episode.Id,
                CashRegisterId = cashRegisterId,
                BeginnUtc = episode.BeginnUtc,
                IsActiveOutage = episode.IsActiveOutage,
                OutageReceiptCount = covered,
                GrossTotal = existing.TotalAmount,
                TaxTotal = existing.TaxAmount,
                SammelbelegPaymentId = existing.Id,
                SammelbelegReceiptNumber = existing.ReceiptNumber,
                CanCreate = false,
            };
        }

        var uncovered = await LoadUncoveredAsync(episode, cashRegisterId, cancellationToken).ConfigureAwait(false);
        return new SammelbelegPreviewDto
        {
            EpisodeId = episode.Id,
            CashRegisterId = cashRegisterId,
            BeginnUtc = episode.BeginnUtc,
            IsActiveOutage = episode.IsActiveOutage,
            OutageReceiptCount = uncovered.Count,
            GrossTotal = uncovered.Sum(p => p.TotalAmount),
            TaxTotal = uncovered.Sum(p => p.TaxAmount),
            CanCreate = uncovered.Count > 0,
        };
    }

    private async Task<List<Guid>> UncoveredRegisterIdsAsync(
        RksvAusfallEpisode episode,
        CancellationToken cancellationToken)
    {
        var fromUtc = FromUtc(episode);
        return await OutagePaymentQuery(fromUtc)
            .Where(p => p.CoveredBySammelbelegPaymentId == null)
            .Select(p => p.CashRegisterId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<PaymentDetails?> FindExistingAsync(
        Guid episodeId,
        Guid cashRegisterId,
        CancellationToken cancellationToken) =>
        await _db.PaymentDetails
            .AsNoTracking()
            .Where(p =>
                p.RksvAusfallEpisodeId == episodeId
                && p.CashRegisterId == cashRegisterId
                && p.RksvSpecialReceiptKind == RksvSpecialReceiptKinds.Sammelbeleg
                && p.IsActive)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    private Task<int> CountCoveredAsync(Guid sammelbelegPaymentId, CancellationToken cancellationToken) =>
        _db.PaymentDetails.AsNoTracking()
            .CountAsync(p => p.CoveredBySammelbelegPaymentId == sammelbelegPaymentId, cancellationToken);

    private async Task<List<PaymentDetails>> LoadUncoveredAsync(
        RksvAusfallEpisode episode,
        Guid cashRegisterId,
        CancellationToken cancellationToken)
    {
        var fromUtc = FromUtc(episode);
        var candidates = await OutagePaymentQuery(fromUtc)
            .Where(p => p.CashRegisterId == cashRegisterId && p.CoveredBySammelbelegPaymentId == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (candidates.Count == 0)
            return candidates;

        var ids = candidates.Select(p => p.Id).ToList();
        var receiptIds = await _db.Receipts.AsNoTracking()
            .Where(r => ids.Contains(r.PaymentId) && r.IsOutageReceipt)
            .Select(r => r.PaymentId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var allowed = receiptIds.ToHashSet();
        return candidates.Where(p => allowed.Contains(p.Id)).ToList();
    }

    private IQueryable<PaymentDetails> OutagePaymentQuery(DateTime fromUtc) =>
        _db.PaymentDetails.Where(p =>
            p.OutageFlag
            && p.IsActive
            && p.RksvSpecialReceiptKind == null
            && p.CreatedAt >= fromUtc);

    private static DateTime FromUtc(RksvAusfallEpisode episode) =>
        (episode.BeginnUtc ?? episode.CreatedAtUtc).UtcDateTime;

    private static Dictionary<string, decimal> SumTaxDetails(IEnumerable<JsonDocument> documents)
    {
        var sum = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var document in documents)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                continue;
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!property.Value.TryGetDecimal(out var amount))
                    continue;
                sum[property.Name] = sum.TryGetValue(property.Name, out var current) ? current + amount : amount;
            }
        }

        return sum;
    }

    private async Task<CountryStrategyBinding> EnsureAustriaAsync(CancellationToken cancellationToken)
    {
        var binding = await _countryStrategyContext.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!CountryPaymentTaxLineMapper.IsAustria(binding.Profile))
        {
            throw new InvalidOperationException(
                $"Sammelbeleg is Austria-only. Country {binding.Profile.Code} uses a different fiscal system.");
        }

        var strategy = _invoiceStrategyResolver.Resolve(binding.Profile, binding.VatRegime);
        _ = strategy.GetMandatoryDisclosures(binding.Settings, customer: null);
        return binding;
    }

    private static string Truncate(string value) =>
        value.Length <= 500 ? value : value[..500];
}
