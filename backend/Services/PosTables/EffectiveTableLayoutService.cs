using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.DTOs.PosTables;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services.VerticalProfiles;
using Microsoft.EntityFrameworkCore;

namespace KasseAPI_Final.Services.PosTables;

public interface IEffectiveTableLayoutService
{
    Task<IReadOnlyList<EffectiveTableDto>> GetEffectiveLayoutAsync(
        Guid tenantId,
        string userId,
        CancellationToken cancellationToken = default);

    Task<TableLayoutWriteResult> ReplaceUserLayoutAsync(
        Guid tenantId,
        string userId,
        IReadOnlyList<UserTableLayoutItemRequest> items,
        CancellationToken cancellationToken = default);

    Task ClearUserLayoutAsync(
        Guid tenantId,
        string userId,
        CancellationToken cancellationToken = default);

    /// <summary>False when the user has no active membership in the ambient tenant.</summary>
    Task<bool> ClearUserLayoutForMemberAsync(
        Guid tenantId,
        string userId,
        CancellationToken cancellationToken = default);
}

public abstract record TableLayoutWriteResult
{
    public sealed record Ok(IReadOnlyList<EffectiveTableDto> Items) : TableLayoutWriteResult;

    public sealed record NotFound : TableLayoutWriteResult;

    public sealed record Invalid(string Code, string Message) : TableLayoutWriteResult;
}

public sealed class EffectiveTableLayoutService : IEffectiveTableLayoutService
{
    public const int MaxItems = 10;
    public const int MinSize = 44;
    public const int MaxSize = 400;
    public const int MaxNameLength = 64;

    private readonly AppDbContext _db;

    public EffectiveTableLayoutService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<EffectiveTableDto>> GetEffectiveLayoutAsync(
        Guid tenantId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var tables = await _db.PosTables
            .AsNoTracking()
            .Where(table => table.IsActive && table.TenantId == tenantId)
            .OrderBy(table => table.Number)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (tables.Count == 0)
            return Array.Empty<EffectiveTableDto>();

        var ids = tables.Select(table => table.Id).ToArray();
        var layouts = await _db.UserTableLayouts
            .AsNoTracking()
            .Where(layout => layout.TenantId == tenantId && layout.UserId == userId && ids.Contains(layout.PosTableId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var byTable = layouts.ToDictionary(layout => layout.PosTableId);
        var chromeNames = await ReadChromeNamesAsync(tenantId, cancellationToken).ConfigureAwait(false);

        return tables
            .Select(table => Merge(table, byTable.GetValueOrDefault(table.Id), chromeNames))
            .ToArray();
    }

    public async Task<TableLayoutWriteResult> ReplaceUserLayoutAsync(
        Guid tenantId,
        string userId,
        IReadOnlyList<UserTableLayoutItemRequest> items,
        CancellationToken cancellationToken = default)
    {
        if (items.Count > MaxItems)
        {
            return new TableLayoutWriteResult.Invalid(
                "TABLE_LAYOUT_TOO_LARGE",
                "A personal layout accepts at most 10 tables.");
        }

        if (items.Select(item => item.PosTableId).Distinct().Count() != items.Count)
        {
            return new TableLayoutWriteResult.Invalid(
                "TABLE_LAYOUT_DUPLICATE",
                "Each table may appear only once.");
        }

        foreach (var item in items)
        {
            var error = Validate(item);
            if (error is not null)
                return error;
        }

        var requestedIds = items.Select(item => item.PosTableId).ToArray();
        var tables = await _db.PosTables
            .Where(table => table.IsActive && table.TenantId == tenantId && requestedIds.Contains(table.Id))
            .Select(table => table.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (tables.Count != requestedIds.Length)
            return new TableLayoutWriteResult.NotFound();

        var existing = await _db.UserTableLayouts
            .Where(layout => layout.TenantId == tenantId && layout.UserId == userId && requestedIds.Contains(layout.PosTableId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var byTable = existing.ToDictionary(layout => layout.PosTableId);

        foreach (var item in items)
        {
            byTable.TryGetValue(item.PosTableId, out var row);
            if (IsInheritAll(item))
            {
                if (row is not null)
                    _db.UserTableLayouts.Remove(row);
                continue;
            }

            var name = NormalizeName(item.Name);
            var hasGeometry = HasGeometry(item);
            if (row is null)
            {
                _db.UserTableLayouts.Add(new UserTableLayout
                {
                    TenantId = tenantId,
                    UserId = userId,
                    PosTableId = item.PosTableId,
                    Name = name,
                    X = hasGeometry ? item.X : null,
                    Y = hasGeometry ? item.Y : null,
                    Width = hasGeometry ? item.Width : null,
                    Height = hasGeometry ? item.Height : null,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                });
                continue;
            }

            row.Name = name;
            row.X = hasGeometry ? item.X : null;
            row.Y = hasGeometry ? item.Y : null;
            row.Width = hasGeometry ? item.Width : null;
            row.Height = hasGeometry ? item.Height : null;
            row.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var effective = await GetEffectiveLayoutAsync(tenantId, userId, cancellationToken).ConfigureAwait(false);
        return new TableLayoutWriteResult.Ok(effective);
    }

    public async Task ClearUserLayoutAsync(
        Guid tenantId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var rows = await _db.UserTableLayouts
            .Where(layout => layout.TenantId == tenantId && layout.UserId == userId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (rows.Count > 0)
        {
            _db.UserTableLayouts.RemoveRange(rows);
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<bool> ClearUserLayoutForMemberAsync(
        Guid tenantId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var member = await _db.UserTenantMemberships
            .AsNoTracking()
            .AnyAsync(
                membership => membership.TenantId == tenantId && membership.UserId == userId && membership.IsActive,
                cancellationToken)
            .ConfigureAwait(false);
        if (!member)
            return false;

        await ClearUserLayoutAsync(tenantId, userId, cancellationToken).ConfigureAwait(false);
        return true;
    }

    internal static EffectiveTableDto Merge(
        PosTable table,
        UserTableLayout? layout,
        IReadOnlyList<string> chromeNames)
    {
        var userGeometry = layout?.X is not null
            && layout.Y is not null
            && layout.Width is not null
            && layout.Height is not null;

        var (name, nameFrom) = ResolveName(table, layout, chromeNames);
        return new EffectiveTableDto(
            table.Id,
            table.Number,
            name,
            userGeometry ? layout!.X!.Value : table.X,
            userGeometry ? layout!.Y!.Value : table.Y,
            userGeometry ? layout!.Width!.Value : table.Width,
            userGeometry ? layout!.Height!.Value : table.Height,
            nameFrom,
            userGeometry ? "user" : "tenant");
    }

    private static (string Name, string NameFrom) ResolveName(
        PosTable table,
        UserTableLayout? layout,
        IReadOnlyList<string> chromeNames)
    {
        var userName = NormalizeName(layout?.Name);
        if (userName is not null)
            return (userName, "user");

        var tenantName = NormalizeName(table.Name);
        if (tenantName is not null)
            return (tenantName, "tenant");

        if (table.Number >= 1 && table.Number <= chromeNames.Count)
        {
            var chromeName = NormalizeName(chromeNames[table.Number - 1]);
            if (chromeName is not null)
                return (chromeName, "chrome");
        }

        return ($"Tisch {table.Number}", "fallback");
    }

    private async Task<IReadOnlyList<string>> ReadChromeNamesAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var json = await _db.TenantVerticalOverrides
            .AsNoTracking()
            .Where(row => row.TenantId == tenantId)
            .Select(row => row.OverridesJson)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(json))
            return Array.Empty<string>();

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty(PosChromeKeys.ObjectName, out var chrome)
                || chrome.ValueKind != JsonValueKind.Object
                || !chrome.TryGetProperty(PosChromeKeys.TableNames, out var names)
                || names.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<string>();
            }

            var result = new List<string>(names.GetArrayLength());
            foreach (var entry in names.EnumerateArray())
            {
                result.Add(entry.ValueKind == JsonValueKind.String ? entry.GetString() ?? string.Empty : string.Empty);
            }

            return result;
        }
        catch (JsonException)
        {
            return Array.Empty<string>();
        }
    }

    private static TableLayoutWriteResult.Invalid? Validate(UserTableLayoutItemRequest item)
    {
        var name = item.Name?.Trim();
        if (name is { Length: > MaxNameLength })
        {
            return new TableLayoutWriteResult.Invalid(
                "TABLE_LAYOUT_NAME",
                "Table name must be at most 64 characters.");
        }

        var present = new[] { item.X, item.Y, item.Width, item.Height };
        var set = present.Count(value => value is not null);
        if (set is not 0 and not 4)
        {
            return new TableLayoutWriteResult.Invalid(
                "TABLE_LAYOUT_GEOMETRY",
                "Position and size must be sent together or omitted together.");
        }

        if (set == 4
            && (item.Width < MinSize || item.Width > MaxSize || item.Height < MinSize || item.Height > MaxSize))
        {
            return new TableLayoutWriteResult.Invalid(
                "TABLE_LAYOUT_SIZE",
                "Width and height must be between 44 and 400.");
        }

        return null;
    }

    private static bool HasGeometry(UserTableLayoutItemRequest item) =>
        item.X is not null && item.Y is not null && item.Width is not null && item.Height is not null;

    private static bool IsInheritAll(UserTableLayoutItemRequest item) =>
        NormalizeName(item.Name) is null && !HasGeometry(item);

    private static string? NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var trimmed = name.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
