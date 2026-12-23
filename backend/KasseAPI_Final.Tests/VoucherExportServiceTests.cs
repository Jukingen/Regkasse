using System.Text;
using System.Text.Json;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.Vouchers;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class VoucherExportServiceTests
{
    private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OtherTenantId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task ExportAsync_Json_IsTenantScopedAndOmitsCodeHash()
    {
        await using var db = CreateDb();
        var own = await SeedAsync(db, TenantId, "OWNCODE99", "****OWN9", VoucherStatus.Active, remaining: 12.5m);
        await SeedAsync(db, OtherTenantId, "OTHERCODE", "****HER0", VoucherStatus.Active, remaining: 9m);
        var sut = CreateSut(db);

        var result = await sut.ExportAsync(TenantId, "cafe", "json");

        Assert.Equal(1, result.RowCount);
        Assert.Equal("application/json", result.ContentType);
        Assert.StartsWith("voucher_", result.FileName, StringComparison.Ordinal);
        Assert.EndsWith(".json", result.FileName, StringComparison.OrdinalIgnoreCase);

        var json = Encoding.UTF8.GetString(result.Content);
        Assert.Contains(own.Id.ToString(), json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(own.CodeHash, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("OWNCODE99", json, StringComparison.Ordinal);
        Assert.DoesNotContain("OTHERCODE", json, StringComparison.Ordinal);
        using var doc = JsonDocument.Parse(result.Content);
        var row = Assert.Single(doc.RootElement.EnumerateArray());
        Assert.Equal("****OWN9", row.GetProperty("maskedCode").GetString());
        Assert.Equal(12.5m, row.GetProperty("remainingAmount").GetDecimal());
        Assert.False(row.TryGetProperty("codeHash", out _));
    }

    [Fact]
    public async Task ExportAsync_Csv_FiltersStatusAndRedactsUnmaskedHint()
    {
        await using var db = CreateDb();
        await SeedAsync(db, TenantId, "ACTV1234", "ACTV1234", VoucherStatus.Active, remaining: 10m);
        await SeedAsync(
            db,
            TenantId,
            "CANC5678",
            "****5678",
            VoucherStatus.Cancelled,
            remaining: 0m,
            cancellationReason: "dup, reprint");
        var sut = CreateSut(db);

        var result = await sut.ExportAsync(TenantId, "cafe", "csv", statusFilter: "cancelled");

        Assert.Equal(1, result.RowCount);
        Assert.Equal("text/csv", result.ContentType);
        var csv = Encoding.UTF8.GetString(result.Content);
        Assert.Contains("MaskedCode", csv, StringComparison.Ordinal);
        Assert.Contains("****5678", csv, StringComparison.Ordinal);
        Assert.Contains("\"dup, reprint\"", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("ACTV1234", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("CANC5678", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportAsync_UnknownStatusFilter_ExportsAllTenantRows()
    {
        await using var db = CreateDb();
        await SeedAsync(db, TenantId, "ONE11111", "****1111", VoucherStatus.Active, remaining: 5m);
        await SeedAsync(db, TenantId, "TWO22222", "****2222", VoucherStatus.Redeemed, remaining: 0m);
        var sut = CreateSut(db);

        var result = await sut.ExportAsync(TenantId, "cafe", "json", statusFilter: "not-a-status");
        Assert.Equal(2, result.RowCount);
    }

    [Fact]
    public async Task ExportAsync_UnknownFormat_FallsBackToJson()
    {
        await using var db = CreateDb();
        await SeedAsync(db, TenantId, "FMT33333", "****3333", VoucherStatus.Active, remaining: 3m);
        var sut = CreateSut(db);

        var result = await sut.ExportAsync(TenantId, "cafe", "xlsx");
        Assert.Equal(1, result.RowCount);
        Assert.EndsWith(".json", result.FileName, StringComparison.OrdinalIgnoreCase);
    }

    private static VoucherExportService CreateSut(AppDbContext db) =>
        new(db, new FileNamingService(NullCurrentTenantAccessor.Instance), NullLogger<VoucherExportService>.Instance);

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("VoucherExp_" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(TenantId));
    }

    private static async Task<Voucher> SeedAsync(
        AppDbContext db,
        Guid tenantId,
        string code,
        string masked,
        VoucherStatus status,
        decimal remaining,
        string? cancellationReason = null)
    {
        var normalized = VoucherCodeHasher.NormalizeCode(code);
        var voucher = new Voucher
        {
            TenantId = tenantId,
            CodeHash = VoucherCodeHasher.HashNormalized(normalized),
            MaskedCode = masked,
            InitialAmount = Math.Max(remaining, 10m),
            RemainingAmount = remaining,
            Currency = "EUR",
            Status = status,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            ExpiresAtUtc = DateTime.UtcNow.AddYears(1),
            CreatedByUserId = "seed",
            CreatedAtUtc = DateTime.UtcNow,
            CancelledAtUtc = status == VoucherStatus.Cancelled ? DateTime.UtcNow : null,
            CancellationReason = cancellationReason,
        };
        db.Vouchers.Add(voucher);
        await db.SaveChangesAsync();
        return voucher;
    }
}
