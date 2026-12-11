using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KasseAPI_Final.Models;

/// <summary>
/// Restaurant floor tile for one tenant. <see cref="Number"/> matches <c>Cart.TableNumber</c>.
/// Carts do not foreign-key this row, so existing carts keep working when a tile is missing.
/// </summary>
[Table("pos_tables")]
public sealed class PosTable : ITenantEntity
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("tenant_id")]
    public Guid TenantId { get; set; }

    public Tenant? Tenant { get; set; }

    /// <summary>1-based table number. Unique per tenant, including inactive rows.</summary>
    [Column("number")]
    public int Number { get; set; }

    [MaxLength(64)]
    [Column("name")]
    public string? Name { get; set; }

    [Column("x")]
    public int X { get; set; }

    [Column("y")]
    public int Y { get; set; }

    [Column("width")]
    public int Width { get; set; } = 120;

    [Column("height")]
    public int Height { get; set; } = 80;

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
