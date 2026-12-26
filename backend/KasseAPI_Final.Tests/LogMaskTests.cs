using KasseAPI_Final.Logging;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class LogMaskTests
{
    [Theory]
    [InlineData("user@example.com", "u***@example.com")]
    [InlineData("a@b.co", "a***@b.co")]
    [InlineData("not-an-email", "***")]
    [InlineData("", "***")]
    public void MaskEmail_KeepsFirstCharacterAndDomain(string input, string expected)
    {
        Assert.Equal(expected, LogMask.MaskEmail(input));
    }

    [Theory]
    [InlineData(null, "unknown")]
    [InlineData("", "unknown")]
    [InlineData("   ", "unknown")]
    [InlineData("ab", "***")]
    [InlineData("cashier2", "ca***")]
    [InlineData("user@example.com", "us***@example.com")]
    public void MaskLoginIdentifier_UsesAuthTwoCharRule(string? input, string expected)
    {
        Assert.Equal(expected, LogMask.MaskLoginIdentifier(input));
    }
}
