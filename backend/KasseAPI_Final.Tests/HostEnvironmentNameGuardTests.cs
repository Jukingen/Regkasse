using KasseAPI_Final.Configuration;
using Microsoft.Extensions.Hosting;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class HostEnvironmentNameGuardTests
{
    private static IHostEnvironment Env(string name)
    {
        var env = new Mock<IHostEnvironment>();
        env.Setup(e => e.EnvironmentName).Returns(name);
        return env.Object;
    }

    [Fact]
    public void ThrowIfUnknown_WithProd_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            HostEnvironmentNameGuard.ThrowIfUnknown(Env("Prod"), openApiExportMode: false));

        Assert.Contains("Prod", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Development", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Production", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Staging", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThrowIfUnknown_WithProduction_DoesNotThrow()
    {
        HostEnvironmentNameGuard.ThrowIfUnknown(Env("Production"), openApiExportMode: false);
    }

    [Fact]
    public void ThrowIfUnknown_WithOpenApiExport_DoesNotThrow()
    {
        HostEnvironmentNameGuard.ThrowIfUnknown(Env("Prod"), openApiExportMode: true);
    }
}
