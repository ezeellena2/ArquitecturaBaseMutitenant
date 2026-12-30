using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>La campana de la organización entrega una novedad por episodio solo al participante vigente.</summary>
public sealed class HelpdeskNotificationSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Replayed_facts_keep_one_stable_notice_per_episode_without_private_content()
    {
        var reader = new Reader();
        var first = reader.Fact;
        var next = first with { Revision = 2, OccurredAtUtc = DateTime.UnixEpoch.AddMinutes(2) };
        var reopened = next with { Episode = Guid.CreateVersion7(), Revision = 3, OccurredAtUtc = DateTime.UnixEpoch.AddMinutes(3) };
        var original = Assert.Single(await reader.ListAsync());
        reader.Rows = [first, first];
        Assert.Equal(original.Id, Assert.Single(await reader.ListAsync()).Id);
        reader.Rows = [first, next, next, reopened];
        var notices = await reader.ListAsync();
        Assert.Equal(2, notices.Count);
        Assert.Equal(2, notices.Select(row => row.Id).Distinct().Count());
        Assert.DoesNotContain(notices, row => row.Id == original.Id);
        Assert.Contains(notices, row => row.OccurredAtUtc == next.OccurredAtUtc);
        Assert.All(notices, item =>
        {
            Assert.Equal("helpdeskUpdates", item.Kind);
            Assert.Equal(ReturnUrls.Request(first.RequestId), item.Link);
            Assert.Empty(item.Params);
            Assert.False(item.Read);
            Assert.InRange(item.Id.Length, 1, NotificationItem.IdMaxLength);
        });
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("period")]
    [InlineData("module")]
    [InlineData("suspension")]
    public async Task Authority_is_checked_again_after_reading(string loss)
    {
        var reader = new Reader();
        reader.AfterRead = () =>
        {
            if (loss == "permission") reader.Actor.Granted = [Permissions.Helpdesk.ReadAll];
            if (loss == "period") reader.Actor.PeriodId = Guid.CreateVersion7();
            if (loss == "module") reader.Actor.Enabled = false;
            if (loss == "suspension") reader.Actor.Membership = MemberStatus.Inactive;
        };
        Assert.Empty(await reader.ListAsync());
        Assert.Equal(1, reader.Reads);
    }

    [Fact]
    public async Task Other_access_another_account_or_read_all_alone_cannot_query_the_personal_bell()
    {
        var reader = new Reader();
        var context = reader.Context;
        var source = new HelpdeskNotificationSource(reader.Actor.Guard, reader);
        Assert.Empty(await source.ListAsync(context with { Access = Access.Platform }, Ct));
        Assert.Empty(await source.ListAsync(context with { Access = Access.Consumer }, Ct));
        Assert.Empty(await source.ListAsync(context with { UserId = Guid.CreateVersion7() }, Ct));
        Assert.Empty(await source.ListAsync(context with { Permissions = [Permissions.Helpdesk.ReadAll] }, Ct));
        reader.Actor.CredentialId = Guid.CreateVersion7();
        Assert.Empty(await source.ListAsync(context, Ct));
        Assert.Equal(0, reader.Reads);
    }

    private sealed class Reader : IHelpdeskNoticeReader
    {
        public HelpdeskAccessFixture Actor { get; } = new();
        public NotificationContext Context => new(Actor.UserId, Access.Business, Actor.Granted);
        public HelpdeskNoticeRow Fact { get; } = new(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, DateTime.UnixEpoch);
        public IReadOnlyList<HelpdeskNoticeRow>? Rows { get; set; }
        public Action? AfterRead { get; set; }
        public int Reads { get; private set; }

        public Task<IReadOnlyList<NotificationItem>> ListAsync() =>
            new HelpdeskNotificationSource(Actor.Guard, this).ListAsync(Context, Ct);

        public Task<IReadOnlyList<HelpdeskNoticeRow>> ListUnseenAsync(HelpdeskMemberAccess member, int limit, CancellationToken ct)
        {
            Assert.Equal(Actor.TenantId, member.TenantId);
            Assert.Equal(Actor.UserId, member.UserId);
            Assert.Equal(Actor.PeriodId, member.PeriodId);
            Assert.Equal(NotificationListResponse.Limit, limit);
            Reads++;
            AfterRead?.Invoke();
            return Task.FromResult(Rows ?? [Fact]);
        }
    }
}
