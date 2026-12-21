using System.Globalization;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Rksv;
using KasseAPI_Final.Services.Reports;
using KasseAPI_Final.Services.Rksv;
using KasseAPI_Final.Tenancy;
using KasseAPI_Final.Tse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace KasseAPI_Final.Services;

/// <summary>
/// RKSV-safe receipt reprint: uses persisted receipt number, TSE payload/signature snapshot, and stored QR string only.
/// Special receipts (Sonderbelege) use <see cref="SpecialReceiptPdfService"/> with full RKSV header/QR/footer.
/// </summary>
public sealed class ReceiptPdfService : IReceiptPdfService
{
    /// <summary>Single-line watermark label for logs or future reuse.</summary>
    public const string ReprintWatermarkPrimary = "NACHAUSDRUCK";

    /// <summary>Thermal roll target width (~80 mm ≈ 288 pt at 72 dpi).</summary>
    private const float ThermalRollWidthPoints = 288f;

    private const float PageMarginPoints = 6f;
    private const int MaxItemRows = 8;
    private const int QrFallbackPayloadMaxChars = 100;
    private const int SignaturePreviewMaxChars = 40;
    private const int ProductNameMaxChars = 20;
    private const float QrSizePoints = 160f;

    private readonly AppDbContext _context;
    private readonly IQrImageService _qrService;
    private readonly ISettingsTenantResolver _tenantResolver;
    private readonly ICompanyProfileProvider _companyProfileProvider;
    private readonly IHostEnvironment _hostEnvironment;
    private readonly TseOptions _tseOptions;
    private readonly IConfiguration? _configuration;
    private readonly IRksvEnvironmentService? _rksvEnvironment;
    private readonly ILogger<ReceiptPdfService> _logger;

    static ReceiptPdfService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public ReceiptPdfService(
        AppDbContext context,
        IQrImageService qrService,
        ISettingsTenantResolver tenantResolver,
        ICompanyProfileProvider companyProfileProvider,
        IHostEnvironment hostEnvironment,
        IOptions<TseOptions> tseOptions,
        ILogger<ReceiptPdfService> logger,
        IConfiguration? configuration = null,
        IRksvEnvironmentService? rksvEnvironment = null)
    {
        _context = context;
        _qrService = qrService;
        _tenantResolver = tenantResolver;
        _companyProfileProvider = companyProfileProvider;
        _hostEnvironment = hostEnvironment;
        _tseOptions = tseOptions?.Value ?? new TseOptions();
        _configuration = configuration;
        _rksvEnvironment = rksvEnvironment;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<byte[]> GenerateReprintPdfAsync(Guid paymentId, CancellationToken cancellationToken = default) =>
        GeneratePdfAsync(paymentId, includeReprintWatermark: true, cancellationToken);

    /// <inheritdoc />
    public async Task<byte[]> GeneratePdfAsync(
        Guid paymentId,
        bool includeReprintWatermark = true,
        CancellationToken cancellationToken = default)
    {
        var tenantId = await _tenantResolver.ResolveEffectiveTenantIdAsync(cancellationToken);

        var receipt = await _context.Receipts.AsNoTracking()
            .Include(r => r.Items)
            .Include(r => r.Payment!)
                .ThenInclude(p => p!.CashRegister)
            .Where(r => r.PaymentId == paymentId)
            .Where(r => _context.CashRegisters.ForResolvedTenantScope().Any(cr => cr.Id == r.CashRegisterId && cr.TenantId == tenantId))
            .FirstOrDefaultAsync(cancellationToken);

        if (receipt?.Payment == null)
            throw new KeyNotFoundException($"Receipt for payment {paymentId} was not found.");

        var payment = receipt.Payment;
        var registerLabel = payment.CashRegister?.RegisterNumber ?? payment.CashRegisterId.ToString();
        var unsignedOutage = receipt.IsOutageReceipt || payment.OutageFlag;
        var qrPayload = unsignedOutage
            ? null
            : ResolveQrPayloadForPdf(receipt.QrCodePayload, receipt.SignatureValue, payment.TseSignature);

        byte[]? qrEmbedPng = null;
        string? qrFallbackChunk = null;
        if (!string.IsNullOrEmpty(qrPayload))
        {
            try
            {
                var rawPng = _qrService.GetQrPngFromExactPayload(qrPayload);
                qrEmbedPng = SelectQrPngForEmbedding(rawPng);
                if (qrEmbedPng == null && rawPng is { Length: > 0 })
                {
                    var relaxed = SelectQrPngForEmbedding(_qrService.GenerateQrCodeImage(qrPayload));
                    if (relaxed != null)
                        qrEmbedPng = relaxed;
                }

                if (qrEmbedPng == null)
                {
                    var machineOnly = MachineCodeForQr(receipt.SignatureValue)
                        ?? MachineCodeForQr(payment.TseSignature);
                    if (!string.IsNullOrEmpty(machineOnly)
                        && !string.Equals(machineOnly, qrPayload, StringComparison.Ordinal))
                    {
                        qrEmbedPng = SelectQrPngForEmbedding(_qrService.GetQrPngFromExactPayload(machineOnly));
                    }
                }

                if (qrEmbedPng == null)
                {
                    if (rawPng is { Length: > 0 })
                    {
                        _logger.LogWarning(
                            "QR bytes are not a valid PNG for PDF embedding (payment {PaymentId}, {ByteLen} bytes)",
                            paymentId,
                            rawPng.Length);
                    }
                    else
                    {
                        _logger.LogWarning(
                            "QR PNG encoding returned empty for reprint (payment {PaymentId}, payload length {Len})",
                            paymentId,
                            qrPayload.Length);
                    }

                    qrFallbackChunk = BuildQrFallbackText(qrPayload);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "QR generation failed for reprint PDF (payment {PaymentId}); using text fallback", paymentId);
                qrFallbackChunk = BuildQrFallbackText(qrPayload);
            }
        }

        var paymentMethodLabel = FormatPaymentMethod(payment.PaymentMethodRaw);
        var specialKind = payment.RksvSpecialReceiptKind?.Trim();

        if (!string.IsNullOrEmpty(specialKind))
        {
            var liveProfile = await _companyProfileProvider.GetCompanyProfileAsync(cancellationToken)
                .ConfigureAwait(false);
            var (companyName, companyAddress, companyVatId) =
                CompanyProfileMapper.ResolveForDisplay(payment, liveProfile);
            var fiscal = FiscalEnvironmentResolver.Resolve(
                _hostEnvironment,
                _tseOptions,
                _configuration,
                rksvEnvironment: _rksvEnvironment);
            var tseSignature = !string.IsNullOrWhiteSpace(payment.TseSignature)
                ? payment.TseSignature
                : receipt.SignatureValue;

            var periodSales = await TryLoadPeriodSalesAsync(payment, specialKind, cancellationToken)
                .ConfigureAwait(false);

            var pdfData = new SpecialReceiptPdfData
            {
                TenantId = tenantId,
                CompanyName = companyName,
                CompanyAddress = companyAddress,
                CompanyVatId = companyVatId,
                ReceiptType = GetSpecialReceiptDisplayName(specialKind),
                CashRegisterId = payment.CashRegisterId.ToString("N"),
                RegisterNumber = payment.CashRegister?.RegisterNumber ?? registerLabel,
                ReceiptNumber = receipt.ReceiptNumber,
                IssuedAt = payment.TseTimestamp != default ? payment.TseTimestamp : receipt.IssuedAt,
                TotalAmount = payment.TotalAmount,
                PaymentMethod = paymentMethodLabel,
                TseSignature = tseSignature,
                TseSignatureTimestamp = FormatAustriaLocal(payment.TseTimestamp),
                QrContent = qrPayload ?? string.Empty,
                RksvFooterLabel = fiscal.RksvFooterLabel.Contains("DEMO", StringComparison.OrdinalIgnoreCase)
                    ? ReceiptService.DemoRksvFooterLabel
                    : ReceiptService.ProductionRksvFooterLabel,
                IncludeReprintWatermark = includeReprintWatermark,
                PeriodSales = periodSales,
            };

            if (string.Equals(specialKind, RksvSpecialReceiptKinds.Monatsbeleg, StringComparison.Ordinal))
                return MonatsbelegPdfGenerator.Generate(pdfData, qrEmbedPng, qrFallbackChunk);

            return SpecialReceiptPdfService.Generate(pdfData, qrEmbedPng, qrFallbackChunk);
        }

        var deAt = CultureInfo.GetCultureInfo("de-AT");
        var inv = CultureInfo.InvariantCulture;
        var belegZeit = FormatAustriaLocal(payment.TseTimestamp);

        var orderedItems = receipt.Items
            .OrderBy(i => i.ParentItemId == null ? 0 : 1)
            .ThenBy(i => i.ProductName)
            .ThenBy(i => i.ItemId)
            .ToList();

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.ContinuousSize(ThermalRollWidthPoints);
                page.MarginHorizontal(PageMarginPoints);
                page.MarginVertical(PageMarginPoints);
                page.DefaultTextStyle(x => x.FontSize(9).FontFamily("Courier New"));

                page.Content().Column(column =>
                {
                    column.Spacing(2);

                    if (includeReprintWatermark)
                    {
                        column.Item().AlignCenter().Text(ReprintWatermarkPrimary)
                            .FontSize(8).Italic().FontColor(Colors.Grey.Darken2);
                        column.Item().AlignCenter().Text("(kein Original)")
                            .FontSize(7).Italic().FontColor(Colors.Grey.Darken2);
                        column.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Medium);
                    }

                    column.Spacing(3);

                    column.Item().Text(registerLabel);
                    column.Item().Text($"Nr: {receipt.ReceiptNumber}");
                    column.Item().Text(belegZeit);

                    column.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Medium);

                    if (orderedItems.Count > 0)
                    {
                        column.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn(2);
                                columns.ConstantColumn(36);
                                columns.ConstantColumn(44);
                            });

                            table.Header(header =>
                            {
                                header.Cell().Element(CellHeader).Text("Artikel");
                                header.Cell().Element(CellHeader).AlignRight().Text("Menge");
                                header.Cell().Element(CellHeader).AlignRight().Text("€");
                            });

                            foreach (var item in orderedItems.Take(MaxItemRows))
                            {
                                var name = Ellipsize(item.ProductName, ProductNameMaxChars);
                                table.Cell().Text(name);
                                table.Cell().AlignRight().Text(item.Quantity.ToString(inv));
                                table.Cell().AlignRight().Text(item.TotalPrice.ToString("F2", deAt));
                            }

                            if (orderedItems.Count > MaxItemRows)
                            {
                                table.Cell().ColumnSpan(3).Text($"(+ {orderedItems.Count - MaxItemRows} weitere Artikel)")
                                    .FontSize(7).Italic();
                            }
                        });

                        column.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Medium);
                    }

                    column.Item().AlignRight().Text($"Gesamt: {payment.TotalAmount.ToString("F2", deAt)} €").SemiBold();
                    column.Item().AlignRight().Text($"Zahlung: {paymentMethodLabel}");

                    column.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Medium);

                    if (qrEmbedPng != null)
                    {
                        column.Item().AlignCenter()
                            .Width(QrSizePoints)
                            .Height(QrSizePoints)
                            .Image(qrEmbedPng)
                            .FitArea();
                    }
                    else if (!string.IsNullOrEmpty(qrFallbackChunk))
                    {
                        column.Item().AlignCenter().Text("[QR-Daten]").FontSize(7).FontColor(Colors.Grey.Darken2);
                        foreach (var line in ChunkForThermal(qrFallbackChunk, 26))
                            column.Item().AlignCenter().Text(line).FontSize(5).FontColor(Colors.Grey.Darken1);
                    }

                    if (unsignedOutage)
                    {
                        column.Item().AlignCenter().Text(RksvOutageCodes.ReceiptNoticeDe)
                            .FontSize(8).SemiBold();
                    }
                    else
                    {
                        var sigPreview = TruncateSignature(payment.TseSignature, SignaturePreviewMaxChars);
                        column.Item().Text($"Sig: {sigPreview}").FontSize(6).FontColor(Colors.Grey.Darken2);
                    }
                });
            });
        }).GeneratePdf();
    }

    private async Task<PeriodSalesSummary?> TryLoadPeriodSalesAsync(
        PaymentDetails payment,
        string specialKind,
        CancellationToken cancellationToken)
    {
        if (payment.CashRegisterId == Guid.Empty)
            return null;

        if (string.Equals(specialKind, RksvSpecialReceiptKinds.Monatsbeleg, StringComparison.Ordinal)
            && payment.RksvSpecialReceiptYear is int year
            && payment.RksvSpecialReceiptMonth is int month
            && month is >= 1 and <= 12)
        {
            var (fromUtc, toUtc) = RksvClosingPeriodHelper.MonthUtcRange(year, month);
            return await PeriodSalesSummaryAggregator.AggregateAsync(
                    _context,
                    payment.CashRegisterId,
                    fromUtc,
                    toUtc,
                    PeriodSalesSummaryAggregator.MonthLabel(year, month),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        if (string.Equals(specialKind, RksvSpecialReceiptKinds.Jahresbeleg, StringComparison.Ordinal)
            && payment.RksvSpecialReceiptYear is int reportYear)
        {
            var (fromUtc, toUtc) = RksvClosingPeriodHelper.YearUtcRange(reportYear);
            return await PeriodSalesSummaryAggregator.AggregateAsync(
                    _context,
                    payment.CashRegisterId,
                    fromUtc,
                    toUtc,
                    PeriodSalesSummaryAggregator.YearLabel(reportYear),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>
    /// Prefer a freshly built RKSV §9 QR from the stored compact JWS (same rule as receipt printing).
    /// Fall back to the persisted payload, then to a machine code already stored as <c>_R1-AT…</c>.
    /// </summary>
    internal static string? ResolveQrPayloadForPdf(string? storedPayload, string? signatureValue, string? tseSignature)
    {
        var fromSignature = RksvReceiptQrPayloadBuilder.BuildFromCompactJwsOrNull(signatureValue)
            ?? RksvReceiptQrPayloadBuilder.BuildFromCompactJwsOrNull(tseSignature);
        if (!string.IsNullOrEmpty(fromSignature))
            return fromSignature;

        var stored = storedPayload?.Trim();
        if (!string.IsNullOrEmpty(stored))
            return stored;

        return MachineCodeForQr(signatureValue) ?? MachineCodeForQr(tseSignature);
    }

    private static string? MachineCodeForQr(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        if (trimmed.StartsWith("_R1-AT", StringComparison.Ordinal))
            return trimmed;

        return SignaturePipeline.TryGetMachineCodeFromCompactJws(trimmed, out var machineCode)
            && !string.IsNullOrEmpty(machineCode)
            ? machineCode
            : null;
    }

    private static byte[]? SelectQrPngForEmbedding(byte[]? png) =>
        png is { Length: >= 8 } && HasPngSignature(png) ? png : null;

    private static bool HasPngSignature(ReadOnlySpan<byte> data) =>
        data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47
        && data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A;

    private static string BuildQrFallbackText(string payload)
    {
        if (payload.Length <= QrFallbackPayloadMaxChars)
            return payload;
        return string.Concat(payload.AsSpan(0, QrFallbackPayloadMaxChars), "...");
    }

    private static IEnumerable<string> ChunkForThermal(string text, int chunkLen)
    {
        if (string.IsNullOrEmpty(text) || chunkLen <= 0)
            yield break;

        for (var i = 0; i < text.Length; i += chunkLen)
        {
            var len = Math.Min(chunkLen, text.Length - i);
            yield return text.Substring(i, len);
        }
    }

    private static string Ellipsize(string value, int maxChars)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        if (value.Length <= maxChars)
            return value;
        if (maxChars <= 3)
            return value[..maxChars];
        return string.Concat(value.AsSpan(0, maxChars - 3), "...");
    }

    private static string GetSpecialReceiptDisplayName(string kind) =>
        kind switch
        {
            RksvSpecialReceiptKinds.Nullbeleg => "Nullbeleg",
            RksvSpecialReceiptKinds.Startbeleg => "Startbeleg",
            RksvSpecialReceiptKinds.Monatsbeleg => "Monatsbeleg",
            RksvSpecialReceiptKinds.Jahresbeleg => "Jahresbeleg",
            RksvSpecialReceiptKinds.Schlussbeleg => "Schlussbeleg",
            _ => kind
        };

    private static IContainer CellHeader(IContainer c) =>
        c.DefaultTextStyle(x => x.SemiBold().FontSize(8)).PaddingVertical(1);

    private static string FormatAustriaLocal(DateTime value)
    {
        try
        {
            var tzId = OperatingSystem.IsWindows() ? "W. Europe Standard Time" : "Europe/Vienna";
            var tz = TimeZoneInfo.FindSystemTimeZoneById(tzId);
            var utc = value.Kind == DateTimeKind.Utc
                ? value
                : DateTime.SpecifyKind(value, DateTimeKind.Utc);
            var local = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
            return local.ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.GetCultureInfo("de-AT"));
        }
        catch
        {
            return value.ToUniversalTime().ToString("dd.MM.yyyy HH:mm:ss' UTC'", CultureInfo.InvariantCulture);
        }
    }

    private static string FormatPaymentMethod(string raw)
    {
        if (int.TryParse(raw, out var methodInt) && Enum.IsDefined(typeof(PaymentMethod), methodInt))
            return ((PaymentMethod)methodInt).ToString();
        return string.IsNullOrWhiteSpace(raw) ? "—" : raw;
    }

    private static string TruncateSignature(string? signature, int maxChars)
    {
        if (string.IsNullOrEmpty(signature))
            return "keine Signatur";
        if (signature.Length <= maxChars)
            return signature;
        if (maxChars <= 3)
            return signature[..maxChars];
        return string.Concat(signature.AsSpan(0, maxChars - 3), "...");
    }
}
