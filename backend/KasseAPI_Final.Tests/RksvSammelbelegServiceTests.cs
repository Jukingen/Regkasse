using System.Text.Json;
using KasseAPI_Final.Constants;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public class RksvSammelbelegServiceTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"Sammelbeleg_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, TenantTestDoubles.TenantAccessorReturning(SystemTenantIds.Platform));
    }

    [Fact]
    public async Task Create_SignsOneSammelbelegForThreeOutageSales_AndAdvancesChainByOne()
    {
        await using var db = CreateContext();
        var (registerId, episodeId) = await SeedOutageSalesAsync(db, [10m, 12.5m, 7.5m]);
        var chain = new SignatureChainState
        {
            Id = Guid.NewGuid(),
            TenantId = SystemTenantIds.Platform,
            CashRegisterId = registerId,
            LastSignature = "prev-sig",
            LastCounter = 4,
            LastTurnoverCounterCents = 1000,
            UpdatedAt = DateTime.UtcNow,
        };
        db.SignatureChainState.Add(chain);
        await db.SaveChangesAsync();

        var signedGross = 0m;
        var tse = new Mock<ITseService>();
        tse.Setup(x => x.CreateInvoiceSignatureAsync(
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<decimal>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<string?>(),
                It.IsAny<IDbContextTransaction?>()))
            .Callback<Guid, string, decimal, string, string?, DateTime?, string?, IDbContextTransaction?>((_, _, total, _, _, _, _, _) =>
            {
                signedGross = total;
                var row = db.SignatureChainState.Single(s => s.CashRegisterId == registerId);
                row.LastCounter += 1;
                row.LastSignature = "sammel-sig";
                row.LastTurnoverCounterCents += (long)Math.Round(total * 100m, MidpointRounding.AwayFromZero);
            })
            .ReturnsAsync(new TseSignatureResult("eyJhbGci.sammel.c2ln", "prev-sig"));
        tse.Setup(x => x.GetTseCertificateInfoAsync(It.IsAny<string>()))
            .ReturnsAsync(new TseCertificateInfo { CertificateNumber = "cert-test" });

        var seq = new Mock<IReceiptSequenceService>();
        seq.Setup(x => x.AllocateNextBelegNrInTransactionAsync(
                It.IsAny<IDbContextTransaction>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<DateTime>()))
            .ReturnsAsync("AT-KASSE-01-SAMMEL-1");

        var result = await CreateService(db, tse, seq).CreateAsync(episodeId, registerId, "manager-1");

        Assert.True(result.Created);
        Assert.Equal(30m, result.GrossTotal);
        Assert.Equal(30m, signedGross);
        Assert.Equal(6m, result.TaxTotal);
        Assert.Equal(3, result.OutageReceiptCount);
        Assert.Equal("AT-KASSE-01-SAMMEL-1", result.ReceiptNumber);

        var sammel = await db.PaymentDetails.AsNoTracking().SingleAsync(p => p.Id == result.PaymentId);
        Assert.Equal(RksvSpecialReceiptKinds.Sammelbeleg, sammel.RksvSpecialReceiptKind);
        Assert.Equal(episodeId, sammel.RksvAusfallEpisodeId);
        Assert.False(sammel.OutageFlag);
        Assert.Equal("eyJhbGci.sammel.c2ln", sammel.TseSignature);
        Assert.Equal(30m, sammel.TotalAmount);

        var outageRows = await db.PaymentDetails.AsNoTracking().Where(p => p.OutageFlag).ToListAsync();
        Assert.Equal(3, outageRows.Count);
        Assert.All(outageRows, row =>
        {
            Assert.Equal(string.Empty, row.TseSignature);
            Assert.Equal(sammel.Id, row.CoveredBySammelbelegPaymentId);
        });

        var chainAfter = await db.SignatureChainState.AsNoTracking().SingleAsync(s => s.CashRegisterId == registerId);
        Assert.Equal(5, chainAfter.LastCounter);
        Assert.Equal("sammel-sig", chainAfter.LastSignature);
        Assert.Equal(1000 + 3000, chainAfter.LastTurnoverCounterCents);

        tse.Verify(x => x.CreateInvoiceSignatureAsync(
            registerId,
            "AT-KASSE-01-SAMMEL-1",
            30m,
            "KASSE-01",
            It.IsAny<string?>(),
            It.IsAny<DateTime?>(),
            It.IsAny<string?>(),
            It.IsAny<IDbContextTransaction?>()), Times.Once);
    }

    private static RksvSammelbelegService CreateService(
        AppDbContext db,
        Mock<ITseService> tse,
        Mock<IReceiptSequenceService> seq)
    {
        var company = new CompanyProfileOptions
        {
            CompanyName = "Test GmbH",
            TaxNumber = "ATU12345678",
            Street = "S1",
            ZipCode = "1010",
            City = "Wien",
            FooterText = "",
        };
        var receipts = new ReceiptService(
            db,
            Mock.Of<ILogger<ReceiptService>>(),
            tse.Object,
            TenantTestDoubles.CompanyProfileProviderReturning(company),
            Mock.Of<IUserService>(),
            TenantTestDoubles.PrimaryTenantResolver,
            TenantTestDoubles.ProductionHostEnvironment);
        return new RksvSammelbelegService(
            db,
            tse.Object,
            seq.Object,
            receipts,
            TenantTestDoubles.PrimaryTenantResolver,
            TenantTestDoubles.CompanyProfileProviderReturning(company),
            Mock.Of<ILogger<RksvSammelbelegService>>());
    }

    private static async Task<(Guid RegisterId, Guid EpisodeId)> SeedOutageSalesAsync(
        AppDbContext db,
        decimal[] grossAmounts)
    {
        TenantTestDoubles.EnsurePlatformTenant(db);
        db.Customers.Add(new Customer
        {
            Id = WalkInCustomerConstants.GuestCustomerId,
            Name = "Gast",
            Email = "gast@test",
            Phone = "0",
            IsActive = true,
        });
        var registerId = Guid.NewGuid();
        db.CashRegisters.Add(new CashRegister
        {
            TenantId = SystemTenantIds.Platform,
            Id = registerId,
            RegisterNumber = "KASSE-01",
            Location = "T",
            StartingBalance = 0,
            CurrentBalance = 0,
            LastBalanceUpdate = DateTime.UtcNow,
            Status = RegisterStatus.Open,
            CreatedAt = DateTime.UtcNow,
            IsActive = true,
        });
        var episode = new RksvAusfallEpisode
        {
            TenantId = SystemTenantIds.Platform,
            EpisodeType = RksvAusfallEpisodeTypes.Kasse,
            OperationKind = RksvAusfallOperationKinds.Ausfall,
            Begruendung = "NETZWERK_AUSFALL",
            BeginnUtc = DateTimeOffset.UtcNow.AddHours(-2),
            Status = RksvAusfallEpisodeStatuses.Suggested,
            CashRegisterId = registerId,
            IsActiveOutage = true,
            CreatedBy = "user1",
        };
        db.RksvAusfallEpisodes.Add(episode);

        var taxes = new[] { 2m, 2.5m, 1.5m };
        for (var i = 0; i < grossAmounts.Length; i++)
        {
            var taxKey = i == 2 ? "reduced" : "standard";
            var paymentId = Guid.NewGuid();
            var issued = DateTime.UtcNow.AddMinutes(-30 + i);
            db.PaymentDetails.Add(new PaymentDetails
            {
                Id = paymentId,
                CustomerId = WalkInCustomerConstants.GuestCustomerId,
                CustomerName = "Gast",
                TableNumber = 1,
                CashierId = "cashier",
                TotalAmount = grossAmounts[i],
                TaxAmount = taxes[i],
                PaymentMethodRaw = "0",
                Steuernummer = "ATU12345678",
                CashRegisterId = registerId,
                TseSignature = string.Empty,
                OutageFlag = true,
                TaxDetails = JsonDocument.Parse($"{{\"{taxKey}\":{taxes[i].ToString(System.Globalization.CultureInfo.InvariantCulture)}}}"),
                PaymentItems = JsonDocument.Parse("[]"),
                ReceiptNumber = $"OUT-{i + 1}",
                CreatedAt = issued,
                IsActive = true,
            });
            db.Receipts.Add(new Receipt
            {
                ReceiptId = Guid.NewGuid(),
                PaymentId = paymentId,
                ReceiptNumber = $"OUT-{i + 1}",
                IssuedAt = issued,
                CashierId = "cashier",
                CashRegisterId = registerId,
                TenantId = SystemTenantIds.Platform,
                SubTotal = grossAmounts[i] - taxes[i],
                TaxTotal = taxes[i],
                GrandTotal = grossAmounts[i],
                IsOutageReceipt = true,
                CreatedAt = issued,
            });
        }

        await db.SaveChangesAsync();
        return (registerId, episode.Id);
    }
}
