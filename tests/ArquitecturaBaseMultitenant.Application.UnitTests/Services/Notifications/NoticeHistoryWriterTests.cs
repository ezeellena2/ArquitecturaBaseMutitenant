using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Services.Notifications;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Notifications;

/// <summary>Simula la transacción del productor y la relectura final antes de incorporar la novedad.</summary>
public sealed class NoticeHistoryWriterTests
{
    private readonly FakeLiveNoticeOutbox _live = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTenantContext _context = new() { TenantId = Guid.CreateVersion7(), TenantKind = TenantKind.Business };
    private readonly NoticeHistoryItem _item = new("decision", Guid.CreateVersion7(), Guid.CreateVersion7(),
        Guid.CreateVersion7(), Guid.CreateVersion7(), DateTime.UnixEpoch, "Solicitud", "S-000082");

    [Fact]
    public async Task Same_occurrence_keeps_the_first_labels_and_deadline_and_a_new_decision_gets_the_new_period()
    {
        var repo = new History(_context.RequiredTenantId, _item.UserId);
        var writer = new NoticeHistoryWriter(repo, _context, _live);
        Assert.True(await writer.AddAsync(_item, Ct));
        repo.Days = 30;
        Assert.False(await writer.AddAsync(_item with { Label = "Otro nombre" }, Ct));
        var first = Assert.Single(repo.Entries);
        Assert.Equal(_item.Label, first.Label);
        Assert.Equal(_item.SubjectLabel, first.SubjectLabel);
        Assert.Equal(_item.OccurredAtUtc.AddDays(90), first.ExpiresAtUtc);
        Assert.DoesNotContain(_item.Label, _item.ToString());
        repo.Member = repo.Member! with { PeriodId = Guid.CreateVersion7() };
        Assert.True(await writer.AddAsync(_item with { OccurrenceId = Guid.CreateVersion7() }, Ct));
        Assert.Equal(2, repo.Entries.Count);
        Assert.NotEqual(first.MembershipPeriodId, repo.Entries[1].MembershipPeriodId);
        Assert.Equal(_item.OccurredAtUtc.AddDays(30), repo.Entries[1].ExpiresAtUtc);
    }

    [Theory]
    [InlineData(MemberStatus.Inactive)]
    [InlineData(MemberStatus.Invited)]
    [InlineData(MemberStatus.Removed)]
    public async Task An_inactive_or_unaccepted_member_gets_nothing(MemberStatus status)
    {
        var repo = new History(_context.RequiredTenantId, _item.UserId);
        repo.Member = repo.Member! with { Status = status };
        Assert.False(await new NoticeHistoryWriter(repo, _context, _live).AddAsync(_item, Ct));
        Assert.Equal(0, repo.Attempts);
    }

    [Fact]
    public async Task No_recipient_wrong_account_missing_period_or_personal_access_never_reaches_insertion()
    {
        var repo = new History(_context.RequiredTenantId, Guid.CreateVersion7());
        var writer = new NoticeHistoryWriter(repo, _context, _live);
        Assert.False(await writer.AddAsync(_item, Ct));
        repo.Member = repo.Member! with { UserId = _item.UserId, PeriodId = Guid.Empty };
        Assert.False(await writer.AddAsync(_item, Ct));
        repo.Member = null;
        Assert.False(await writer.AddAsync(_item, Ct));
        repo.Member = new(Guid.CreateVersion7(), Guid.CreateVersion7(), _item.UserId, MemberStatus.Active);
        _context.TenantKind = TenantKind.Personal;
        Assert.False(await writer.AddAsync(_item, Ct));
        _context.TenantId = null;
        Assert.False(await writer.AddAsync(_item, Ct));
        Assert.Equal(0, repo.Attempts);
    }

    [Fact]
    public async Task Scope_change_while_waiting_and_revocation_before_staging_are_denied()
    {
        var repo = new History(_context.RequiredTenantId, _item.UserId);
        var writer = new NoticeHistoryWriter(repo, _context, _live);
        repo.BeforeAdd = () => repo.Member = repo.Member! with { Status = MemberStatus.Removed };
        Assert.False(await writer.AddAsync(_item, Ct));
        Assert.Equal(1, repo.Attempts);
        repo.Member = repo.Member! with { Status = MemberStatus.Active };
        repo.AfterLock = () => _context.TenantId = Guid.CreateVersion7();
        Assert.False(await writer.AddAsync(_item, Ct));
        Assert.Equal(1, repo.Attempts);
        Assert.Empty(repo.Entries);
    }

    private sealed class History(Guid tenant, Guid user) : INoticeHistoryRepository
    {
        public MemberPeriodRow? Member { get; set; } = new(Guid.CreateVersion7(), Guid.CreateVersion7(), user, MemberStatus.Active);
        public int Days { get; set; } = 90;
        public int Attempts { get; private set; }
        public List<NoticeEntry> Entries { get; } = [];
        public Action? AfterLock { get; set; }
        public Action? BeforeAdd { get; set; }

        public Task<(MemberPeriodRow? Member, int RetentionDays)> LockAsync(Guid tenantId, Guid userId, CancellationToken ct)
        {
            Assert.Equal(tenant, tenantId);
            AfterLock?.Invoke();
            return Task.FromResult((Member, Days));
        }

        public Task<bool> TryAddAsync(Guid tenantId, Guid userId, NoticeEntry entry, CancellationToken ct)
        {
            Attempts++;
            BeforeAdd?.Invoke();
            if (tenantId != tenant || Member is not { Status: MemberStatus.Active } current || current.UserId != userId
                || current.PeriodId != entry.MembershipPeriodId || Entries.Any(x => x.MembershipPeriodId == current.PeriodId
                    && x.Kind == entry.Kind && x.OccurrenceId == entry.OccurrenceId)) return Task.FromResult(false);
            Entries.Add(entry);
            return Task.FromResult(true);
        }

        public Task<NoticeEntry?> GetForUpdateAsync(Guid periodId, Guid entryId, CancellationToken ct) => throw new NotSupportedException();
    }
}
