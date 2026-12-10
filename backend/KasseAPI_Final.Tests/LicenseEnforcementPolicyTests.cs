using KasseAPI_Final.Configuration;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using Microsoft.Extensions.Hosting;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

[Collection("OpenApiExportWebHost")]
public sealed class LicenseEnforcementPolicyTests
{
    public LicenseEnforcementPolicyTests()
    {
        OpenApiExportHostGate.EnsureExportModeDisabled();
    }
    [Fact]
    public void ShouldDisableEnforcement_WhenLicenseDisabled_ReturnsTrue()
    {
        var env = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Production);
        var license = new LicenseOptions { Enabled = false };

        Assert.True(LicenseEnforcementPolicy.ShouldDisableEnforcement(env, licenseOptions: license));
    }

    [Fact]
    public void ShouldDisableEnforcement_InDevelopment_ReturnsTrue()
    {
        var env = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Development);

        Assert.True(LicenseEnforcementPolicy.ShouldDisableEnforcement(env));
    }

    [Fact]
    public void ShouldDisableEnforcement_InProductionWithDemoTse_ReturnsFalse()
    {
        // P0-4: Demo TSE must not disable license enforcement outside Development.
        var env = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Production);

        var tse = new TseOptions { TseMode = "Demo" };

        Assert.False(LicenseEnforcementPolicy.ShouldDisableEnforcement(env, tse));
    }

    [Fact]
    public void ShouldDisableEnforcement_InDevelopmentWithDemoTse_ReturnsTrue()
    {
        var env = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Development);

        var tse = new TseOptions { TseMode = "Demo" };

        Assert.True(LicenseEnforcementPolicy.ShouldDisableEnforcement(env, tse));
    }

    [Fact]
    public void ShouldDisableEnforcement_InStagingWithDemoTse_ReturnsFalse()
    {
        var env = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Staging);

        var tse = new TseOptions { TseMode = "Demo" };

        Assert.False(LicenseEnforcementPolicy.ShouldDisableEnforcement(env, tse));
    }

    [Fact]
    public void ShouldDisableEnforcement_InProductionDeviceMode_ReturnsFalse()
    {
        var env = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Production);

        var devMode = new Mock<IDevelopmentModeService>();
        devMode.Setup(x => x.ShouldBypassLicense()).Returns(false);

        Assert.False(LicenseEnforcementPolicy.ShouldDisableEnforcement(
            env,
            new TseOptions { TseMode = "Device" },
            devMode.Object));
    }

    [Fact]
#pragma warning disable CS0618
    public void GetMaxOfflineTransactions_InDevelopment_ReturnsUnlimited()
    {
        var env = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Development);

        Assert.Equal(
            LicenseEnforcementPolicy.MaxOfflineTransactionsUnlimited,
            LicenseEnforcementPolicy.GetMaxOfflineTransactionsPerCashRegister(env));
    }

    [Fact]
    public void GetMaxOfflineTransactions_InProduction_ReturnsConfiguredCap()
    {
        var env = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Production);

        var tse = new TseOptions { TseMode = "Device", MaxOfflineTransactionsPerCashRegister = 50 };

        Assert.Equal(50, LicenseEnforcementPolicy.GetMaxOfflineTransactionsPerCashRegister(env, tse));
    }

    [Fact]
    public void GetMaxOfflineTransactions_InProductionDemoTse_ReturnsConfiguredCap()
    {
        // P0-4: Demo TSE must not disable license enforcement outside Development.
        var env = Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Production);

        var tse = new TseOptions { TseMode = "Demo", MaxOfflineTransactionsPerCashRegister = 50 };

        Assert.Equal(
            LicenseEnforcementPolicy.MaxOfflineTransactionsProductionDefault,
            LicenseEnforcementPolicy.GetMaxOfflineTransactionsPerCashRegister(env, tse));
    }
#pragma warning restore CS0618
}
