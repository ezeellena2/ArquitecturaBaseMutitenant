using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Notifications;

public sealed class NoticeHistoryRepositoryTests
{
    [Fact]
    public async Task Both_steps_require_the_transaction_of_the_producer()
    {
        var tenant = new Organization(Guid.CreateVersion7());
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=localhost;Database=notices");
        options.UseOpenIddict<Guid>();
        await using var context = new ApplicationDbContext(options.Options, tenant);
        var history = new NoticeHistoryRepository(context, tenant, new MemberRepository(context, tenant),
            new MemberReader(context, tenant), new UnusedRetention());
        var userId = Guid.CreateVersion7();
        var entry = NoticeEntry.Create(Guid.CreateVersion7(), "formApproved", Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), 30, "Compra", "S-82");
        var ct = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<InvalidOperationException>(() => history.LockAsync(tenant.RequiredTenantId, userId, ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => history.TryAddAsync(tenant.RequiredTenantId, userId, entry, ct));
        Assert.Empty(context.Set<NoticeEntry>().Local);
    }

    [Fact]
    public void A_pending_occurrence_is_unique_only_within_its_period_and_kind()
    {
        var tenant = Guid.CreateVersion7();
        var period = Guid.CreateVersion7();
        var occurrence = Guid.CreateVersion7();
        var time = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        NoticeEntry New(Guid membership, Guid fact, string kind = "formApproved") =>
            NoticeEntry.Create(membership, kind, fact, Guid.CreateVersion7(), Guid.CreateVersion7(), time, 30, "Compra", "S-82");
        NoticeEntry[] pending = [New(period, occurrence)];
        Assert.True(NoticeHistoryRepository.IsPending(pending, tenant, New(period, occurrence)));
        Assert.False(NoticeHistoryRepository.IsPending(pending, tenant, New(period, Guid.CreateVersion7())));
        Assert.False(NoticeHistoryRepository.IsPending(pending, tenant, New(Guid.CreateVersion7(), occurrence)));
        Assert.False(NoticeHistoryRepository.IsPending(pending, tenant, New(period, occurrence, "formRejected")));
    }

    [Fact]
    public void Revalidation_never_adopts_another_organization_account_or_period()
    {
        var tenant = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        var period = Guid.CreateVersion7();
        var row = new MemberRow(tenant, user, MemberStatus.Active, UserStatus.Active, null, period);
        Assert.True(NoticeHistoryRepository.IsCurrent(row, tenant, user, period));
        Assert.False(NoticeHistoryRepository.IsCurrent(null, tenant, user, period));
        foreach (var other in new[]
        {
            row with { TenantId = Guid.CreateVersion7() }, row with { UserId = Guid.CreateVersion7() },
            row with { PeriodId = null }, row with { PeriodId = Guid.CreateVersion7() },
            row with { Status = MemberStatus.Inactive }, row with { Status = MemberStatus.Removed },
            row with { UserStatus = UserStatus.Suspended }, row with { UserStatus = UserStatus.PendingDeletion },
            row with { UserStatus = UserStatus.Deleted },
        })
            Assert.False(NoticeHistoryRepository.IsCurrent(other, tenant, user, period));
    }

    private sealed class Organization(Guid id) : ITenantContext
    {
        public Guid? TenantId => id;
        public TenantKind? TenantKind => Domain.Tenancy.TenantKind.Business;
        public Guid RequiredTenantId => id;
    }

    private sealed class UnusedRetention : INoticeHistoryRetentionReader
    {
        public Task<int> FindRetentionDaysAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
