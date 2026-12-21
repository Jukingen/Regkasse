using KasseAPI_Final.DTOs;
using KasseAPI_Final.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// Direct mapping of PostgreSQL commit failures. The handler tests cover the replay path;
/// these cases lock the predicates and diagnostic codes used by storno, refund, and sale commit.
/// </summary>
public sealed class PaymentCommitFailureMapperTests
{
    [Fact]
    public void ToDailyAllowanceConflictResult_IsDeterministicRetryMessage()
    {
        var result = PaymentCommitFailureMapper.ToDailyAllowanceConflictResult();

        Assert.False(result.Success);
        Assert.Equal("BENEFIT_DAILY_ALLOWANCE_CONFLICT", result.DiagnosticCode);
        Assert.Contains("Daily allowance was used at another terminal", result.Message, StringComparison.Ordinal);
        Assert.Contains("Benefit daily allowance concurrency conflict", result.Errors);
    }

    [Fact]
    public void IsIdempotencyKeyViolation_MatchesNestedPaymentKey_AndIgnoresOtherStates()
    {
        Assert.True(PaymentCommitFailureMapper.IsIdempotencyKeyViolation(
            Unique("IX_payment_details_idempotency_key")));
        Assert.False(PaymentCommitFailureMapper.IsIdempotencyKeyViolation(
            Unique("IX_payment_details_idempotency_key", "23503")));
        Assert.False(PaymentCommitFailureMapper.IsIdempotencyKeyViolation(
            new DbUpdateException("save failed")));
        Assert.False(PaymentCommitFailureMapper.IsIdempotencyKeyViolation(
            Unique(null)));
    }

    [Fact]
    public void IsVoucherLedgerIdempotencyConstraintViolation_RequiresVoucherLedgerIndex()
    {
        Assert.True(PaymentCommitFailureMapper.IsVoucherLedgerIdempotencyConstraintViolation(
            Unique("IX_voucher_ledger_entries_idempotency_key")));
        Assert.False(PaymentCommitFailureMapper.IsVoucherLedgerIdempotencyConstraintViolation(
            Unique("IX_payment_details_idempotency_key")));
    }

    [Fact]
    public void IsCancelIdempotencyKeyViolation_RequiresCancelAndIdempotencyInConstraintName()
    {
        Assert.True(PaymentCommitFailureMapper.IsCancelIdempotencyKeyViolation(
            Unique("IX_payment_details_cancel_idempotency_key")));
        Assert.False(PaymentCommitFailureMapper.IsCancelIdempotencyKeyViolation(
            Unique("IX_payment_details_idempotency_key")));
        Assert.False(PaymentCommitFailureMapper.IsCancelIdempotencyKeyViolation(
            Unique("IX_payment_details_cancel_key")));
    }

    [Fact]
    public void IsStornoUniqueViolation_MatchesOneStornoIndex()
    {
        Assert.True(PaymentCommitFailureMapper.IsStornoUniqueViolation(
            Unique("IX_payment_details_one_storno_per_original")));
        Assert.False(PaymentCommitFailureMapper.IsStornoUniqueViolation(
            Unique("IX_payment_details_idempotency_key")));
    }

    [Fact]
    public void IsBenefitDailyUsageConflict_MatchesBenefitIndex()
    {
        Assert.True(PaymentCommitFailureMapper.IsBenefitDailyUsageConflict(
            Unique("IX_benefit_daily_usage")));
        Assert.False(PaymentCommitFailureMapper.IsBenefitDailyUsageConflict(
            Unique("IX_unrelated_unique")));
    }

    [Fact]
    public void TryGetPostgresException_WalksInnerExceptions()
    {
        var postgres = Postgres("23505", "IX_receipts_receipt_number");
        var wrapped = new InvalidOperationException("outer", new DbUpdateException("save failed", postgres));

        Assert.True(PaymentCommitFailureMapper.TryGetPostgresException(wrapped, out var found));
        Assert.Same(postgres, found);
        Assert.False(PaymentCommitFailureMapper.TryGetPostgresException(
            new InvalidOperationException("no postgres"), out _));
    }

    [Theory]
    [InlineData("IX_voucher_ledger_entries_idempotency_key", "23505", "VOUCHER_LEDGER_IDEMPOTENCY_CONFLICT")]
    [InlineData("IX_payment_details_idempotency_key", "23505", "DUPLICATE_IDEMPOTENCY_KEY")]
    [InlineData("IX_receipts_receipt_number", "23505", "RECEIPT_NUMBER_CONFLICT")]
    [InlineData("IX_unrelated_unique", "23505", "UNIQUE_VIOLATION")]
    [InlineData("FK_payment_customer", "23503", "FOREIGN_KEY_VIOLATION")]
    [InlineData("CK_voucher_remaining_amount", "23514", "CHECK_VIOLATION")]
    public void TryMapPaymentCommitPostgresException_MapsKnownSqlStates(
        string constraint,
        string sqlState,
        string diagnosticCode)
    {
        var mapped = PaymentCommitFailureMapper.TryMapPaymentCommitPostgresException(
            Postgres(sqlState, constraint),
            out PaymentResult result);

        Assert.True(mapped);
        Assert.False(result.Success);
        Assert.True(result.IsDeterministicFailure);
        Assert.Equal(diagnosticCode, result.DiagnosticCode);
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void TryMapPaymentCommitPostgresException_UnknownSqlState_ReturnsFalse()
    {
        var mapped = PaymentCommitFailureMapper.TryMapPaymentCommitPostgresException(
            Postgres("40001", "serialization"),
            out var result);

        Assert.False(mapped);
        Assert.Null(result);
    }

    private static DbUpdateException Unique(string? constraint, string sqlState = "23505") =>
        new("save failed", Postgres(sqlState, constraint));

    private static PostgresException Postgres(string sqlState, string? constraint) =>
        new("constraint", "ERROR", "ERROR", sqlState, constraintName: constraint);
}
