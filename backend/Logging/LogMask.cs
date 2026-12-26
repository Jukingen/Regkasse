using KasseAPI_Final.Services.Email;

namespace KasseAPI_Final.Logging;

/// <summary>
/// Log-safe PII masks for controller diagnostics.
/// Email logs use <see cref="EmailLogMask"/> (first character + domain).
/// Login identifiers keep the Auth two-character rule.
/// </summary>
public static class LogMask
{
    /// <summary>Delegates to <see cref="EmailLogMask.Mask"/>.</summary>
    public static string MaskEmail(string? email) => EmailLogMask.Mask(email);

    /// <summary>
    /// Empty/whitespace → <c>unknown</c>.
    /// Values containing <c>@</c> use the Auth two-character email rule.
    /// Usernames of length ≤ 2 → <c>***</c>; otherwise first two characters + <c>***</c>.
    /// </summary>
    public static string MaskLoginIdentifier(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
            return "unknown";

        return identifier.Contains('@', StringComparison.Ordinal)
            ? MaskEmailTwoChar(identifier)
            : identifier.Length <= 2
                ? "***"
                : $"{identifier[..2]}***";
    }

    /// <summary>Auth login-identifier email rule: first two characters + <c>***</c> + domain.</summary>
    private static string MaskEmailTwoChar(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return "unknown";

        var atIndex = email.IndexOf('@');
        if (atIndex <= 1)
            return "***";

        var prefix = email[..Math.Min(2, atIndex)];
        var domain = atIndex < email.Length - 1 ? email[atIndex..] : string.Empty;
        return $"{prefix}***{domain}";
    }
}
