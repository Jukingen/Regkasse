using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KasseAPI_Final.Models;

/// <summary>
/// Per-user override of a tenant <see cref="PosTable"/> tile.
/// Null name inherits the tenant name. Geometry is all-or-nothing: all four null inherits the tenant tile.
/// </summary>
[Table("user_table_layouts")]
public sealed class UserTableLayout : ITenantEntity
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("tenant_id")]
    public Guid TenantId { get; set; }

    public Tenant? Tenant { get; set; }

    [Required]
    [MaxLength(450)]
    [Column("user_id")]
    public string UserId { get; set; } = string.Empty;

    [Column("pos_table_id")]
    public Guid PosTableId { get; set; }

    public PosTable? PosTable { get; set; }

    [MaxLength(64)]
    [Column("name")]
    public string? Name { get; set; }

    [Column("x")]
    public int? X { get; set; }

    [Column("y")]
    public int? Y { get; set; }

    [Column("width")]
    public int? Width { get; set; }

    [Column("height")]
    public int? Height { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
