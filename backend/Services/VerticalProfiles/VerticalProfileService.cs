using System.Text.Json;
using System.Text.Json.Nodes;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.Caching;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.VerticalProfiles;

public interface IVerticalProfileService
{
    Task<IReadOnlyList<VerticalProfileDto>> ListActiveAsync(CancellationToken cancellationToken = default);

    Task<VerticalProfileDto?> GetActiveAsync(
        string profileId,
        CancellationToken cancellationToken = default);

    Task<EffectiveVerticalProfileDto?> GetForAdminTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<EffectiveVerticalProfileDto?> GetForCurrentTenantAsync(
        CancellationToken cancellationToken = default);

    Task<(EffectiveVerticalProfileDto? Profile, VerticalProfileUpdateError? Error)> UpdateTenantAsync(
        Guid tenantId,
        UpdateTenantVerticalProfileRequest request,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts historical rows the target profile would hide. Does not read or write fiscal documents.
    /// </summary>
    Task<(TenantProfileImpactDto? Impact, VerticalProfileUpdateError? Error)> GetProfileImpactAsync(
        Guid tenantId,
        string targetProfileId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Patches cashier flags, cart side, hidden categories, quick-cash amounts, category order, table labels, pinned products, and tip settings on the ambient tenant override.
    /// Other override keys stay.
    /// </summary>
    Task<(PosUiConfigDto? Config, VerticalProfileUpdateError? Error)> UpdatePosUiForCurrentTenantAsync(
        bool storno,
        bool voucher,
        string cartPosition,
        string actorUserId,
        string actorRole,
        IReadOnlyList<string>? hiddenCategories = null,
        IReadOnlyList<decimal>? quickCashButtons = null,
        IReadOnlyList<string>? categoryOrder = null,
        int tableCount = PosChromeKeys.DefaultTableCount,
        IReadOnlyList<string>? tableNames = null,
        IReadOnlyList<string>? favoriteProductIds = null,
        bool tips = false,
        IReadOnlyList<decimal>? tipOptions = null,
        CancellationToken cancellationToken = default);
}

public sealed record PosUiConfigDto(
    bool Storno,
    bool Voucher,
    string CartPosition,
    IReadOnlyList<string> HiddenCategories,
    IReadOnlyList<decimal> QuickCashButtons,
    IReadOnlyList<string> CategoryOrder,
    int TableCount,
    IReadOnlyList<string> TableNames,
    IReadOnlyList<string> FavoriteProductIds,
    bool Tips,
    IReadOnlyList<decimal> TipOptions);

public static class PosUiConfigMapper
{
    public static PosUiConfigDto FromEffective(EffectiveVerticalProfileDto profile)
    {
        var cart = PosChromeKeys.Left;
        IReadOnlyList<string> hidden = Array.Empty<string>();
        IReadOnlyList<decimal> quickCash = PosChromeKeys.DefaultQuickCashButtons;
        IReadOnlyList<string> categoryOrder = Array.Empty<string>();
        var tableCount = PosChromeKeys.DefaultTableCount;
        IReadOnlyList<string> tableNames = Array.Empty<string>();
        IReadOnlyList<string> favorites = Array.Empty<string>();
        IReadOnlyList<decimal> tipOptions = PosChromeKeys.DefaultTipOptions;
        if (profile.PosChrome.ValueKind == JsonValueKind.Object)
        {
            if (profile.PosChrome.TryGetProperty(PosChromeKeys.CartPosition, out var position)
                && string.Equals(position.GetString(), PosChromeKeys.Right, StringComparison.Ordinal))
            {
                cart = PosChromeKeys.Right;
            }

            hidden = ReadStringArray(profile.PosChrome, PosChromeKeys.HiddenCategories);
            var amounts = ReadDecimalArray(profile.PosChrome, PosChromeKeys.QuickCashButtons);
            if (amounts.Count > 0)
                quickCash = amounts;
            categoryOrder = ReadStringArray(profile.PosChrome, PosChromeKeys.CategoryOrder)
                .Where(token => token.Length <= PosChromeKeys.MaxCategoryOrderTokenLength)
                .Take(PosChromeKeys.MaxCategoryOrder)
                .ToArray();
            if (profile.PosChrome.TryGetProperty(PosChromeKeys.TableCount, out var countValue)
                && countValue.TryGetInt32(out var count)
                && count is >= PosChromeKeys.MinTableCount and <= PosChromeKeys.MaxTableCount)
            {
                tableCount = count;
            }

            tableNames = ReadOrderedNames(profile.PosChrome, PosChromeKeys.TableNames, tableCount);
            favorites = ReadStringArray(profile.PosChrome, PosChromeKeys.FavoriteProductIds)
                .Where(id => id.Length <= PosChromeKeys.MaxFavoriteProductIdLength)
                .Take(PosChromeKeys.MaxFavoriteProducts)
                .ToArray();
            var percents = ReadDecimalArray(profile.PosChrome, PosChromeKeys.TipOptions);
            if (percents.Count > 0)
                tipOptions = percents;
        }

        return new PosUiConfigDto(
            PosUiFeatureGate.IsEnabled(profile, PosUiFeatureKeys.Storno),
            PosUiFeatureGate.IsEnabled(profile, PosUiFeatureKeys.Voucher),
            cart,
            hidden,
            quickCash,
            categoryOrder,
            tableCount,
            tableNames,
            favorites,
            ReadTips(profile),
            tipOptions);
    }

    private static bool ReadTips(EffectiveVerticalProfileDto profile)
    {
        if (profile.PosFeatures.ValueKind != JsonValueKind.Object)
            return false;
        return profile.PosFeatures.TryGetProperty(PosUiFeatureKeys.Tips, out var value)
            && value.ValueKind == JsonValueKind.True;
    }

    private static IReadOnlyList<string> ReadOrderedNames(JsonElement chrome, string name, int limit)
    {
        if (!chrome.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();

        var names = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (names.Count == limit)
                break;
            if (item.ValueKind != JsonValueKind.String)
            {
                names.Add(string.Empty);
                continue;
            }

            var text = item.GetString()?.Trim() ?? string.Empty;
            names.Add(text.Length > PosChromeKeys.MaxTableNameLength ? string.Empty : text);
        }

        while (names.Count > 0 && names[^1].Length == 0)
            names.RemoveAt(names.Count - 1);
        return names;
    }

    private static IReadOnlyList<string> ReadStringArray(JsonElement chrome, string name)
    {
        if (!chrome.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();
        return value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString())
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item!.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static IReadOnlyList<decimal> ReadDecimalArray(JsonElement chrome, string name)
    {
        if (!chrome.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            return Array.Empty<decimal>();
        var amounts = new List<decimal>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetDecimal(out var amount))
                continue;
            amounts.Add(amount);
        }

        return amounts;
    }
}

public static class PosUiFeatureGate
{
    public static bool IsEnabled(EffectiveVerticalProfileDto? profile, string feature)
    {
        if (profile is null || profile.PosFeatures.ValueKind != JsonValueKind.Object)
            return true;
        if (!profile.PosFeatures.TryGetProperty(feature, out var value))
            return true;
        return value.ValueKind != JsonValueKind.False;
    }

    public static object DisabledBody(string feature) => new
    {
        code = PosUiFeatureKeys.DisabledCode,
        feature,
        message = $"{feature} is disabled for this tenant.",
    };

    public static async Task<string?> DisabledFeatureAsync(
        IVerticalProfileService? profiles,
        string feature,
        CancellationToken cancellationToken)
    {
        if (profiles is null)
            return null;
        var profile = await profiles.GetForCurrentTenantAsync(cancellationToken).ConfigureAwait(false);
        return IsEnabled(profile, feature) ? null : feature;
    }
}

public sealed class VerticalProfileService : IVerticalProfileService
{
    private const int MaxOverridesJsonLength = 32 * 1024;
    private static readonly IReadOnlySet<string> AllowedOverrideProperties = new HashSet<string>(
        ["posFeatures", "requiredFields", "optionalFields", "posLayout", PosChromeKeys.ObjectName],
        StringComparer.Ordinal);

    private readonly AppDbContext _db;
    private readonly ICurrentTenantAccessor _tenantAccessor;
    private readonly IAuditLogService _auditLog;
    private readonly ILogger<VerticalProfileService> _logger;
    private readonly IVerticalProfileRegistry _registry;
    private readonly ICacheService _cache;

    public VerticalProfileService(
        AppDbContext db,
        ICurrentTenantAccessor tenantAccessor,
        IAuditLogService auditLog,
        ILogger<VerticalProfileService> logger,
        IVerticalProfileRegistry registry,
        ICacheService cache)
    {
        _db = db;
        _tenantAccessor = tenantAccessor;
        _auditLog = auditLog;
        _logger = logger;
        _registry = registry;
        _cache = cache;
    }

    public async Task<IReadOnlyList<VerticalProfileDto>> ListActiveAsync(
        CancellationToken cancellationToken = default)
    {
        var profiles = await _registry
            .ListActiveAsync(includeTenantCounts: true, cancellationToken)
            .ConfigureAwait(false);

        return profiles.Select(VerticalProfileCatalogService.ToDto).ToArray();
    }

    public async Task<VerticalProfileDto?> GetActiveAsync(
        string profileId,
        CancellationToken cancellationToken = default)
    {
        if (!VerticalProfileJson.TryNormalizeId(profileId, out var normalizedId))
            return null;

        var profiles = await _registry
            .ListActiveAsync(includeTenantCounts: true, cancellationToken)
            .ConfigureAwait(false);
        var profile = profiles.FirstOrDefault(candidate => candidate.Id == normalizedId);
        return profile is null ? null : VerticalProfileCatalogService.ToDto(profile);
    }

    public async Task<EffectiveVerticalProfileDto?> GetForAdminTenantAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var tenantExists = await _db.Tenants
            .AsNoTracking()
            .AnyAsync(tenant => tenant.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (!tenantExists)
            return null;

        var settings = await _db.CompanySettings
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (settings is null)
            return null;

        var overridesJson = await _db.TenantVerticalOverrides
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row => row.TenantId == tenantId)
            .Select(row => row.OverridesJson)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return await ResolveEffectiveAsync(
                settings.VerticalProfileId,
                overridesJson,
                settings.TaxiTariffPerKm,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<EffectiveVerticalProfileDto?> GetForCurrentTenantAsync(
        CancellationToken cancellationToken = default)
    {
        if (_tenantAccessor.TenantId is not Guid tenantId || tenantId == Guid.Empty)
            return null;

        var settings = await _db.CompanySettings
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (settings is null)
            return null;

        var overridesJson = await _db.TenantVerticalOverrides
            .AsNoTracking()
            .Where(row => row.TenantId == tenantId)
            .Select(row => row.OverridesJson)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return await ResolveEffectiveAsync(
                settings.VerticalProfileId,
                overridesJson,
                settings.TaxiTariffPerKm,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<(EffectiveVerticalProfileDto? Profile, VerticalProfileUpdateError? Error)> UpdateTenantAsync(
        Guid tenantId,
        UpdateTenantVerticalProfileRequest request,
        string actorUserId,
        string actorRole,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var tenantExists = await _db.Tenants
            .AnyAsync(tenant => tenant.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (!tenantExists)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.TenantNotFound,
                "Tenant not found."));
        }

        var profileId = request.ProfileId?.Trim().ToLowerInvariant() ?? string.Empty;
        var profile = await _registry.FindActiveAsync(profileId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.ProfileNotFound,
                "Vertical profile not found."));
        }

        string normalizedOverrides;
        try
        {
            normalizedOverrides = NormalizeAndValidateOverrides(request.Overrides);
        }
        catch (ArgumentException ex)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.InvalidOverrides,
                ex.Message));
        }

        var settings = await _db.CompanySettings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (settings is null)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.CompanySettingsMissing,
                "Company settings not found."));
        }

        var overrideRow = await _db.TenantVerticalOverrides
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);

        var oldProfileId = settings.VerticalProfileId;
        var oldOverridesJson = overrideRow?.OverridesJson ?? "{}";
        var now = DateTime.UtcNow;
        // Assignment only. Customers, products, payments, appointments, rooms,
        // folios, tickets, and IMEIs stay as historical rows.
        settings.VerticalProfileId = profile.Id;
        settings.TaxiTariffPerKm = request.TaxiTariffPerKm;
        settings.UpdatedAt = now;
        settings.UpdatedBy = actorUserId;

        if (overrideRow is null)
        {
            overrideRow = new TenantVerticalOverride
            {
                TenantId = tenantId,
                OverridesJson = normalizedOverrides,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            _db.TenantVerticalOverrides.Add(overrideRow);
        }
        else
        {
            overrideRow.OverridesJson = normalizedOverrides;
            overrideRow.UpdatedAtUtc = now;
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await _auditLog.LogSystemOperationAsync(
                action: "TENANT_VERTICAL_PROFILE_CHANGED",
                entityType: "Tenant",
                userId: actorUserId,
                userRole: actorRole,
                description: $"Tenant vertical profile changed from {oldProfileId ?? "(unset)"} to {profile.Id}",
                status: AuditLogStatus.Success,
                correlationIdOverride: Guid.NewGuid().ToString("N"),
                actionType: AuditEventType.TenantVerticalProfileChanged,
                entityId: tenantId,
                tenantId: tenantId,
                oldValues: new
                {
                    profileId = oldProfileId,
                    overrides = ParseElement(oldOverridesJson),
                },
                newValues: new
                {
                    profileId = profile.Id,
                    overrides = ParseElement(normalizedOverrides),
                })
            .ConfigureAwait(false);

        await _cache.RemoveAsync(CacheKeys.VerticalProfileCatalog, cancellationToken).ConfigureAwait(false);
        await CacheInvalidationHelper.InvalidateTenantCacheAsync(
                _cache,
                tenantId,
                cancellationToken,
                CacheKeys.VerticalProfileEffective)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Vertical profile {ProfileId} assigned to tenant {TenantId}",
            profile.Id,
            tenantId);

        return (BuildEffective(profile, normalizedOverrides, settings.TaxiTariffPerKm), null);
    }

    public async Task<(TenantProfileImpactDto? Impact, VerticalProfileUpdateError? Error)> GetProfileImpactAsync(
        Guid tenantId,
        string targetProfileId,
        CancellationToken cancellationToken = default)
    {
        var normalizedTarget = targetProfileId?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalizedTarget.Length == 0)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.ProfileNotFound,
                "Vertical profile not found."));
        }

        var tenantExists = await _db.Tenants
            .AnyAsync(tenant => tenant.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (!tenantExists)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.TenantNotFound,
                "Tenant not found."));
        }

        var settings = await _db.CompanySettings
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (settings is null)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.CompanySettingsMissing,
                "Company settings not found."));
        }

        var target = await _registry.FindActiveAsync(normalizedTarget, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.ProfileNotFound,
                "Vertical profile not found."));
        }

        var current = await ResolveEffectiveAsync(
                settings.VerticalProfileId,
                null,
                settings.TaxiTariffPerKm,
                cancellationToken)
            .ConfigureAwait(false);
        var effectiveTarget = BuildEffective(target, "{}", settings.TaxiTariffPerKm);
        var counts = await CountImpactAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return (new TenantProfileImpactDto(
            current?.ProfileId ?? VerticalProfileIds.Gastronomy,
            effectiveTarget.ProfileId,
            counts,
            BuildWarnings(effectiveTarget, counts)), null);
    }

    private async Task<TenantProfileImpactCounts> CountImpactAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var registerIds = _db.CashRegisters
            .IgnoreQueryFilters()
            .Where(row => row.TenantId == tenantId)
            .Select(row => row.Id);

        var customersWithPetData = await _db.Customers
            .IgnoreQueryFilters()
            .CountAsync(
                row => row.TenantId == tenantId && row.PetData != null,
                cancellationToken)
            .ConfigureAwait(false);
        var paymentsWithPrescription = await _db.PaymentDetails
            .IgnoreQueryFilters()
            .CountAsync(
                row => registerIds.Contains(row.CashRegisterId)
                    && row.PrescriptionReference != null
                    && row.PrescriptionReference != "",
                cancellationToken)
            .ConfigureAwait(false);
        var paymentsWithRoute = await _db.PaymentDetails
            .IgnoreQueryFilters()
            .CountAsync(
                row => registerIds.Contains(row.CashRegisterId)
                    && row.RouteFrom != null
                    && row.RouteFrom != "",
                cancellationToken)
            .ConfigureAwait(false);
        var soldImeis = await _db.ProductImeis
            .IgnoreQueryFilters()
            .CountAsync(
                row => row.TenantId == tenantId && row.Status == ProductImeiStatus.Sold,
                cancellationToken)
            .ConfigureAwait(false);
        var appointments = await _db.Appointments
            .IgnoreQueryFilters()
            .CountAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        var rooms = await _db.Rooms
            .IgnoreQueryFilters()
            .CountAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        var folios = await _db.GuestFolios
            .IgnoreQueryFilters()
            .CountAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        var tickets = await _db.TicketRedemptions
            .IgnoreQueryFilters()
            .CountAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);

        return new TenantProfileImpactCounts(
            customersWithPetData,
            paymentsWithPrescription,
            paymentsWithRoute,
            soldImeis,
            appointments,
            rooms,
            folios,
            tickets);
    }

    private static IReadOnlyList<TenantProfileImpactWarning> BuildWarnings(
        EffectiveVerticalProfileDto target,
        TenantProfileImpactCounts counts)
    {
        var warnings = new List<TenantProfileImpactWarning>();
        void Add(bool hidden, string code, int count)
        {
            if (hidden && count > 0)
                warnings.Add(new TenantProfileImpactWarning(code, count));
        }

        var hidesPatients = !target.HasPosFeature("patientRecord");
        Add(hidesPatients, TenantProfileImpactCodes.CustomersWithPetData, counts.CustomersWithPetData);
        Add(hidesPatients, TenantProfileImpactCodes.PaymentsWithPrescriptionReference, counts.PaymentsWithPrescriptionReference);
        Add(!VerticalProfileGuard.IsTaxiSurface(target), TenantProfileImpactCodes.PaymentsWithRouteFrom, counts.PaymentsWithRouteFrom);
        Add(!target.HasPosFeature("imeiTracking"), TenantProfileImpactCodes.SoldImeis, counts.SoldImeis);
        Add(!target.HasPosFeature("appointment"), TenantProfileImpactCodes.Appointments, counts.Appointments);
        var hidesLodging = !string.Equals(target.ProfileId, VerticalProfileIds.Beherbergung, StringComparison.Ordinal);
        Add(hidesLodging, TenantProfileImpactCodes.Rooms, counts.Rooms);
        Add(hidesLodging, TenantProfileImpactCodes.Folios, counts.Folios);
        Add(!target.HasPosFeature("ticketScan"), TenantProfileImpactCodes.Tickets, counts.Tickets);
        return warnings;
    }

    private async Task<EffectiveVerticalProfileDto?> ResolveEffectiveAsync(
        string? configuredProfileId,
        string? overridesJson,
        decimal? taxiTariffPerKm,
        CancellationToken cancellationToken)
    {
        var profileId = string.IsNullOrWhiteSpace(configuredProfileId)
            ? VerticalProfileIds.Gastronomy
            : configuredProfileId;

        var profile = await _registry.FindActiveAsync(profileId, cancellationToken).ConfigureAwait(false);

        if (profile is null && !string.Equals(profileId, VerticalProfileIds.Gastronomy, StringComparison.Ordinal))
            profile = await _registry.FindActiveAsync(VerticalProfileIds.Gastronomy, cancellationToken)
                .ConfigureAwait(false);

        return profile is null ? null : BuildEffective(profile, overridesJson ?? "{}", taxiTariffPerKm);
    }

    private static EffectiveVerticalProfileDto BuildEffective(
        MergedVerticalProfile profile,
        string overridesJson,
        decimal? taxiTariffPerKm)
    {
        var effective = new JsonObject
        {
            ["posFeatures"] = ParseNode(profile.PosFeatures),
            ["requiredFields"] = ParseNode(profile.RequiredFields),
            ["optionalFields"] = ParseNode(profile.OptionalFields),
            ["posLayout"] = profile.PosLayout,
        };
        var overrides = ParseNode(overridesJson) as JsonObject ?? new JsonObject();
        DeepMerge(effective, overrides);
        VerticalProfileJson.ApplyPosUiDefaults(effective);

        return new EffectiveVerticalProfileDto(
            profile.Id,
            profile.Name,
            ToElement(effective["posFeatures"]),
            ToElement(effective["requiredFields"]),
            ToElement(effective["optionalFields"]),
            effective["posLayout"]?.GetValue<string>() ?? profile.PosLayout,
            ToElement(overrides),
            taxiTariffPerKm,
            ToElement(effective[PosChromeKeys.ObjectName]));
    }

    /// <summary>
    /// Recursively merges objects. Arrays and scalar values replace the base value; therefore
    /// a customer field-list override leaves the sibling product list intact.
    /// </summary>
    private static void DeepMerge(JsonObject target, JsonObject overlay)
    {
        foreach (var property in overlay)
        {
            if (property.Value is JsonObject overlayObject
                && target[property.Key] is JsonObject targetObject)
            {
                DeepMerge(targetObject, overlayObject);
                continue;
            }

            target[property.Key] = property.Value?.DeepClone();
        }
    }

    public async Task<(PosUiConfigDto? Config, VerticalProfileUpdateError? Error)> UpdatePosUiForCurrentTenantAsync(
        bool storno,
        bool voucher,
        string cartPosition,
        string actorUserId,
        string actorRole,
        IReadOnlyList<string>? hiddenCategories = null,
        IReadOnlyList<decimal>? quickCashButtons = null,
        IReadOnlyList<string>? categoryOrder = null,
        int tableCount = PosChromeKeys.DefaultTableCount,
        IReadOnlyList<string>? tableNames = null,
        IReadOnlyList<string>? favoriteProductIds = null,
        bool tips = false,
        IReadOnlyList<decimal>? tipOptions = null,
        CancellationToken cancellationToken = default)
    {
        if (_tenantAccessor.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.TenantNotFound,
                "Tenant not found."));
        }

        var position = cartPosition?.Trim() ?? string.Empty;
        if (position is not (PosChromeKeys.Left or PosChromeKeys.Right))
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.InvalidOverrides,
                "posChrome.cartPosition must be left or right."));
        }

        var settings = await _db.CompanySettings
            .FirstOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (settings is null)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.CompanySettingsMissing,
                "Company settings not found."));
        }

        var overrideRow = await _db.TenantVerticalOverrides
            .FirstOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);

        var oldOverridesJson = overrideRow?.OverridesJson ?? "{}";
        var node = ParseNode(oldOverridesJson) as JsonObject ?? new JsonObject();
        if (node["posFeatures"] is not JsonObject features)
        {
            features = new JsonObject();
            node["posFeatures"] = features;
        }

        features[PosUiFeatureKeys.Storno] = storno;
        features[PosUiFeatureKeys.Voucher] = voucher;
        features[PosUiFeatureKeys.Tips] = tips;
        if (node[PosChromeKeys.ObjectName] is not JsonObject chrome)
        {
            chrome = new JsonObject();
            node[PosChromeKeys.ObjectName] = chrome;
        }

        chrome[PosChromeKeys.CartPosition] = position;
        IReadOnlyList<string> hidden;
        IReadOnlyList<decimal> quickCash;
        IReadOnlyList<string> order;
        int normalizedTableCount;
        IReadOnlyList<string> names;
        IReadOnlyList<string> favorites;
        IReadOnlyList<decimal> tipsPercents;
        try
        {
            hidden = VerticalProfileJson.NormalizeHiddenCategories(hiddenCategories);
            quickCash = VerticalProfileJson.NormalizeQuickCashButtons(quickCashButtons);
            order = VerticalProfileJson.NormalizeCategoryOrder(categoryOrder);
            normalizedTableCount = VerticalProfileJson.NormalizeTableCount(tableCount);
            names = VerticalProfileJson.NormalizeTableNames(tableNames, normalizedTableCount);
            favorites = VerticalProfileJson.NormalizeFavoriteProductIds(favoriteProductIds);
            tipsPercents = VerticalProfileJson.NormalizeTipOptions(tipOptions);
        }
        catch (ArgumentException ex)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.InvalidOverrides,
                ex.Message));
        }

        var hiddenNode = new JsonArray();
        foreach (var id in hidden)
            hiddenNode.Add(JsonValue.Create(id));
        var quickCashNode = new JsonArray();
        foreach (var amount in quickCash)
            quickCashNode.Add(JsonValue.Create(amount));
        var categoryOrderNode = new JsonArray();
        foreach (var token in order)
            categoryOrderNode.Add(JsonValue.Create(token));
        var tableNamesNode = new JsonArray();
        foreach (var name in names)
            tableNamesNode.Add(JsonValue.Create(name));
        var favoritesNode = new JsonArray();
        foreach (var id in favorites)
            favoritesNode.Add(JsonValue.Create(id));
        var tipOptionsNode = new JsonArray();
        foreach (var percent in tipsPercents)
            tipOptionsNode.Add(JsonValue.Create(percent));
        chrome[PosChromeKeys.HiddenCategories] = hiddenNode;
        chrome[PosChromeKeys.QuickCashButtons] = quickCashNode;
        chrome[PosChromeKeys.CategoryOrder] = categoryOrderNode;
        chrome[PosChromeKeys.TableCount] = JsonValue.Create(normalizedTableCount);
        chrome[PosChromeKeys.TableNames] = tableNamesNode;
        chrome[PosChromeKeys.FavoriteProductIds] = favoritesNode;
        chrome[PosChromeKeys.TipOptions] = tipOptionsNode;

        string normalizedOverrides;
        try
        {
            normalizedOverrides = NormalizeAndValidateOverrides(JsonSerializer.SerializeToElement(node));
        }
        catch (ArgumentException ex)
        {
            return (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.InvalidOverrides,
                ex.Message));
        }

        var now = DateTime.UtcNow;
        if (overrideRow is null)
        {
            overrideRow = new TenantVerticalOverride
            {
                TenantId = tenantId,
                OverridesJson = normalizedOverrides,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            _db.TenantVerticalOverrides.Add(overrideRow);
        }
        else
        {
            overrideRow.OverridesJson = normalizedOverrides;
            overrideRow.UpdatedAtUtc = now;
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await _auditLog.LogSystemOperationAsync(
                action: "TENANT_VERTICAL_PROFILE_CHANGED",
                entityType: "Tenant",
                userId: actorUserId,
                userRole: actorRole,
                description: "Tenant POS UI config changed",
                status: AuditLogStatus.Success,
                correlationIdOverride: Guid.NewGuid().ToString("N"),
                actionType: AuditEventType.TenantVerticalProfileChanged,
                entityId: tenantId,
                tenantId: tenantId,
                oldValues: new { overrides = ParseElement(oldOverridesJson) },
                newValues: new { overrides = ParseElement(normalizedOverrides) })
            .ConfigureAwait(false);

        await CacheInvalidationHelper.InvalidateTenantCacheAsync(
                _cache,
                tenantId,
                cancellationToken,
                CacheKeys.VerticalProfileEffective)
            .ConfigureAwait(false);

        var effective = await ResolveEffectiveAsync(
                settings.VerticalProfileId,
                normalizedOverrides,
                settings.TaxiTariffPerKm,
                cancellationToken)
            .ConfigureAwait(false);
        return effective is null
            ? (null, new VerticalProfileUpdateError(
                VerticalProfileUpdateErrorCodes.ProfileNotFound,
                "Vertical profile not found."))
            : (PosUiConfigMapper.FromEffective(effective), null);
    }

    private static string NormalizeAndValidateOverrides(JsonElement overrides)
    {
        if (overrides.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return "{}";
        if (overrides.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Overrides must be a JSON object.");

        var raw = overrides.GetRawText();
        if (raw.Length > MaxOverridesJsonLength)
            throw new ArgumentException($"Overrides must not exceed {MaxOverridesJsonLength} characters.");

        var node = JsonNode.Parse(raw) as JsonObject
            ?? throw new ArgumentException("Overrides must be a JSON object.");

        foreach (var property in node)
        {
            if (!AllowedOverrideProperties.Contains(property.Key))
                throw new ArgumentException($"Unknown override property '{property.Key}'.");

            switch (property.Key)
            {
                case "posFeatures":
                    ValidatePosFeatures(property.Value);
                    break;
                case "requiredFields":
                case "optionalFields":
                    ValidateFieldLists(property.Key, property.Value);
                    break;
                case "posLayout":
                    ValidateLayout(property.Value);
                    break;
                case PosChromeKeys.ObjectName:
                    VerticalProfileJson.ValidatePosChrome(property.Value);
                    break;
            }
        }

        return node.ToJsonString();
    }

    private static void ValidatePosFeatures(JsonNode? value)
    {
        if (value is not JsonObject features)
            throw new ArgumentException("posFeatures must be a JSON object.");

        foreach (var feature in features)
        {
            if (feature.Value is not JsonValue jsonValue
                || !jsonValue.TryGetValue<bool>(out _))
            {
                throw new ArgumentException($"posFeatures.{feature.Key} must be a boolean.");
            }
        }
    }

    private static void ValidateFieldLists(string propertyName, JsonNode? value)
    {
        if (value is not JsonObject fieldGroups)
            throw new ArgumentException($"{propertyName} must be a JSON object.");

        foreach (var group in fieldGroups)
        {
            if (group.Key is not ("customer" or "product" or "order"))
                throw new ArgumentException($"Unknown {propertyName} group '{group.Key}'.");
            if (group.Value is not JsonArray fields)
                throw new ArgumentException($"{propertyName}.{group.Key} must be an array.");

            foreach (var field in fields)
            {
                if (field is not JsonValue jsonValue
                    || !jsonValue.TryGetValue<string>(out var fieldName)
                    || string.IsNullOrWhiteSpace(fieldName))
                {
                    throw new ArgumentException($"{propertyName}.{group.Key} must contain non-empty strings.");
                }
            }
        }
    }

    private static void ValidateLayout(JsonNode? value)
    {
        if (value is not JsonValue jsonValue
            || !jsonValue.TryGetValue<string>(out var layout)
            || !VerticalProfileLayouts.All.Contains(layout))
        {
            throw new ArgumentException(
                $"posLayout must be one of: {string.Join(", ", VerticalProfileLayouts.All)}.");
        }
    }

    private static JsonNode ParseNode(string json) =>
        JsonNode.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json)
        ?? new JsonObject();

    private static JsonElement ParseElement(string json)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        return document.RootElement.Clone();
    }

    private static JsonElement ToElement(JsonNode? node) =>
        JsonSerializer.SerializeToElement(node ?? new JsonObject());
}
