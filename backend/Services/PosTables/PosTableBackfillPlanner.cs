using System.Text.Json;

namespace KasseAPI_Final.Services.PosTables;

/// <summary>
/// Pure plan for seeding <c>pos_tables</c> from <c>tenant_vertical_overrides.overrides_json</c>.
/// The SQL migration applies the same rules. Missing <c>posChrome</c> inserts nothing.
/// When <c>posChrome</c> exists and <c>tableCount</c> is absent or not a whole number, the count is 10.
/// </summary>
public static class PosTableBackfillPlanner
{
    public const int DefaultCountWhenChromePresent = 10;
    public const int MinCount = 1;
    public const int MaxCount = 50;
    public const int NameMaxLength = 64;
    public const int Columns = 5;
    public const int StepX = 140;
    public const int StepY = 100;
    public const int TileWidth = 120;
    public const int TileHeight = 80;

    public readonly record struct Seed(int Number, string? Name, int X, int Y, int Width, int Height);

    public static IReadOnlyList<Seed> Plan(string? overridesJson)
    {
        if (string.IsNullOrWhiteSpace(overridesJson))
            return Array.Empty<Seed>();

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(overridesJson);
        }
        catch (JsonException)
        {
            return Array.Empty<Seed>();
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("posChrome", out var chrome)
                || chrome.ValueKind != JsonValueKind.Object)
            {
                return Array.Empty<Seed>();
            }

            var count = ReadCount(chrome);
            var seeds = new List<Seed>(count);
            for (var number = 1; number <= count; number++)
            {
                var (x, y) = Position(number);
                seeds.Add(new Seed(number, ReadName(chrome, number), x, y, TileWidth, TileHeight));
            }

            return seeds;
        }
    }

    /// <summary>Insert planned rows whose number is not already present. A second pass adds nothing.</summary>
    public static IReadOnlyList<Seed> Merge(IReadOnlyList<Seed> existing, IReadOnlyList<Seed> planned)
    {
        var numbers = existing.Select(row => row.Number).ToHashSet();
        var merged = new List<Seed>(existing);
        foreach (var row in planned)
        {
            if (numbers.Add(row.Number))
                merged.Add(row);
        }

        return merged;
    }

    public static (int X, int Y) Position(int number)
    {
        var index = number - 1;
        return (index % Columns * StepX, index / Columns * StepY);
    }

    private static int ReadCount(JsonElement chrome)
    {
        if (!chrome.TryGetProperty("tableCount", out var countElement))
            return DefaultCountWhenChromePresent;

        var count = countElement.ValueKind switch
        {
            JsonValueKind.Number when countElement.TryGetInt32(out var whole) => whole,
            JsonValueKind.String when int.TryParse(countElement.GetString(), out var parsed) => parsed,
            _ => DefaultCountWhenChromePresent
        };

        if (count < MinCount)
            return MinCount;
        if (count > MaxCount)
            return MaxCount;
        return count;
    }

    private static string? ReadName(JsonElement chrome, int number)
    {
        if (!chrome.TryGetProperty("tableNames", out var names) || names.ValueKind != JsonValueKind.Array)
            return null;
        if (number - 1 >= names.GetArrayLength())
            return null;

        var entry = names[number - 1];
        if (entry.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return null;
        if (entry.ValueKind != JsonValueKind.String)
            return null;

        var trimmed = entry.GetString()?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;
        return trimmed.Length <= NameMaxLength ? trimmed : trimmed[..NameMaxLength];
    }
}
