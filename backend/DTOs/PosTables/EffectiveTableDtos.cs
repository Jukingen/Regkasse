namespace KasseAPI_Final.DTOs.PosTables;

public sealed record EffectiveTableDto(
    Guid Id,
    int Number,
    string Name,
    int X,
    int Y,
    int Width,
    int Height,
    string NameFrom,
    string GeometryFrom);

public sealed record EffectiveTableLayoutResponse(IReadOnlyList<EffectiveTableDto> Items);

public sealed class UpdateUserTableLayoutRequest
{
    public List<UserTableLayoutItemRequest> Items { get; set; } = new();
}

public sealed class UserTableLayoutItemRequest
{
    public Guid PosTableId { get; set; }

    public string? Name { get; set; }

    public int? X { get; set; }

    public int? Y { get; set; }

    public int? Width { get; set; }

    public int? Height { get; set; }
}

public sealed record TableLayoutErrorDto(string Code, string Message);
