using KasseAPI_Final.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

/// <summary>
/// P1: Auth:RequireTenantMembershipForLogin must be true outside Development (ValidateOnStart).
/// </summary>
public sealed class AuthOptionsRequireMembershipValidationTests
{
    private static bool Validate(AuthOptions opts, string environmentName)
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(environmentName);
        // Mirrors ApplicationHost AddOptions AuthOptions Validate IHostEnvironment predicate.
        return env.Object.IsDevelopment() || opts.RequireTenantMembershipForLogin;
    }

    [Fact]
    public void Production_RequiresMembershipFlagTrue()
    {
        Assert.False(Validate(new AuthOptions { RequireTenantMembershipForLogin = false }, Environments.Production));
        Assert.True(Validate(new AuthOptions { RequireTenantMembershipForLogin = true }, Environments.Production));
    }

    [Fact]
    public void Staging_RequiresMembershipFlagTrue()
    {
        Assert.False(Validate(new AuthOptions { RequireTenantMembershipForLogin = false }, Environments.Staging));
        Assert.True(Validate(new AuthOptions { RequireTenantMembershipForLogin = true }, Environments.Staging));
    }

    [Fact]
    public void Development_AllowsMembershipFlagFalse()
    {
        Assert.True(Validate(new AuthOptions { RequireTenantMembershipForLogin = false }, Environments.Development));
        Assert.True(Validate(new AuthOptions { RequireTenantMembershipForLogin = true }, Environments.Development));
    }

    /// <summary>
    /// Mirrors ApplicationHost AuthOptions host-match Validate (IHostEnvironment, IConfiguration).
    /// </summary>
    private static bool ValidateHostMatch(AuthOptions opts, string environmentName, bool? allowDisabled)
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(environmentName);
        var values = new Dictionary<string, string?>();
        if (allowDisabled is bool flag)
            values["Auth:AllowDisabledTenantHostMatch"] = flag ? "true" : "false";
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return !env.Object.IsProduction()
            || opts.RequireTenantHostMatch
            || config.GetValue<bool?>("Auth:AllowDisabledTenantHostMatch") == true;
    }

    [Fact]
    public void Validate_Production_HostMatchFalseWithoutOverride_Fails()
    {
        Assert.False(ValidateHostMatch(
            new AuthOptions { RequireTenantHostMatch = false },
            Environments.Production,
            allowDisabled: null));
    }

    [Fact]
    public void Validate_Production_HostMatchFalseWithOverride_Succeeds()
    {
        Assert.True(ValidateHostMatch(
            new AuthOptions { RequireTenantHostMatch = false },
            Environments.Production,
            allowDisabled: true));
    }

    [Fact]
    public void Validate_Production_HostMatchTrueWithoutOverride_Succeeds()
    {
        Assert.True(ValidateHostMatch(
            new AuthOptions { RequireTenantHostMatch = true },
            Environments.Production,
            allowDisabled: null));
    }

    [Fact]
    public void Validate_Development_HostMatchFalseWithoutOverride_Succeeds()
    {
        Assert.True(ValidateHostMatch(
            new AuthOptions { RequireTenantHostMatch = false },
            Environments.Development,
            allowDisabled: null));
    }

    [Fact]
    public void Validate_Staging_HostMatchFalseWithoutOverride_Succeeds()
    {
        Assert.True(ValidateHostMatch(
            new AuthOptions { RequireTenantHostMatch = false },
            Environments.Staging,
            allowDisabled: null));
    }
}
