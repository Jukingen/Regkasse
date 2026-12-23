using KasseAPI_Final.Authorization;
using KasseAPI_Final.Configuration;
using KasseAPI_Final.Data;
using KasseAPI_Final.Models;
using KasseAPI_Final.Services;
using KasseAPI_Final.Services.DataDeletion;
using KasseAPI_Final.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class DataDeletionServiceFlowTests
{
    private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OtherTenantId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task RequestDeletion_RequiresArchivedLicense_ThenIsIdempotentAndNotifies()
    {
        await using var harness = await Harness.CreateAsync(archived: false);
        var active = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.RequestDeletionAsync(TenantId, "mgr", " close ", CancellationToken.None));
        Assert.Contains("Archived", active.Message, StringComparison.OrdinalIgnoreCase);

        await harness.SetLicenseArchivedAsync();
        var first = await harness.Sut.RequestDeletionAsync(TenantId, "mgr", " close ", CancellationToken.None);
        var second = await harness.Sut.RequestDeletionAsync(TenantId, "mgr", "again", CancellationToken.None);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(TenantDataDeletionRequestStatuses.Pending, first.Status);
        Assert.Equal("close", first.Reason);
        harness.Notifications.Verify(
            n => n.SendAsync(
                It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<IReadOnlyList<string>>(),
                It.Is<string>(s => s.Contains("cafe", StringComparison.OrdinalIgnoreCase)),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Equal(first.Id, (await harness.Sut.GetLatestOpenDeletionAsync(TenantId))!.Id);
    }

    [Fact]
    public async Task RequestDeletion_RejectsMissingAndAlreadyPurgedTenant()
    {
        await using var harness = await Harness.CreateAsync(archived: true);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.RequestDeletionAsync(Guid.NewGuid(), "mgr", null, CancellationToken.None));

        await harness.MarkPurgedAsync();
        var purged = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.RequestDeletionAsync(TenantId, "mgr", null, CancellationToken.None));
        Assert.Contains("already purged", purged.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConfirmDeletion_WritesAuditAndSyncsLinkedRights()
    {
        await using var harness = await Harness.CreateAsync(archived: true);
        var requested = await harness.Sut.RequestDeletionAsync(TenantId, "mgr", "close", CancellationToken.None);
        var rightsId = Guid.NewGuid();
        await harness.SeedRightsAsync(new TenantDataRightsRequest
        {
            Id = rightsId,
            TenantId = TenantId,
            RequestType = TenantDataRightsRequestTypes.Delete,
            Status = TenantDataRightsRequestStatuses.PendingApproval,
            LinkedDeletionRequestId = requested.Id,
        });

        var confirmed = await harness.Sut.ConfirmDeletionAsync(TenantId, requested.Id, "sa");
        Assert.Equal(TenantDataDeletionRequestStatuses.Confirmed, confirmed.Status);
        Assert.NotNull(confirmed.PurgeEligibleAtUtc);

        var again = await harness.Sut.ConfirmDeletionAsync(TenantId, requested.Id, "sa");
        Assert.Equal(confirmed.Id, again.Id);

        await using var db = harness.Factory.CreateDbContext();
        var rights = await db.TenantDataRightsRequests.IgnoreQueryFilters().SingleAsync(r => r.Id == rightsId);
        Assert.Equal(TenantDataRightsRequestStatuses.Confirmed, rights.Status);
        harness.Audit.Verify(
            a => a.LogSystemOperationAsync(
                "TENANT_DATA_DELETION_CONFIRMED",
                It.IsAny<string>(),
                "sa",
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                TenantId,
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()),
            Times.Once);
    }

    [Fact]
    public async Task ConfirmDeletion_RejectsCrossTenantAndCancelled()
    {
        await using var harness = await Harness.CreateAsync(archived: true);
        var requested = await harness.Sut.RequestDeletionAsync(TenantId, "mgr", null, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.ConfirmDeletionAsync(OtherTenantId, requested.Id, "sa"));

        await harness.Sut.CancelDeletionAsync(TenantId, requested.Id, "mgr");
        var cancelled = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Sut.ConfirmDeletionAsync(TenantId, requested.Id, "sa"));
        Assert.Contains("cancelled", cancelled.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CancelDeletion_WritesAudit_AndIsIdempotent()
    {
        await using var harness = await Harness.CreateAsync(archived: true);
        var requested = await harness.Sut.RequestDeletionAsync(TenantId, "mgr", null, CancellationToken.None);
        var rightsId = Guid.NewGuid();
        await harness.SeedRightsAsync(new TenantDataRightsRequest
        {
            Id = rightsId,
            TenantId = TenantId,
            RequestType = TenantDataRightsRequestTypes.Delete,
            Status = TenantDataRightsRequestStatuses.PendingApproval,
            LinkedDeletionRequestId = requested.Id,
        });

        var cancelled = await harness.Sut.CancelDeletionAsync(TenantId, requested.Id, "mgr");
        var again = await harness.Sut.CancelDeletionAsync(TenantId, requested.Id, "mgr");
        Assert.Equal(TenantDataDeletionRequestStatuses.Cancelled, cancelled.Status);
        Assert.Equal(cancelled.Id, again.Id);
        Assert.Null(await harness.Sut.GetLatestOpenDeletionAsync(TenantId));

        await using var db = harness.Factory.CreateDbContext();
        var rights = await db.TenantDataRightsRequests.IgnoreQueryFilters().SingleAsync(r => r.Id == rightsId);
        Assert.Equal(TenantDataRightsRequestStatuses.Cancelled, rights.Status);
        harness.Audit.Verify(
            a => a.LogSystemOperationAsync(
                "TENANT_DATA_DELETION_CANCELLED",
                It.IsAny<string>(),
                "mgr",
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                TenantId,
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()),
            Times.Once);
    }

    [Fact]
    public async Task ExecutePurge_ReturnsTypedGuardFailures()
    {
        await using var harness = await Harness.CreateAsync(archived: true);
        Assert.Equal(
            DataDeletionErrorCodes.NotFound,
            (await harness.Sut.ExecutePurgeAsync(Guid.NewGuid(), "sa", TenantDataDeletionExecutedVia.Manual)).ErrorCode);

        var requested = await harness.Sut.RequestDeletionAsync(TenantId, "mgr", null, CancellationToken.None);
        Assert.Equal(
            DataDeletionErrorCodes.NotConfirmed,
            (await harness.Sut.ExecutePurgeAsync(requested.Id, "sa", TenantDataDeletionExecutedVia.Manual)).ErrorCode);

        await harness.Sut.ConfirmDeletionAsync(TenantId, requested.Id, "sa");
        Assert.Equal(
            DataDeletionErrorCodes.GracePeriodActive,
            (await harness.Sut.ExecutePurgeAsync(requested.Id, "sa", TenantDataDeletionExecutedVia.Manual)).ErrorCode);

        var listed = await harness.Sut.ListPurgeEligibleRequestIdsAsync();
        Assert.DoesNotContain(requested.Id, listed);

        await harness.BackdateConfirmationAsync(requested.Id, DateTime.UtcNow.AddDays(-8));
        await harness.SetLicenseActiveAsync();
        Assert.Equal(
            DataDeletionErrorCodes.NotArchived,
            (await harness.Sut.ExecutePurgeAsync(requested.Id, "sa", TenantDataDeletionExecutedVia.Manual)).ErrorCode);
    }

    [Fact]
    public async Task ExecutePurge_AfterGrace_PurgesPiiKeepsTenantAndAudits()
    {
        await using var harness = await Harness.CreateAsync(archived: true);
        var customerId = Guid.NewGuid();
        await harness.SeedCustomerAsync(customerId, "Max Mustermann", "max@test.at");
        var requested = await harness.Sut.RequestDeletionAsync(TenantId, "mgr", null, CancellationToken.None);
        await harness.Sut.ConfirmDeletionAsync(TenantId, requested.Id, "sa");
        await harness.BackdateConfirmationAsync(requested.Id, DateTime.UtcNow.AddDays(-8));

        var eligible = await harness.Sut.ListPurgeEligibleRequestIdsAsync();
        Assert.Contains(requested.Id, eligible);

        var result = await harness.Sut.ExecutePurgeAsync(
            requested.Id,
            "sa",
            TenantDataDeletionExecutedVia.Manual);
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(requested.Id, result.RequestId);
        Assert.NotNull(result.DeletedCounts);

        // EF InMemory rolls back the outer purge transaction on dispose; PII SaveChanges still persist.
        await using var db = harness.Factory.CreateDbContext();
        var tenant = await db.Tenants.IgnoreQueryFilters().SingleAsync(t => t.Id == TenantId);
        Assert.Null(tenant.Email);
        Assert.False(await db.Customers.IgnoreQueryFilters().AnyAsync(c => c.Id == customerId));

        harness.Audit.Verify(
            a => a.LogSystemOperationAsync(
                "TENANT_DATA_PURGED",
                It.IsAny<string>(),
                "sa",
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<AuditLogStatus>(),
                It.IsAny<string?>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>(),
                It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                It.IsAny<AuditEventType?>(),
                It.IsAny<Guid?>(),
                TenantId,
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<string?>()),
            Times.Once);
    }

    [Fact]
    public async Task RequestDeletion_SwallowsNotificationFailure()
    {
        await using var harness = await Harness.CreateAsync(archived: true);
        harness.Notifications
            .Setup(n => n.SendAsync(
                It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<IReadOnlyList<string>>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("smtp down"));

        var dto = await harness.Sut.RequestDeletionAsync(TenantId, "mgr", null, CancellationToken.None);
        Assert.Equal(TenantDataDeletionRequestStatuses.Pending, dto.Status);
    }

    private sealed class Harness : IAsyncDisposable
    {
        private readonly string _dbName;
        public required IDbContextFactory<AppDbContext> Factory { get; init; }
        public required DataDeletionService Sut { get; init; }
        public required Mock<IDataDeletionNotificationSender> Notifications { get; init; }
        public required Mock<IAuditLogService> Audit { get; init; }

        private Harness(string dbName) => _dbName = dbName;

        public static async Task<Harness> CreateAsync(bool archived)
        {
            var dbName = "Del_" + Guid.NewGuid().ToString("N");
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var factory = TenantTestDoubles.DbContextFactoryForTests(
                options,
                TenantTestDoubles.TenantAccessorReturning(null));
            await using (var db = factory.CreateDbContext())
            {
                db.Tenants.AddRange(
                    new Tenant
                    {
                        Id = TenantId,
                        Name = "Cafe",
                        Slug = "cafe",
                        IsActive = true,
                        LicenseValidUntilUtc = archived
                            ? DateTime.UtcNow.AddDays(-40)
                            : DateTime.UtcNow.AddDays(30),
                    },
                    new Tenant
                    {
                        Id = OtherTenantId,
                        Name = "Other",
                        Slug = "other",
                        IsActive = true,
                        LicenseValidUntilUtc = DateTime.UtcNow.AddDays(-40),
                    });
                await db.SaveChangesAsync();
            }

            var notifications = new Mock<IDataDeletionNotificationSender>();
            notifications.Setup(n => n.SendAsync(
                    It.IsAny<IReadOnlyList<string>>(),
                    It.IsAny<IReadOnlyList<string>>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            notifications.Setup(n => n.SendAsync(
                    It.IsAny<IReadOnlyList<string>>(),
                    It.IsAny<IReadOnlyList<string>>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var audit = new Mock<IAuditLogService>();
            audit.Setup(a => a.LogSystemOperationAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<AuditLogStatus>(), It.IsAny<string?>(),
                    It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>(),
                    It.IsAny<ImpersonationAuditContext.Snapshot?>(),
                    It.IsAny<AuditEventType?>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(),
                    It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()))
                .ReturnsAsync(new AuditLog());

            var users = CreateUserManagerMock();
            var sut = new DataDeletionService(
                factory,
                notifications.Object,
                audit.Object,
                users.Object,
                Options.Create(new EmailSmtpOptions()),
                NullLogger<DataDeletionService>.Instance);

            return new Harness(dbName)
            {
                Factory = factory,
                Sut = sut,
                Notifications = notifications,
                Audit = audit,
            };
        }

        public async Task SetLicenseArchivedAsync()
        {
            await using var db = Factory.CreateDbContext();
            var tenant = await db.Tenants.IgnoreQueryFilters().SingleAsync(t => t.Id == TenantId);
            tenant.LicenseValidUntilUtc = DateTime.UtcNow.AddDays(-40);
            await db.SaveChangesAsync();
        }

        public async Task SetLicenseActiveAsync()
        {
            await using var db = Factory.CreateDbContext();
            var tenant = await db.Tenants.IgnoreQueryFilters().SingleAsync(t => t.Id == TenantId);
            tenant.LicenseValidUntilUtc = DateTime.UtcNow.AddDays(30);
            await db.SaveChangesAsync();
        }

        public async Task MarkPurgedAsync()
        {
            await using var db = Factory.CreateDbContext();
            var tenant = await db.Tenants.IgnoreQueryFilters().SingleAsync(t => t.Id == TenantId);
            tenant.CustomerDataPurgedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        public async Task SeedRightsAsync(TenantDataRightsRequest row)
        {
            await using var db = Factory.CreateDbContext();
            db.TenantDataRightsRequests.Add(row);
            await db.SaveChangesAsync();
        }

        public async Task SeedCustomerAsync(Guid id, string name, string email)
        {
            await using var db = Factory.CreateDbContext();
            db.Customers.Add(new Customer
            {
                Id = id,
                TenantId = TenantId,
                Name = name,
                Email = email,
                IsActive = true,
            });
            await db.SaveChangesAsync();
        }

        public async Task BackdateConfirmationAsync(Guid requestId, DateTime confirmedAtUtc)
        {
            await using var db = Factory.CreateDbContext();
            var row = await db.TenantDataDeletionRequests.IgnoreQueryFilters().SingleAsync(r => r.Id == requestId);
            row.ConfirmedAtUtc = confirmedAtUtc;
            await db.SaveChangesAsync();
        }

        public ValueTask DisposeAsync()
        {
            _ = _dbName;
            return ValueTask.CompletedTask;
        }

        private static Mock<UserManager<ApplicationUser>> CreateUserManagerMock()
        {
            var store = new Mock<IUserStore<ApplicationUser>>();
            var mgr = new Mock<UserManager<ApplicationUser>>(
                store.Object,
                Options.Create(new IdentityOptions()),
                new PasswordHasher<ApplicationUser>(),
                new List<IUserValidator<ApplicationUser>>(),
                new List<IPasswordValidator<ApplicationUser>>(),
                new UpperInvariantLookupNormalizer(),
                new IdentityErrorDescriber(),
                null!,
                Mock.Of<ILogger<UserManager<ApplicationUser>>>());
            mgr.Setup(m => m.GetUsersInRoleAsync(It.IsAny<string>()))
                .ReturnsAsync(new List<ApplicationUser>());
            mgr.Setup(m => m.FindByIdAsync(It.IsAny<string>()))
                .ReturnsAsync((ApplicationUser?)null);
            mgr.Setup(m => m.IsInRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
                .ReturnsAsync(false);
            return mgr;
        }
    }
}
