using KasseAPI_Final.DTOs;
using KasseAPI_Final.Services;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class PaymentSplitPaymentTests
{
    [Fact]
    public void TryNormalize_WhenPaymentsMissing_LeavesSinglePaymentUntouched()
    {
        var request = new CreatePaymentRequest
        {
            TotalAmount = 10m,
            Payment = new PaymentMethodRequest { Method = "cash", TseRequired = true },
        };

        Assert.Null(PaymentSplitPayment.TryNormalize(request));
        Assert.Equal("cash", request.Payment.Method);
        Assert.Null(request.Payments);
    }

    [Fact]
    public void TryNormalize_WhenSplitDoesNotMatchTotal_Fails()
    {
        var request = new CreatePaymentRequest
        {
            TotalAmount = 10m,
            Payment = new PaymentMethodRequest { Method = "cash", TseRequired = true },
            Payments =
            [
                new PaymentMethodRequest { Method = "cash", Amount = 5m, Tendered = 5m },
                new PaymentMethodRequest { Method = "card", Amount = 4m },
            ],
        };

        var error = PaymentSplitPayment.TryNormalize(request);
        Assert.NotNull(error);
        Assert.Equal("SPLIT_TOTAL_MISMATCH", error!.DiagnosticCode);
    }

    [Fact]
    public void TryNormalize_WhenCashAndCardCoverTotal_SetsPrimaryCardAndCashGiven()
    {
        var request = new CreatePaymentRequest
        {
            TotalAmount = 70m,
            Payment = new PaymentMethodRequest { Method = "cash", TseRequired = true },
            Payments =
            [
                new PaymentMethodRequest { Method = "cash", Amount = 50m, Tendered = 50m },
                new PaymentMethodRequest { Method = "card", Amount = 20m },
            ],
        };

        Assert.Null(PaymentSplitPayment.TryNormalize(request));
        Assert.Equal("card", request.Payment.Method);
        Assert.Equal(50m, request.CashGiven);
        Assert.True(PaymentSplitPayment.IsSplit(request));
    }
}
