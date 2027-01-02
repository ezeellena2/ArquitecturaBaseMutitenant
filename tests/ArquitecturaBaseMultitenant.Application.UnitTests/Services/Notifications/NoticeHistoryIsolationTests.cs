using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Services.Notifications;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Notifications;

/// <summary>Las bajas reciben el período anterior, aun desde un alcance técnico y tras un reingreso.</summary>
public sealed class NoticeHistoryIsolationTests
{
    private readonly Guid organization = Guid.CreateVersion7();
    private readonly Guid other = Guid.CreateVersion7();
    private readonly Guid member = Guid.CreateVersion7();
    private readonly Guid period = Guid.CreateVersion7();
    private readonly TenantContext tenant = new();
    private readonly Cleanup cleanup = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Departure_removes_only_the_period_that_ended_even_on_replay(bool accountDeletion)
    {
        using var scope = accountDeletion ? tenant.Enter(organization) : tenant.Enter(organization, TenantKind.Business);
        var participant = new NoticeEntriesMembershipEndParticipant(cleanup, tenant);
        var end = new MembershipEndContext(organization, member, period, Guid.CreateVersion7(),
            accountDeletion ? MemberRemovalReason.AccountDeleted : null);
        var reentry = Guid.CreateVersion7();
        cleanup.Rows.UnionWith([(member, period), (member, reentry)]);
        await participant.OnEndedAsync(end, TestContext.Current.CancellationToken);
        await participant.OnEndedAsync(end, TestContext.Current.CancellationToken);
        Assert.Equal((member, reentry), Assert.Single(cleanup.Rows));
    }

    [Fact]
    public async Task A_different_or_missing_scope_cannot_clean_the_period_and_an_invitation_has_no_period()
    {
        var participant = new NoticeEntriesMembershipEndParticipant(cleanup, tenant);
        var end = new MembershipEndContext(organization, member, period, Guid.CreateVersion7(), null);
        var ct = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<InvalidOperationException>(() => participant.OnEndedAsync(end, ct));
        using (tenant.Enter(other))
            await Assert.ThrowsAsync<InvalidOperationException>(() => participant.OnEndedAsync(end, ct));
        using (tenant.Enter(organization))
        {
            await participant.OnEndedAsync(end with { PeriodId = null, UserId = null }, ct);
            await Assert.ThrowsAsync<InvalidOperationException>(() => participant.OnEndedAsync(end with { PeriodId = Guid.Empty }, ct));
        }
        Assert.Equal(0, cleanup.Calls);
    }

    [Fact]
    public async Task Neither_cleanup_can_run_outside_the_callers_transaction()
    {
        using var scope = tenant.Enter(organization);
        await using var db = CreateContext();
        var repository = new NoticeEntryCleanupRepository(db, tenant, new MemberRepository(db, tenant));
        var ct = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.DeletePeriodAsync(member, period, ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.DeleteExpiredAsync(DateTime.UnixEpoch, 1, ct));
    }

    [Fact]
    public async Task A_pending_saved_entry_cannot_reappear_when_the_producer_commits_after_departure()
    {
        using var scope = tenant.Enter(organization);
        await using var db = CreateContext();
        var repository = new NoticeEntryCleanupRepository(db, tenant, new MemberRepository(db, tenant));
        var now = DateTime.UnixEpoch;
        NoticeEntry New(Guid id) => NoticeEntry.Create(id, "formApproved", Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), now, NoticeEntry.MinRetentionDays, "Compra", "S-82");
        var old = New(period);
        var current = New(Guid.CreateVersion7());
        Assert.True(old.SetSaved(true, now));
        db.Set<NoticeEntry>().AddRange(old, current);
        repository.DiscardPending(period);
        Assert.Same(current, Assert.Single(db.Set<NoticeEntry>().Local));
        Assert.Equal(EntityState.Detached, db.Entry(old).State);
    }

    [Fact]
    public async Task The_same_model_binds_the_active_organization_for_each_query()
    {
        await using var db = CreateContext();
        var query = db.Set<NoticeEntry>().Where(row => row.MembershipPeriodId == period);
        foreach (var id in new[] { organization, other })
        {
            using var scope = tenant.Enter(id, TenantKind.Business);
            var sql = query.ToQueryString();
            Assert.Contains(id.ToString(), sql);
            Assert.DoesNotContain((id == organization ? other : organization).ToString(), sql);
            Assert.Contains(period.ToString(), sql);
        }
    }

    private ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=localhost;Database=notices");
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, tenant);
    }

    private sealed class Cleanup : INoticeEntryCleanupRepository
    {
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsWithExpiredAsync(DateTime throughUtc, CancellationToken ct) => throw new NotSupportedException();
        public HashSet<(Guid Member, Guid Period)> Rows { get; } = [];
        public int Calls { get; private set; }

        public Task DeletePeriodAsync(Guid memberId, Guid periodId, CancellationToken ct)
        {
            Calls++;
            Rows.Remove((memberId, periodId));
            return Task.CompletedTask;
        }

        public Task<int> DeleteExpiredAsync(DateTime throughUtc, int batchSize, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
