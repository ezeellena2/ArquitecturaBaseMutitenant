using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>La decisión de salida se vuelve a tomar por destinatario y episodio, incluso en reentregas.</summary>
public sealed class HelpdeskNoticePreferenceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("organization")]
    [InlineData("account")]
    [InlineData("period")]
    [InlineData("request")]
    [InlineData("episode")]
    [InlineData("participant")]
    [InlineData("private")]
    [InlineData("permission")]
    [InlineData("module")]
    [InlineData("withdrawn")]
    [InlineData("covered")]
    [InlineData("uncertain")]
    [InlineData("cancelled")]
    [InlineData("failed")]
    [InlineData("deleted")]
    public async Task A_stale_envelope_is_not_authority(string change)
    {
        var scene = new Scene();
        var row = scene.Row;
        var key = row.Target;
        Assert.NotNull(await scene.AuthorizeAsync(key, Ct));
        var other = Guid.NewGuid();
        scene.Row = change switch
        {
            "organization" => row with { Member = row.Member with { TenantId = other } },
            "account" => row with { Member = row.Member with { UserId = other } },
            "period" => row with { Member = row.Member with { PeriodId = other } },
            "request" => row with { Target = key with { RequestId = other } },
            "episode" => row with { Target = key with { Episode = other } },
            "participant" => row with { Participates = false },
            "private" => row with { Scope = row.Scope with { AuthorId = other } },
            "permission" => row with { Member = row.Member with { CanRequest = false, CanReadAll = true } },
            "module" => row with { Enabled = false },
            "withdrawn" => row with { Facts = [row.Facts[0] with { Withdrawn = true }] },
            "covered" => row with { State = OutboxStatus.Sent },
            "failed" => row with { State = OutboxStatus.Failed },
            "cancelled" => row with { State = OutboxStatus.Cancelled },
            "uncertain" => row with { State = OutboxStatus.Uncertain },
            "deleted" => row with { Scope = row.Scope with { Status = HelpdeskRequestStatus.Deleted } },
            _ => throw new ArgumentOutOfRangeException(nameof(change))
        };
        Assert.Null(await scene.AuthorizeAsync(key, Ct));
    }

    [Fact]
    public async Task Independent_organizations_and_mute_expires_at_the_boundary()
    {
        var scene = new Scene();
        var delta = scene.Row;
        var bosque = Scene.Create(delta.Target.UserId);
        scene.Row = delta with { Choices = new(false, true, true) };
        Assert.Null(await scene.AuthorizeAsync(delta.Target, Ct));
        scene.Row = bosque;
        Assert.NotNull(await scene.AuthorizeAsync(bosque.Target, Ct));
        scene.Row = delta with { MutedUntilUtc = scene.Clock.GetUtcNow().UtcDateTime.AddMinutes(1) };
        Assert.Null(await scene.AuthorizeAsync(delta.Target, Ct));
        scene.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.NotNull(await scene.AuthorizeAsync(delta.Target, Ct));
    }

    [Theory]
    [InlineData(HelpdeskFactKind.Reply)]
    [InlineData(HelpdeskFactKind.Resolution)]
    [InlineData(HelpdeskFactKind.Reopening)]
    public async Task Only_enabled_facts_in_the_same_episode_are_grouped_once(HelpdeskFactKind kind)
    {
        var scene = new Scene();
        var row = scene.Row;
        var fact = row.Facts[0] with { Kind = kind };
        var choices = new HelpdeskNoticeChoices(kind == HelpdeskFactKind.Reply,
            kind == HelpdeskFactKind.Resolution, kind == HelpdeskFactKind.Reopening);
        scene.Row = row with
        {
            Choices = choices,
            Facts = [fact, fact, fact with { Id = Guid.NewGuid(), Revision = 2 },
                fact with { Id = Guid.NewGuid(), Episode = Guid.NewGuid() },
                fact with { Id = Guid.NewGuid(), RequestId = Guid.NewGuid() },
                fact with { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() },
                fact with { Id = Guid.NewGuid(), Revision = 3 },
                fact with { Id = Guid.NewGuid(), Withdrawn = true }]
        };
        var approved = await scene.AuthorizeAsync(row.Target, Ct);
        Assert.NotNull(approved);
        Assert.Equal(row.VerifiedRecipient, approved.VerifiedRecipient);
        Assert.Equal(2, approved.FactIds.Count);
        scene.Row = scene.Row with { Choices = new(!choices.Reply, !choices.Resolution, !choices.Reopening) };
        Assert.Null(await scene.AuthorizeAsync(row.Target, Ct));
    }

    [Fact]
    public async Task A_participant_without_read_all_receives_the_shared_resolution_unless_muted()
    {
        var scene = Scene.JoinedResolution();
        var row = scene.Row;
        scene.Row = row with { MutedUntilUtc = scene.Clock.GetUtcNow().UtcDateTime.AddMinutes(1) };
        Assert.Null(await scene.AuthorizeAsync(row.Target, Ct));

        scene.Row = row;
        var notice = await scene.AuthorizeAsync(row.Target, Ct);
        Assert.NotNull(notice);
        Assert.Equal(row.Target, notice.Target);
        Assert.Equal(row.Facts[0].Id, Assert.Single(notice.FactIds));
        Assert.Equal(ReturnUrls.Request(row.Target.RequestId), notice.Path);
    }

    [Fact]
    public async Task A_participant_without_read_all_can_reply_to_the_shared_resolution_for_its_link()
    {
        var scene = Scene.JoinedResolution();
        var key = scene.Row.Target;
        scene.Row = scene.Row with { State = OutboxStatus.Sent };
        Assert.Equal(ReturnUrls.Request(key.RequestId), await scene.Policy.ReplyLinkAsync(key, key.UserId, Ct));
    }

    [Theory]
    [InlineData(HelpdeskVisibility.Private, true)]
    [InlineData(HelpdeskVisibility.Shared, false)]
    public async Task Read_all_cannot_replace_participation_or_expose_another_private_resolution(
        HelpdeskVisibility visibility, bool participates)
    {
        var scene = Scene.JoinedResolution();
        var row = scene.Row;
        scene.Row = row with
        {
            Member = row.Member with { CanReadAll = true },
            Scope = row.Scope with { Visibility = visibility },
            Participates = participates
        };
        Assert.Null(await scene.AuthorizeAsync(row.Target, Ct));
        scene.Row = scene.Row with { State = OutboxStatus.Sent };
        Assert.Null(await scene.Policy.ReplyLinkAsync(row.Target, row.Target.UserId, Ct));
    }

    [Fact]
    public async Task Reply_only_returns_the_link_for_the_verified_recipient_of_that_accepted_message()
    {
        var scene = new Scene();
        var key = scene.Row.Target;
        Assert.Null(await scene.Policy.ReplyLinkAsync(key, key.UserId, Ct));
        scene.Row = scene.Row with { State = OutboxStatus.Sent };
        Assert.Equal(ReturnUrls.Request(key.RequestId), await scene.Policy.ReplyLinkAsync(key, key.UserId, Ct));
        Assert.Null(await scene.Policy.ReplyLinkAsync(key, Guid.NewGuid(), Ct));
        Assert.Null(await scene.Policy.ReplyLinkAsync(key with { MessageId = Guid.NewGuid() }, key.UserId, Ct));
        scene.Row = scene.Row with { Participates = false };
        Assert.Null(await scene.Policy.ReplyLinkAsync(key, key.UserId, Ct));
    }

    [Fact]
    public async Task Replay_recovers_pending_once_and_never_reuses_a_receipt_for_a_later_group()
    {
        var scene = new Scene();
        var key = scene.Row.Target;
        Assert.NotNull(await scene.AuthorizeAsync(key, Ct));
        scene.Row = scene.Row with { State = OutboxStatus.Sent };
        Assert.Null(await scene.AuthorizeAsync(key, Ct));
        var next = key with { MessageId = Guid.NewGuid() };
        scene.Row = scene.Row with
        {
            Target = next,
            State = OutboxStatus.Pending,
            ThroughRevision = 3,
            Facts = [scene.Row.Facts[0] with { Id = Guid.NewGuid(), Revision = 3 }]
        };
        Assert.Null(await scene.AuthorizeAsync(key, Ct));
        Assert.NotNull(await scene.AuthorizeAsync(next, Ct));
    }

    [Theory]
    [InlineData("withdraw")]
    [InlineData("reassign")]
    [InlineData("replace")]
    public async Task Authorization_requires_the_exact_verified_phone_method_and_owner(string change)
    {
        var scene = new Scene();
        var row = scene.Row;
        var recipient = row.VerifiedRecipient!;
        scene.Row = row with
        {
            VerifiedRecipient = change switch
            {
                "withdraw" => null,
                "reassign" => recipient with { UserId = Guid.NewGuid() },
                "replace" => recipient with { MethodId = Guid.NewGuid() },
                _ => throw new ArgumentOutOfRangeException(nameof(change))
            }
        };
        Assert.Null(await scene.Policy.AuthorizeAsync(row.Target, recipient.MethodId, Ct));
        Assert.Equal(recipient.MethodId, scene.RequestedMethodId);
    }

    private sealed class Scene : IHelpdeskNoticeAudienceReader
    {
        internal FakeTimeProvider Clock { get; } = new();
        internal HelpdeskNoticePolicy Policy => new(this, Clock);
        internal HelpdeskNoticeAudienceRow Row { get; set; } = Create(Guid.NewGuid());
        internal Guid? RequestedMethodId { get; private set; }

        internal Task<ServiceNotice?> AuthorizeAsync(ServiceNoticeTarget target, CancellationToken ct) =>
            Policy.AuthorizeAsync(target, Row.VerifiedRecipient!.MethodId, ct);

        internal static Scene JoinedResolution()
        {
            var scene = new Scene();
            var row = scene.Row;
            scene.Row = row with
            {
                Scope = new(row.Target.TenantId, Guid.NewGuid(), Guid.NewGuid(),
                    HelpdeskVisibility.Shared, HelpdeskRequestStatus.Resolved),
                Facts = [row.Facts[0] with { Kind = HelpdeskFactKind.Resolution }],
                Choices = new(false, true, false)
            };
            return scene;
        }

        internal static HelpdeskNoticeAudienceRow Create(Guid user)
        {
            var key = new ServiceNoticeTarget(Guid.NewGuid(), user, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            return new(key, new(key.TenantId, user, key.PeriodId, true, false),
                new(key.TenantId, user, key.PeriodId, HelpdeskVisibility.Private, HelpdeskRequestStatus.InProgress),
                true, true, null, new(true, true, true), OutboxStatus.Pending, 2,
                [new(Guid.NewGuid(), key.TenantId, key.RequestId, key.Episode, 1, HelpdeskFactKind.Reply, false)], "Delta",
                new(user, Guid.NewGuid()));
        }

        public Task<HelpdeskNoticeAudienceRow?> ReadCurrentAsync(ServiceNoticeTarget target, Guid? phoneMethodId, CancellationToken ct)
        {
            RequestedMethodId = phoneMethodId;
            return Task.FromResult<HelpdeskNoticeAudienceRow?>(Row);
        }
    }
}
