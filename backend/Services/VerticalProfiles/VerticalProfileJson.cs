using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using KasseAPI_Final.Models;

namespace KasseAPI_Final.Services.VerticalProfiles;

public static class VerticalProfileSources
{
    public const string Seed = "seed";
    public const string Override = "override";
    public const string Custom = "custom";
}

/// <summary>
/// POS cashier toggles stored on <c>posFeatures</c>. Absent means enabled.
/// They are not members of <see cref="VerticalProfileFeatureKeys.All"/>, so blank catalogs stay false-only.
/// </summary>
public static class PosUiFeatureKeys
{
    public const string Storno = "storno";
    public const string Voucher = "voucher";
    public const string Tips = "tips";
    public const string DisabledCode = "FEATURE_DISABLED";
}

public static class PosChromeKeys
{
    public const string ObjectName = "posChrome";
    public const string CartPosition = "cartPosition";
    public const string HiddenCategories = "hiddenCategories";
    public const string QuickCashButtons = "quickCashButtons";
    public const string CategoryOrder = "categoryOrder";
    public const string TableCount = "tableCount";
    public const string TableNames = "tableNames";
    public const string FavoriteProductIds = "favoriteProductIds";
    public const string TipOptions = "tipOptions";
    public const string Left = "left";
    public const string Right = "right";
    public const int MaxHiddenCategories = 200;
    public const int MaxCategoryIdLength = 80;
    public const int MaxQuickCashButtons = 12;
    public const int MaxCategoryOrder = 200;
    public const int MaxCategoryOrderTokenLength = 100;
    public const int DefaultTableCount = 10;
    public const int MinTableCount = 1;
    public const int MaxTableCount = 50;
    public const int MaxTableNameLength = 40;
    public const int MaxFavoriteProducts = 5;
    public const int MaxFavoriteProductIdLength = 80;
    public const int MaxTipOptions = 8;

    public static readonly decimal[] DefaultQuickCashButtons = [10m, 20m, 50m];
    public static readonly decimal[] DefaultTipOptions = [5m, 10m, 15m];
}

public static class VerticalProfileFeatureKeys
{
    public const string Tables = "tables";
    public const string KitchenDisplay = "kitchenDisplay";
    public const string PatientRecord = "patientRecord";
    public const string ServiceDuration = "serviceDuration";
    public const string Appointment = "appointment";
    public const string ImeiTracking = "imeiTracking";
    public const string RouteTracking = "routeTracking";
    public const string RoomTracking = "roomTracking";
    public const string TicketScan = "ticketScan";

    public static readonly IReadOnlyList<string> All =
    [
        Tables,
        KitchenDisplay,
        PatientRecord,
        ServiceDuration,
        Appointment,
        ImeiTracking,
        RouteTracking,
        RoomTracking,
        TicketScan,
    ];
}

public static class VerticalProfileCatalogErrorCodes
{
    public const string ProfileNotFound = "VERTICAL_PROFILE_NOT_FOUND";
    public const string ProfileExists = "PROFILE_EXISTS";
    public const string ProfileInUse = "PROFILE_IN_USE";
    public const string ProfileIsSeed = "PROFILE_IS_SEED";
    public const string InvalidProfile = "INVALID_VERTICAL_PROFILE";
    public const string IdImmutable = "PROFILE_ID_IMMUTABLE";
}

/// <summary>Shared JSON shape checks for vertical-profile catalogs and tenant overlays.</summary>
public static partial class VerticalProfileJson
{
    public const int MaxJsonLength = 64 * 1024;
    public const string DefaultFieldsJson = """{"customer":[],"product":[],"order":[]}""";

    private static readonly Regex SlugRegex = SlugPattern();

    public static string DefaultFeaturesJson()
    {
        var features = new JsonObject();
        foreach (var key in VerticalProfileFeatureKeys.All)
            features[key] = false;
        return features.ToJsonString();
    }

    public static bool TryNormalizeId(string? raw, out string id)
    {
        id = raw?.Trim().ToLowerInvariant() ?? string.Empty;
        return id.Length is >= 2 and <= 64 && SlugRegex.IsMatch(id);
    }

    public static string NormalizeFeatures(JsonElement element)
    {
        if (element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return DefaultFeaturesJson();

        var node = ParseObject(element, "posFeatures");
        ValidatePosFeatures(node);
        return node.ToJsonString();
    }

    /// <summary>
    /// Fills cashier defaults after a profile merge. Explicit <c>false</c> and <c>right</c> are kept.
    /// </summary>
    public static void ApplyPosUiDefaults(JsonObject effective)
    {
        if (effective["posFeatures"] is not JsonObject features)
        {
            features = new JsonObject();
            effective["posFeatures"] = features;
        }

        if (!HasBoolean(features, PosUiFeatureKeys.Storno))
            features[PosUiFeatureKeys.Storno] = true;
        if (!HasBoolean(features, PosUiFeatureKeys.Voucher))
            features[PosUiFeatureKeys.Voucher] = true;
        if (!HasBoolean(features, PosUiFeatureKeys.Tips))
            features[PosUiFeatureKeys.Tips] = false;

        if (effective[PosChromeKeys.ObjectName] is not JsonObject chrome)
        {
            chrome = new JsonObject();
            effective[PosChromeKeys.ObjectName] = chrome;
        }

        if (chrome[PosChromeKeys.CartPosition] is not JsonValue positionValue
            || !positionValue.TryGetValue<string>(out var position)
            || position is not (PosChromeKeys.Left or PosChromeKeys.Right))
        {
            chrome[PosChromeKeys.CartPosition] = PosChromeKeys.Left;
        }

        chrome[PosChromeKeys.HiddenCategories] = ToJsonArray(ReadHiddenCategories(chrome[PosChromeKeys.HiddenCategories]));
        chrome[PosChromeKeys.QuickCashButtons] = ToJsonArray(ReadQuickCashButtons(chrome[PosChromeKeys.QuickCashButtons]));
        chrome[PosChromeKeys.CategoryOrder] = ToJsonArray(ReadCategoryOrder(chrome[PosChromeKeys.CategoryOrder]));
        var tableCount = ReadTableCount(chrome[PosChromeKeys.TableCount]);
        chrome[PosChromeKeys.TableCount] = JsonValue.Create(tableCount);
        chrome[PosChromeKeys.TableNames] = ToJsonArray(ReadTableNames(chrome[PosChromeKeys.TableNames], tableCount));
        chrome[PosChromeKeys.FavoriteProductIds] = ToJsonArray(ReadFavoriteProductIds(chrome[PosChromeKeys.FavoriteProductIds]));
        chrome[PosChromeKeys.TipOptions] = ToJsonArray(ReadTipOptions(chrome[PosChromeKeys.TipOptions]));
    }

    public static IReadOnlyList<string> NormalizeHiddenCategories(IReadOnlyList<string>? values)
    {
        if (values is null)
            return Array.Empty<string>();
        if (values.Count > PosChromeKeys.MaxHiddenCategories)
            throw new ArgumentException($"posChrome.hiddenCategories accepts at most {PosChromeKeys.MaxHiddenCategories} ids.");

        var result = new List<string>(values.Count);
        foreach (var value in values)
        {
            var id = value?.Trim() ?? string.Empty;
            if (id.Length == 0)
                continue;
            if (id.Length > PosChromeKeys.MaxCategoryIdLength)
                throw new ArgumentException($"posChrome.hiddenCategories entries must be at most {PosChromeKeys.MaxCategoryIdLength} characters.");
            if (!result.Contains(id, StringComparer.Ordinal))
                result.Add(id);
        }

        return result;
    }

    public static IReadOnlyList<decimal> NormalizeQuickCashButtons(IReadOnlyList<decimal>? values)
    {
        if (values is null || values.Count == 0)
            return PosChromeKeys.DefaultQuickCashButtons;
        if (values.Count > PosChromeKeys.MaxQuickCashButtons)
            throw new ArgumentException($"posChrome.quickCashButtons accepts at most {PosChromeKeys.MaxQuickCashButtons} amounts.");

        var result = new List<decimal>(values.Count);
        foreach (var value in values)
        {
            if (!IsQuickCashAmount(value))
                throw new ArgumentException("posChrome.quickCashButtons entries must be positive amounts with at most two decimal places.");
            if (!result.Contains(value))
                result.Add(value);
        }

        return result.Count == 0 ? PosChromeKeys.DefaultQuickCashButtons : result;
    }

    public static IReadOnlyList<string> NormalizeCategoryOrder(IReadOnlyList<string>? values)
    {
        if (values is null || values.Count == 0)
            return Array.Empty<string>();
        if (values.Count > PosChromeKeys.MaxCategoryOrder)
            throw new ArgumentException($"posChrome.categoryOrder accepts at most {PosChromeKeys.MaxCategoryOrder} entries.");

        var result = new List<string>(values.Count);
        foreach (var value in values)
        {
            var token = value?.Trim() ?? string.Empty;
            if (token.Length == 0)
                continue;
            if (token.Length > PosChromeKeys.MaxCategoryOrderTokenLength)
                throw new ArgumentException($"posChrome.categoryOrder entries must be at most {PosChromeKeys.MaxCategoryOrderTokenLength} characters.");
            if (!result.Contains(token, StringComparer.Ordinal))
                result.Add(token);
        }

        return result;
    }

    public static int NormalizeTableCount(int value)
    {
        if (value < PosChromeKeys.MinTableCount || value > PosChromeKeys.MaxTableCount)
            throw new ArgumentException("posChrome.tableCount must be a whole number from 1 to 50.");
        return value;
    }

    public static IReadOnlyList<string> NormalizeTableNames(IReadOnlyList<string>? values, int tableCount)
    {
        if (values is null || values.Count == 0)
            return Array.Empty<string>();
        if (values.Count > tableCount)
            throw new ArgumentException("posChrome.tableNames cannot contain more names than tableCount.");

        var result = new List<string>(values.Count);
        foreach (var value in values)
        {
            var name = value?.Trim() ?? string.Empty;
            if (name.Length > PosChromeKeys.MaxTableNameLength)
                throw new ArgumentException($"posChrome.tableNames entries must be at most {PosChromeKeys.MaxTableNameLength} characters.");
            result.Add(name);
        }

        while (result.Count > 0 && result[^1].Length == 0)
            result.RemoveAt(result.Count - 1);
        return result;
    }

    public static IReadOnlyList<string> NormalizeFavoriteProductIds(IReadOnlyList<string>? values)
    {
        if (values is null || values.Count == 0)
            return Array.Empty<string>();
        if (values.Count > PosChromeKeys.MaxFavoriteProducts)
            throw new ArgumentException($"posChrome.favoriteProductIds accepts at most {PosChromeKeys.MaxFavoriteProducts} ids.");

        var result = new List<string>(values.Count);
        foreach (var value in values)
        {
            var id = value?.Trim() ?? string.Empty;
            if (id.Length == 0)
                continue;
            if (id.Length > PosChromeKeys.MaxFavoriteProductIdLength)
                throw new ArgumentException($"posChrome.favoriteProductIds entries must be at most {PosChromeKeys.MaxFavoriteProductIdLength} characters.");
            if (!result.Contains(id, StringComparer.Ordinal))
                result.Add(id);
        }

        return result;
    }

    public static IReadOnlyList<decimal> NormalizeTipOptions(IReadOnlyList<decimal>? values)
    {
        if (values is null || values.Count == 0)
            return PosChromeKeys.DefaultTipOptions;
        if (values.Count > PosChromeKeys.MaxTipOptions)
            throw new ArgumentException($"posChrome.tipOptions accepts at most {PosChromeKeys.MaxTipOptions} percentages.");

        var result = new List<decimal>(values.Count);
        foreach (var value in values)
        {
            if (!IsTipPercent(value))
                throw new ArgumentException("posChrome.tipOptions entries must be percentages greater than 0 and at most 100, with at most two decimal places.");
            if (!result.Contains(value))
                result.Add(value);
        }

        return result.Count == 0 ? PosChromeKeys.DefaultTipOptions : result;
    }

    public static void ValidatePosChrome(JsonNode? value)
    {
        if (value is not JsonObject chrome)
            throw new ArgumentException("posChrome must be a JSON object.");

        foreach (var property in chrome)
        {
            if (property.Key is not (
                PosChromeKeys.CartPosition
                or PosChromeKeys.HiddenCategories
                or PosChromeKeys.QuickCashButtons
                or PosChromeKeys.CategoryOrder
                or PosChromeKeys.TableCount
                or PosChromeKeys.TableNames
                or PosChromeKeys.FavoriteProductIds
                or PosChromeKeys.TipOptions))
            {
                throw new ArgumentException($"Unknown posChrome property '{property.Key}'.");
            }
        }

        if (chrome[PosChromeKeys.CartPosition] is not JsonValue jsonValue
            || !jsonValue.TryGetValue<string>(out var position)
            || position is not (PosChromeKeys.Left or PosChromeKeys.Right))
        {
            throw new ArgumentException("posChrome.cartPosition must be left or right.");
        }

        if (chrome.ContainsKey(PosChromeKeys.HiddenCategories))
            NormalizeHiddenCategories(ReadHiddenCategoriesStrict(chrome[PosChromeKeys.HiddenCategories]));
        if (chrome.ContainsKey(PosChromeKeys.QuickCashButtons))
            NormalizeQuickCashButtons(ReadQuickCashButtonsStrict(chrome[PosChromeKeys.QuickCashButtons]));
        if (chrome.ContainsKey(PosChromeKeys.CategoryOrder))
            NormalizeCategoryOrder(ReadCategoryOrderStrict(chrome[PosChromeKeys.CategoryOrder]));
        var tableCount = chrome.ContainsKey(PosChromeKeys.TableCount)
            ? NormalizeTableCount(ReadTableCountStrict(chrome[PosChromeKeys.TableCount]))
            : PosChromeKeys.DefaultTableCount;
        if (chrome.ContainsKey(PosChromeKeys.TableNames))
            NormalizeTableNames(ReadTableNamesStrict(chrome[PosChromeKeys.TableNames]), tableCount);
        if (chrome.ContainsKey(PosChromeKeys.FavoriteProductIds))
            NormalizeFavoriteProductIds(ReadFavoriteProductIdsStrict(chrome[PosChromeKeys.FavoriteProductIds]));
        if (chrome.ContainsKey(PosChromeKeys.TipOptions))
            NormalizeTipOptions(ReadTipOptionsStrict(chrome[PosChromeKeys.TipOptions]));
    }

    private static IReadOnlyList<string> ReadHiddenCategories(JsonNode? node)
    {
        if (node is not JsonArray array)
            return Array.Empty<string>();

        var result = new List<string>();
        foreach (var item in array)
        {
            if (item is not JsonValue jsonValue || !jsonValue.TryGetValue<string>(out var text))
                continue;
            var id = text.Trim();
            if (id.Length is 0 or > PosChromeKeys.MaxCategoryIdLength)
                continue;
            if (!result.Contains(id, StringComparer.Ordinal))
                result.Add(id);
            if (result.Count == PosChromeKeys.MaxHiddenCategories)
                break;
        }

        return result;
    }

    private static IReadOnlyList<string> ReadHiddenCategoriesStrict(JsonNode? node)
    {
        if (node is not JsonArray array)
            throw new ArgumentException("posChrome.hiddenCategories must be an array of strings.");

        var raw = new List<string>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonValue jsonValue || !jsonValue.TryGetValue<string>(out var text))
                throw new ArgumentException("posChrome.hiddenCategories must be an array of strings.");
            raw.Add(text);
        }

        return raw;
    }

    private static IReadOnlyList<string> ReadCategoryOrder(JsonNode? node)
    {
        if (node is not JsonArray array)
            return Array.Empty<string>();

        var result = new List<string>();
        foreach (var item in array)
        {
            if (item is not JsonValue jsonValue || !jsonValue.TryGetValue<string>(out var text))
                continue;
            var token = text.Trim();
            if (token.Length is 0 or > PosChromeKeys.MaxCategoryOrderTokenLength)
                continue;
            if (!result.Contains(token, StringComparer.Ordinal))
                result.Add(token);
            if (result.Count == PosChromeKeys.MaxCategoryOrder)
                break;
        }

        return result;
    }

    private static IReadOnlyList<string> ReadCategoryOrderStrict(JsonNode? node)
    {
        if (node is not JsonArray array)
            throw new ArgumentException("posChrome.categoryOrder must be an array of strings.");

        var raw = new List<string>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonValue jsonValue || !jsonValue.TryGetValue<string>(out var text))
                throw new ArgumentException("posChrome.categoryOrder must be an array of strings.");
            raw.Add(text);
        }

        return raw;
    }

    private static IReadOnlyList<string> ReadFavoriteProductIds(JsonNode? node)
    {
        if (node is not JsonArray array)
            return Array.Empty<string>();

        var result = new List<string>();
        foreach (var item in array)
        {
            if (item is not JsonValue jsonValue || !jsonValue.TryGetValue<string>(out var text))
                continue;
            var id = text.Trim();
            if (id.Length is 0 or > PosChromeKeys.MaxFavoriteProductIdLength)
                continue;
            if (!result.Contains(id, StringComparer.Ordinal))
                result.Add(id);
            if (result.Count == PosChromeKeys.MaxFavoriteProducts)
                break;
        }

        return result;
    }

    private static IReadOnlyList<string> ReadFavoriteProductIdsStrict(JsonNode? node)
    {
        if (node is not JsonArray array)
            throw new ArgumentException("posChrome.favoriteProductIds must be an array of strings.");

        var raw = new List<string>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonValue jsonValue || !jsonValue.TryGetValue<string>(out var text))
                throw new ArgumentException("posChrome.favoriteProductIds must be an array of strings.");
            raw.Add(text);
        }

        return raw;
    }

    private static IReadOnlyList<decimal> ReadQuickCashButtons(JsonNode? node)
    {
        if (node is not JsonArray array || array.Count == 0)
            return PosChromeKeys.DefaultQuickCashButtons;

        var result = new List<decimal>();
        foreach (var item in array)
        {
            if (!TryReadAmount(item, out var amount) || !IsQuickCashAmount(amount))
                continue;
            if (!result.Contains(amount))
                result.Add(amount);
            if (result.Count == PosChromeKeys.MaxQuickCashButtons)
                break;
        }

        return result.Count == 0 ? PosChromeKeys.DefaultQuickCashButtons : result;
    }

    private static IReadOnlyList<decimal> ReadQuickCashButtonsStrict(JsonNode? node)
    {
        if (node is not JsonArray array)
            throw new ArgumentException("posChrome.quickCashButtons must be an array of numbers.");

        var raw = new List<decimal>(array.Count);
        foreach (var item in array)
        {
            if (!TryReadAmount(item, out var amount))
                throw new ArgumentException("posChrome.quickCashButtons must be an array of numbers.");
            raw.Add(amount);
        }

        return raw;
    }

    private static int ReadTableCount(JsonNode? node)
    {
        if (!TryReadWholeNumber(node, out var count))
            return PosChromeKeys.DefaultTableCount;
        if (count < PosChromeKeys.MinTableCount || count > PosChromeKeys.MaxTableCount)
            return PosChromeKeys.DefaultTableCount;
        return count;
    }

    private static int ReadTableCountStrict(JsonNode? node)
    {
        if (!TryReadWholeNumber(node, out var count))
            throw new ArgumentException("posChrome.tableCount must be a whole number from 1 to 50.");
        return count;
    }

    private static IReadOnlyList<string> ReadTableNames(JsonNode? node, int tableCount)
    {
        if (node is not JsonArray array)
            return Array.Empty<string>();

        var result = new List<string>();
        foreach (var item in array)
        {
            if (result.Count == tableCount)
                break;
            if (item is not JsonValue jsonValue || !jsonValue.TryGetValue<string>(out var text))
            {
                result.Add(string.Empty);
                continue;
            }

            var name = text.Trim();
            result.Add(name.Length > PosChromeKeys.MaxTableNameLength ? string.Empty : name);
        }

        while (result.Count > 0 && result[^1].Length == 0)
            result.RemoveAt(result.Count - 1);
        return result;
    }

    private static IReadOnlyList<string> ReadTableNamesStrict(JsonNode? node)
    {
        if (node is not JsonArray array)
            throw new ArgumentException("posChrome.tableNames must be an array of strings.");

        var raw = new List<string>(array.Count);
        foreach (var item in array)
        {
            if (item is not JsonValue jsonValue || !jsonValue.TryGetValue<string>(out var text))
                throw new ArgumentException("posChrome.tableNames must be an array of strings.");
            raw.Add(text);
        }

        return raw;
    }

    private static bool TryReadWholeNumber(JsonNode? node, out int value)
    {
        value = 0;
        if (node is not JsonValue jsonValue)
            return false;
        if (jsonValue.TryGetValue<int>(out value))
            return true;
        if (jsonValue.TryGetValue<long>(out var asLong)
            && asLong is >= int.MinValue and <= int.MaxValue)
        {
            value = (int)asLong;
            return true;
        }

        if (!jsonValue.TryGetValue<decimal>(out var asDecimal)
            || asDecimal != decimal.Truncate(asDecimal)
            || asDecimal < int.MinValue
            || asDecimal > int.MaxValue)
        {
            return false;
        }

        value = (int)asDecimal;
        return true;
    }

    private static bool TryReadAmount(JsonNode? node, out decimal amount)
    {
        amount = 0m;
        return node is JsonValue jsonValue && jsonValue.TryGetValue<decimal>(out amount);
    }

    private static IReadOnlyList<decimal> ReadTipOptions(JsonNode? node)
    {
        if (node is not JsonArray array || array.Count == 0)
            return PosChromeKeys.DefaultTipOptions;

        var result = new List<decimal>();
        foreach (var item in array)
        {
            if (!TryReadAmount(item, out var percent) || !IsTipPercent(percent))
                continue;
            if (!result.Contains(percent))
                result.Add(percent);
            if (result.Count == PosChromeKeys.MaxTipOptions)
                break;
        }

        return result.Count == 0 ? PosChromeKeys.DefaultTipOptions : result;
    }

    private static IReadOnlyList<decimal> ReadTipOptionsStrict(JsonNode? node)
    {
        if (node is not JsonArray array)
            throw new ArgumentException("posChrome.tipOptions must be an array of numbers.");

        var raw = new List<decimal>(array.Count);
        foreach (var item in array)
        {
            if (!TryReadAmount(item, out var percent))
                throw new ArgumentException("posChrome.tipOptions must be an array of numbers.");
            raw.Add(percent);
        }

        return raw;
    }

    private static bool IsQuickCashAmount(decimal value) =>
        value > 0m && value <= 100_000m && decimal.Round(value, 2) == value;

    private static bool IsTipPercent(decimal value) =>
        value > 0m && value <= 100m && decimal.Round(value, 2) == value;

    private static JsonArray ToJsonArray(IReadOnlyList<string> values)
    {
        var array = new JsonArray();
        foreach (var value in values)
            array.Add(JsonValue.Create(value));
        return array;
    }

    private static JsonArray ToJsonArray(IReadOnlyList<decimal> values)
    {
        var array = new JsonArray();
        foreach (var value in values)
            array.Add(JsonValue.Create(value));
        return array;
    }

    private static bool HasBoolean(JsonObject features, string key) =>
        features[key] is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out _);

    public static string NormalizeFields(JsonElement element, string propertyName)
    {
        if (element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return DefaultFieldsJson;

        var node = ParseObject(element, propertyName);
        ValidateFieldLists(propertyName, node);
        return node.ToJsonString();
    }

    public static string NormalizeLayout(string? layout)
    {
        var value = layout?.Trim() ?? string.Empty;
        if (!VerticalProfileLayouts.All.Contains(value))
        {
            throw new ArgumentException(
                $"posLayout must be one of: {string.Join(", ", VerticalProfileLayouts.All)}.");
        }

        return value;
    }

    public static void ValidatePosFeatures(JsonNode? value)
    {
        if (value is not JsonObject features)
            throw new ArgumentException("posFeatures must be a JSON object.");

        foreach (var feature in features)
        {
            if (feature.Value is not JsonValue jsonValue || !jsonValue.TryGetValue<bool>(out _))
                throw new ArgumentException($"posFeatures.{feature.Key} must be a boolean.");
        }
    }

    public static void ValidateFieldLists(string propertyName, JsonNode? value)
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

    public static int CountEnabledFeatures(string json)
    {
        if (JsonNode.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json) is not JsonObject features)
            return 0;

        var count = 0;
        foreach (var feature in features)
        {
            if (feature.Value is JsonValue jsonValue
                && jsonValue.TryGetValue<bool>(out var enabled)
                && enabled)
            {
                count++;
            }
        }

        return count;
    }

    public static IReadOnlyList<string> RemovedFeatureKeys(string previousJson, string nextJson)
    {
        var previous = ReadBoolMap(previousJson);
        var next = ReadBoolMap(nextJson);
        var removed = new List<string>();
        foreach (var (key, wasEnabled) in previous)
        {
            if (!wasEnabled)
                continue;
            if (!next.TryGetValue(key, out var stillEnabled) || !stillEnabled)
                removed.Add(key);
        }

        return removed;
    }

    public static int CountTopLevelKeys(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return 0;
        return JsonNode.Parse(json) is JsonObject node ? node.Count : 0;
    }

    private static Dictionary<string, bool> ReadBoolMap(string json)
    {
        var map = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (JsonNode.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json) is not JsonObject features)
            return map;

        foreach (var feature in features)
        {
            if (feature.Value is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out var enabled))
                map[feature.Key] = enabled;
        }

        return map;
    }

    private static JsonObject ParseObject(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new ArgumentException($"{propertyName} must be a JSON object.");

        var raw = element.GetRawText();
        if (raw.Length > MaxJsonLength)
            throw new ArgumentException($"{propertyName} must not exceed {MaxJsonLength} characters.");

        return JsonNode.Parse(raw) as JsonObject
            ?? throw new ArgumentException($"{propertyName} must be a JSON object.");
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();
}
