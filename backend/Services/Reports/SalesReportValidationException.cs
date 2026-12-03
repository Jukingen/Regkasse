namespace KasseAPI_Final.Services.Reports;

/// <summary>Caller-facing validation failure for sales and accounting report queries.</summary>
public sealed class SalesReportValidationException : Exception
{
    public SalesReportValidationException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
