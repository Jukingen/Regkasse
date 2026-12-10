using KasseAPI_Final;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// P1-1: Staging may opt into FiskalyTseKeyProvider. Development stays on software; Production stays on Fiskaly.
/// </summary>
public sealed class TseKeyProviderEnvironmentTests
{
    private static bool Decide(string environmentName, bool? useFiskalyInStaging)
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(environmentName);
        var values = new Dictionary<string, string?>();
        if (useFiskalyInStaging is bool flag)
            values["Tse:UseFiskalyKeyProviderInStaging"] = flag ? "true" : "false";
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return ApplicationHost.ShouldUseFiskalyKeyProvider(env.Object, config);
    }

    [Fact]
    public void ShouldUseFiskalyKeyProvider_Production_ReturnsTrue()
    {
        Assert.True(Decide(Environments.Production, useFiskalyInStaging: null));
    }

    [Fact]
    public void ShouldUseFiskalyKeyProvider_Staging_Default_ReturnsFalse()
    {
        Assert.False(Decide(Environments.Staging, useFiskalyInStaging: null));
    }

    [Fact]
    public void ShouldUseFiskalyKeyProvider_Staging_FlagTrue_ReturnsTrue()
    {
        Assert.True(Decide(Environments.Staging, useFiskalyInStaging: true));
    }

    [Fact]
    public void ShouldUseFiskalyKeyProvider_Development_ReturnsFalse()
    {
        Assert.False(Decide(Environments.Development, useFiskalyInStaging: null));
    }

    [Fact]
    public void ShouldUseFiskalyKeyProvider_Development_FlagTrue_ReturnsFalse()
    {
        Assert.False(Decide(Environments.Development, useFiskalyInStaging: true));
    }
}
