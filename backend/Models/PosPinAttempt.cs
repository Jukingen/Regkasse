using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KasseAPI_Final.Models;

/// <summary>
/// Per-cashier POS PIN failure counter and lockout expiry.
/// One row per (<see cref="TenantId"/>, <see cref="UserId"/>).
/// </summary>
[Table("pos_pin_attempts")]
public sealed class PosPinAttempt : ITenantEntity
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

    [Column("failed_count")]
    public int FailedCount { get; set; }

    [Column("last_failed_at_utc")]
    public DateTime? LastFailedAtUtc { get; set; }

    [Column("locked_until_utc")]
    public DateTime? LockedUntilUtc { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    [Column("is_active")]
    public bool IsActive { get; set; } = true;
}
