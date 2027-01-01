using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Ejecuta el alta común con identidad y archivos simulados desde un borrador confirmado.</summary>
public sealed partial class HelpdeskRequestServiceTests
{
    [Theory]
    [InlineData(HelpdeskVisibility.Private)]
    [InlineData(HelpdeskVisibility.Shared)]
    public async Task Chat_order_commits_once_and_recovers_before_reopening_photos_or_charging_quota(HelpdeskVisibility visibility)
    {
        using var f = new ChatFixture(visibility);
        Assert.True(await f.SubmitAsync());
        var row = f.Db.Saved!;
        Assert.Equal(HelpdeskRequestOrigin.WhatsApp, row.Origin);
        Assert.Equal(f.Db.Actor.UserId, row.AuthorId);
        Assert.Equal(f.Db.Actor.PeriodId, row.AuthorPeriodId);
        Assert.Equal(visibility, row.Visibility);
        f.Db.LimitingRequestUtc = f.Db.NowUtc;
        Assert.True(await f.SubmitAsync());
        Assert.Same(row, f.Db.Saved);
        Assert.Single(f.Db.Events, e => e == "write");
        Assert.Single(f.Db.Events, e => e == "bind");
        Assert.Single(f.Db.Events, e => e == "sync");
        Assert.Equal(1, f.Downloads);
        Assert.Equal(1, f.Db.LinkedPhotos);
        Assert.Single(f.Db.Events, e => e == "store");
        Assert.Single(f.Db.Events, e => e == "confirm");
        Assert.Equal(f.Digest, f.Db.DeclaredDigest);
        Assert.False(f.InScope);
    }

    [Fact]
    public async Task Chat_order_rechecks_platform_ownership_before_writing()
    {
        using var f = new ChatFixture();
        f.Db.OnLock = () => f.Platform = false;
        Assert.False(await f.SubmitAsync());
        Assert.Contains("discard", f.Db.Events);
        Assert.Null(f.Db.Saved);
    }

    [Fact]
    public async Task Chat_order_recovers_the_winner_under_lock_and_discards_the_losing_upload()
    {
        using var f = new ChatFixture(HelpdeskVisibility.Shared);
        f.Db.OnLock = () =>
        {
            f.Winner = Guid.NewGuid();
            f.Db.LimitingRequestUtc = f.Db.NowUtc;
        };

        Assert.True(await f.SubmitAsync());
        Assert.NotNull(f.Winner);
        Assert.Null(f.Db.Saved);
        Assert.Equal(1, f.Downloads);
        Assert.Equal(0, f.Db.LinkedPhotos);
        Assert.Single(f.Db.Events, e => e == "discard");
        Assert.DoesNotContain(f.Db.Events, e => e is "write" or "bind" or "sync" or "store" or "confirm");
        Assert.False(f.InScope);
    }

    [Theory]
    [InlineData("organization-number")]
    [InlineData("org")]
    [InlineData("period")]
    [InlineData("account")]
    [InlineData("privacy")]
    public async Task Chat_order_refuses_substitution_before_entering_an_organization(string change)
    {
        using var f = new ChatFixture();
        var request = f.Order.Request;
        switch (change)
        {
            case "organization-number": f.Platform = false; break;
            case "org": f.Account = f.Account with { Organizations = [] }; break;
            case "period":
                f.Account = f.Account with { Organizations = [f.Order.Organization with { PeriodId = Guid.NewGuid() }] };
                break;
            case "account": f.Account = f.Account with { UserId = Guid.NewGuid() }; break;
            case "privacy":
                f.Order = f.Order with { Request = new(request.Type, request.Title, request.Description, HelpdeskVisibility.Shared, null) };
                break;
        }
        Assert.False(await f.SubmitAsync());
        Assert.False(f.Entered);
        Assert.Equal(0, f.Downloads);
        Assert.Null(f.Db.Saved);
    }

    [Theory]
    [InlineData("changed-bytes")]
    [InlineData("other-chat")]
    [InlineData("other-method")]
    [InlineData("other-period")]
    [InlineData("lost-permission")]
    [InlineData("operator")]
    [InlineData("wrong-channel")]
    [InlineData("expired")]
    [InlineData("revoked-at-lock")]
    [InlineData("phone-at-lock")]
    [InlineData("withdrawn")]
    [InlineData("stale-checkpoint")]
    public async Task Chat_order_rejects_a_mismatched_author_or_photo_without_creating(string reason)
    {
        using var f = new ChatFixture();
        switch (reason)
        {
            case "changed-bytes": f.Db.ExpectedDigest = new string('b', 64); break;
            case "other-chat": f.WrongPhoto = true; break;
            case "other-method": f.Account = f.Account with { MethodId = Guid.NewGuid() }; break;
            case "other-period": f.Db.Actor.PeriodId = Guid.NewGuid(); break;
            case "lost-permission": f.Db.Actor.Granted = []; break;
            case "operator": f.Db.Actor.CredentialId = Guid.NewGuid(); break;
            case "wrong-channel": f.Actor = f.Actor with { Channel = CapabilityChannel.Assistant }; break;
            case "expired": f.Clock.Advance(TimeSpan.FromHours(24)); break;
            case "revoked-at-lock": f.Db.OnLock = () => f.Db.Actor.Granted = []; break;
            case "phone-at-lock": f.Db.OnLock = () => f.PhonePresent = false; break;
            case "withdrawn": f.Available = false; break;
            case "stale-checkpoint": f.Order = f.Order with { MessageId = Guid.NewGuid() }; break;
        }
        Assert.False(await f.SubmitAsync());
        Assert.Null(f.Db.Saved);
        if (reason == "changed-bytes") Assert.Equal(f.Digest, f.Db.DeclaredDigest);
        if (reason is "revoked-at-lock" or "phone-at-lock") Assert.Contains("discard", f.Db.Events);
        Assert.DoesNotContain("bind", f.Db.Events);
        Assert.False(f.InScope);
    }

    [Fact]
    public async Task Chat_order_withholds_a_committed_receipt_after_revocation_and_replays_only_for_the_same_period()
    {
        using var f = new ChatFixture();
        var granted = f.Db.Actor.Granted;
        f.Db.AfterCommit = () => f.Db.Actor.Granted = [];
        Assert.False(await f.SubmitAsync());
        Assert.NotNull(f.Db.Saved);
        Assert.False(await f.SubmitAsync());
        f.Db.Actor.Granted = granted;
        Assert.True(await f.SubmitAsync());
        f.Db.Actor.PeriodId = Guid.NewGuid();
        Assert.False(await f.SubmitAsync());
        Assert.Single(f.Db.Events, e => e == "write");
    }

    private sealed class ChatFixture : IDisposable
    {
        public Fixture Db { get; } = new();
        public FakeTimeProvider Clock { get; } = new();
        public HelpdeskChatSubmission Order { get; set; }
        public HelpdeskChatAccount Account { get; set; }
        public ExecutionActor Actor { get; set; }
        public bool Platform { get; set; } = true;
        public bool PhonePresent { get; set; } = true;
        public bool WrongPhoto { get; set; }
        public bool Available { get; set; } = true;
        public int Downloads { get; private set; }
        public bool InScope { get; private set; }
        public bool Entered { get; private set; }
        public string Digest { get; } = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("photo")));
        private readonly IHelpdeskChatChannel _channel;
        private readonly IHelpdeskChatRepository _repository;
        private readonly IPayloadProtector _protector;
        private IdempotentRequest? _key;

        public Guid? Winner { get; set; }

        public ChatFixture(HelpdeskVisibility visibility = HelpdeskVisibility.Private)
        {
            Db.ExpectedDigest = Digest;
            var user = Db.Actor;
            Actor = new(user.UserId, Access.Business, user.TenantId, "es-AR", "UTC")
            { Channel = CapabilityChannel.WhatsApp, TenantKind = TenantKind.Business };
            var org = new HelpdeskChatOrganization(user.TenantId, user.PeriodId, "Grupo Delta");
            var now = Clock.GetUtcNow().UtcDateTime;
            Account = new(user.UserId, Guid.NewGuid(), now, [org], 5);
            var body = new CreateHelpdeskRequest(HelpdeskRequestType.Problem, "Un problema", "Formulario", visibility, null);
            Order = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now.AddHours(24),
                user.UserId, Account.MethodId, now, org, body, [new("photo", "image/png", Digest)]);
            var draft = new HelpdeskChatDraft(Order.DraftId, Order.ChannelId, Order.ChatId, user.UserId,
                Order.MethodId, now, Order.ExpiresAtUtc, HelpdeskChatStep.Confirmed)
            { Organization = org, Type = body.Type, Description = body.Description, Visibility = body.Visibility, Photos = [.. Order.Photos] };
            string? payload = null;
            _protector = InterfaceStub.Of<IPayloadProtector>(new()
            {
                ["Protect"] = args => { payload = (string)args[0]!; return "sealed"; },
                ["TryUnprotect"] = args => Equals(args[1], draft.ChatId) ? payload : null,
            });
            var saved = new HelpdeskChatCheckpoint(Order.MessageId, HelpdeskChatPolicy.Seal(_protector, Order.MessageId, draft));
            _repository = InterfaceStub.Of<IHelpdeskChatRepository>(new()
            {
                ["ReadAsync"] = _ => Task.FromResult(saved),
                ["CompleteAsync"] = args =>
                {
                    Assert.True(Db.Unit.InTransaction);
                    Assert.Equal(Order.ChatId, args[0]);
                    Assert.Equal(Order.MessageId, args[1]);
                    Assert.Equal(Order.DraftId, args[2]);
                    Assert.Equal(Order.UserId, args[3]);
                    return Task.FromResult(true);
                },
            });
            _channel = InterfaceStub.Of<IHelpdeskChatChannel>(new()
            {
                ["get_IsAvailable"] = _ => Available,
                ["ReadAsync"] = _ => Task.FromResult(new HelpdeskChatRoute(Order.ChannelId, Order.ChatId, Platform, Account)),
                ["FindPhotoAsync"] = args =>
                {
                    Downloads++;
                    Assert.False(Db.Unit.InTransaction);
                    var capture = new HelpdeskCapture("files[]", "photo.png", "image/png", 5,
                        () => new MemoryStream("photo"u8.ToArray()));
                    return Task.FromResult(new HelpdeskChatAttachment((Guid)args[0]!, WrongPhoto ? Guid.NewGuid() : (Guid)args[1]!,
                        (Guid)args[2]!, (string)args[3]!, Digest, capture));
                },
            });
        }

        public Task<bool> SubmitAsync()
        {
            var tenants = InterfaceStub.Of<ITenantScope>(new()
            {
                ["Enter"] = args =>
                {
                    Assert.Equal(Db.Actor.TenantId, args[0]);
                    Assert.False(InScope);
                    Entered = InScope = true;
                    return new Exit(() => InScope = false);
                },
            });
            var linked = InterfaceStub.Of<ILinkedAccountScope>(new()
            {
                ["RunForLinkedAccountAsync"] = args =>
                {
                    Assert.True(InScope);
                    Assert.Equal(Db.Actor.UserId, args[0]);
                    var call = (Func<HelpdeskChatOrderRequester, CancellationToken, Task<Result<bool>>>)args[1]!;
                    return call(Requester(), (CancellationToken)args[2]!);
                },
            });
            return new HelpdeskChatSource(_channel, _repository, _protector, tenants, linked, Clock).SubmitOnceAsync(Order, Ct);
        }

        private HelpdeskChatOrderRequester Requester()
        {
            var identity = InterfaceStub.Of<IExecutionActorContext>(new() { ["get_Actor"] = _ => Actor });
            var methods = InterfaceStub.Of<ILoginMethodRepository>(new()
            {
                ["GetIdentityHintAsync"] = args =>
                {
                    Assert.True(Db.Unit.InTransaction);
                    return Task.FromResult<LoginMethodRow?>(PhonePresent && Equals(args[0], Account.UserId)
                        ? new(Account.MethodId, LoginMethodType.Phone, "+5491155550123", true, Account.VerifiedAtUtc, null) : null);
                },
            });
            var attempts = InterfaceStub.Of<IIdempotentRequestScope>(new()
            {
                ["Enter"] = args =>
                {
                    _key = (IdempotentRequest)args[0]!;
                    return new Exit(() => { });
                },
            });
            var receipts = InterfaceStub.Of<IDurableIdempotencyService>(new()
            {
                ["ValidateAsync"] = args =>
                {
                    if (_key is not null) Assert.Equal(_key, args[0]);
                    var target = Db.Saved?.Id ?? Winner;
                    return Task.FromResult(Result.Success<IdempotentReference?>(target is { } id
                        ? HelpdeskRequestIdempotencyContributor.Response(id, Order.Request.Title!).Reference : null));
                },
                ["ReplayAsync"] = args =>
                {
                    var id = (Guid)args[1]!;
                    Assert.Equal(Db.Saved?.Id ?? Winner, id);
                    return Task.FromResult(Result.Success<IdempotentReplayResponse>(
                        HelpdeskRequestIdempotencyContributor.Response(id, Order.Request.Title!)));
                },
            });
            return new(Db.Actor.Guard, identity, methods, receipts, attempts, _channel, Db.Service, _repository, Clock);
        }

        public void Dispose() => Db.Dispose();

        private sealed class Exit(Action close) : IDisposable
        {
            public void Dispose() => close();
        }
    }
}
