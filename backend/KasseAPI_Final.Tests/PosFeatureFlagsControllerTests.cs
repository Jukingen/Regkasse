using KasseAPI_Final.Controllers;
using KasseAPI_Final.Services.FeatureFlags;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class PosFeatureFlagsControllerTests
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public void Allowlist_ContainsOnlyPosUiFlags()
    {
        Assert.Equal([FeatureFlagNames.EnableGastroExtraButtons], PosFeatureFlagAllowlist.Names);
        Assert.DoesNotContain(FeatureFlagNames.FiscalRksvAt, PosFeatureFlagAllowlist.Names);
        Assert.DoesNotContain(FeatureFlagNames.FiscalKassenSicherheitDe, PosFeatureFlagAllowlist.Names);
        Assert.DoesNotContain(FeatureFlagNames.EInvoicingEn16931, PosFeatureFlagAllowlist.Names);
        Assert.DoesNotContain(FeatureFlagNames.EnableNewPaymentFlow, PosFeatureFlagAllowlist.Names);
        Assert.DoesNotContain(FeatureFlagNames.EnableDepExportV2, PosFeatureFlagAllowlist.Names);
        Assert.DoesNotContain(FeatureFlagNames.EnableOnlineOrdersV2, PosFeatureFlagAllowlist.Names);
        Assert.DoesNotContain(FeatureFlagNames.EnableAutoAusfall, PosFeatureFlagAllowlist.Names);
    }

    [Fact]
    public void Get_WithoutTenant_Returns404()
    {
        var flags = new Mock<IFeatureFlagService>(MockBehavior.Strict);
        var controller = new PosFeatureFlagsController(
            flags.Object,
            TenantTestDoubles.TenantAccessorReturning(null));

        var result = controller.Get();

        Assert.IsType<NotFoundResult>(result.Result);
        flags.VerifyNoOtherCalls();
    }

    [Fact]
    public void Get_EmptyTenant_Returns404()
    {
        var flags = new Mock<IFeatureFlagService>(MockBehavior.Strict);
        var controller = new PosFeatureFlagsController(
            flags.Object,
            TenantTestDoubles.TenantAccessorReturning(Guid.Empty));

        var result = controller.Get();

        Assert.IsType<NotFoundResult>(result.Result);
        flags.VerifyNoOtherCalls();
    }

    [Fact]
    public void Get_ReturnsOnlyAllowlistedFlags_ForAmbientTenant()
    {
        var flags = new Mock<IFeatureFlagService>();
        flags.Setup(f => f.IsEnabled(FeatureFlagNames.EnableGastroExtraButtons, TenantA.ToString("D")))
            .Returns(true);

        var controller = new PosFeatureFlagsController(
            flags.Object,
            TenantTestDoubles.TenantAccessorReturning(TenantA));

        var result = controller.Get();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var payload = Assert.IsAssignableFrom<IReadOnlyDictionary<string, bool>>(ok.Value);
        Assert.Equal(PosFeatureFlagAllowlist.Names, payload.Keys);
        Assert.True(payload[FeatureFlagNames.EnableGastroExtraButtons]);
        Assert.DoesNotContain(FeatureFlagNames.FiscalRksvAt, payload.Keys);
        Assert.DoesNotContain(FeatureFlagNames.EnableNewPaymentFlow, payload.Keys);
        flags.Verify(
            f => f.IsEnabled(FeatureFlagNames.EnableGastroExtraButtons, TenantA.ToString("D")),
            Times.Once);
        flags.Verify(
            f => f.IsEnabled(It.Is<string>(name => name != FeatureFlagNames.EnableGastroExtraButtons), It.IsAny<string?>()),
            Times.Never);
    }

    [Fact]
    public void Get_UsesAmbientTenant_NotAnotherTenant()
    {
        var flags = new Mock<IFeatureFlagService>();
        flags.Setup(f => f.IsEnabled(FeatureFlagNames.EnableGastroExtraButtons, TenantA.ToString("D")))
            .Returns(false);
        flags.Setup(f => f.IsEnabled(FeatureFlagNames.EnableGastroExtraButtons, TenantB.ToString("D")))
            .Returns(true);

        var controller = new PosFeatureFlagsController(
            flags.Object,
            TenantTestDoubles.TenantAccessorReturning(TenantA));

        var result = controller.Get();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var payload = Assert.IsAssignableFrom<IReadOnlyDictionary<string, bool>>(ok.Value);
        Assert.False(payload[FeatureFlagNames.EnableGastroExtraButtons]);
        flags.Verify(
            f => f.IsEnabled(FeatureFlagNames.EnableGastroExtraButtons, TenantA.ToString("D")),
            Times.Once);
        flags.Verify(
            f => f.IsEnabled(FeatureFlagNames.EnableGastroExtraButtons, TenantB.ToString("D")),
            Times.Never);
    }
}
