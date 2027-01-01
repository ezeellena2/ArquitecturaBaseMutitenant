using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Dos consumidores comparten el estado simulado. Todo texto, foto, cuenta y opción son ficticios.</summary>
public sealed partial class HelpdeskChatWriterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new();
    private readonly Guid _channel = Guid.NewGuid();
    private readonly Guid _chat = Guid.NewGuid();
    private readonly HelpdeskChatOrganization _first = new(Guid.NewGuid(), Guid.NewGuid(), "Grupo Delta");
    private readonly HelpdeskChatOrganization _second = new(Guid.NewGuid(), Guid.NewGuid(), "Bosque");
    private readonly Dictionary<string, (Guid? Scope, string Value)> _vault = [];
    private readonly HashSet<Guid> _seen = [];
    private readonly Dictionary<Guid, HelpdeskChatSubmission> _orders = [];
    private HelpdeskChatCheckpoint? _current;
    private Guid? _verification;
    private bool _forbidReading;
    private HelpdeskChatAccount? _account;
    private bool _enabled = true;
    private bool _loseAck;
    private Action? _afterCreate;
    private readonly IHelpdeskChatSource _source;
    private readonly IHelpdeskChatRepository _repository;
    private readonly IPayloadProtector _protector;

    public HelpdeskChatWriterTests()
    {
        _account = new(Guid.NewGuid(), Guid.NewGuid(), _clock.GetUtcNow().UtcDateTime, [_first], 5);
        _protector = InterfaceStub.Of<IPayloadProtector>(new()
        {
            ["Protect"] = args => Seal((string)args[0]!, (Guid)args[1]!),
            ["TryUnprotect"] = args => _vault.TryGetValue((string)args[0]!, out var box)
                && Equals(box.Scope, args.Length == 2 ? args[1] : null) ? box.Value : null,
        });
        _repository = InterfaceStub.Of<IHelpdeskChatRepository>(new()
        {
            ["CompletedAsync"] = args => Task.FromResult(_orders.ContainsKey((Guid)args[1]!)),
            ["SeenAsync"] = args => Task.FromResult(_seen.Contains((Guid)args[1]!)),
            ["ReadAsync"] = _ =>
            {
                Assert.False(_forbidReading);
                return Task.FromResult(_current);
            },
            ["StageVerification"] = args =>
            {
                Assert.Equal(_chat, args[0]);
                _verification = (Guid)args[1]!;
                Assert.True(_seen.Add(_verification.Value));
                return null;
            },
            ["IsVerificationAsync"] = args => Task.FromResult(_verification == (Guid)args[1]!),
            ["StageAsync"] = args =>
            {
                Assert.Equal(_chat, args[0]);
                var id = (Guid)args[2]!;
                Assert.True(_seen.Add(id));
                _current = new(id, (string)args[3]!);
                Assert.DoesNotContain("privado 123", _current.ProtectedDraft);
                return Task.CompletedTask;
            },
        });
        _source = InterfaceStub.Of<IHelpdeskChatSource>(new()
        {
            ["get_IsAvailable"] = _ => _enabled,
            ["ReadAsync"] = _ => Task.FromResult(_account),
            ["SubmitOnceAsync"] = args =>
            {
                var order = (HelpdeskChatSubmission)args[0]!;
                _orders.TryAdd(order.DraftId, order);
                _afterCreate?.Invoke();
                if (_loseAck) throw new TimeoutException();
                return Task.FromResult(true);
            },
        });
    }

    [Fact]
    public async Task Only_explicit_start_can_guide_an_unverified_account_without_opening_an_existing_draft()
    {
        _current = new(Guid.NewGuid(), "ajeno");
        _forbidReading = true;
        _account = null;
        var input = Message(start: true) with { CanAdvance = false };
        var guide = await SendAsync(input);
        Assert.Contains("verificado", guide.Text);
        Assert.Empty(guide.Options);
        Assert.Equal("ajeno", _current.ProtectedDraft);
        Assert.True(await Writer().TryAcceptAsync(input, Ct));
        Assert.Single(_seen);
        Assert.Empty(_orders);
    }

    [Fact]
    public async Task Only_the_menu_starts_and_only_the_verified_account_sees_eligible_organizations()
    {
        Assert.False(await Writer().TryAcceptAsync(Message(text: "soporte"), Ct));
        var user = _account!;
        _account = null;
        var unknown = await SendAsync(Message(start: true));
        Assert.Contains("verificado", unknown.Text);
        Assert.DoesNotContain(_first.Name, unknown.Text);
        _account = user with { Organizations = [] };
        var none = await SendAsync(Message(start: true));
        Assert.Contains("disponible", none.Text);
        Assert.Empty(none.Options);
        _account = user with { Organizations = [_first, _second] };
        var choose = await SendAsync(Message(start: true));
        Assert.Equal(2, choose.Options.Count);
        var type = await ClickAsync(choose, _second.Name);
        Assert.Contains(_second.Name, type.Text);
        Assert.DoesNotContain(_first.Name, type.Text);
    }

    [Fact]
    public async Task One_step_per_message_and_one_order_after_two_replicas_and_a_lost_ack()
    {
        var start = Message(start: true);
        var type = await SendAsync(start);
        Assert.Contains(_first.Name, type.Text);
        var detail = await ClickAsync(type, "Un problema");
        Assert.True(await Writer().TryAcceptAsync(start, Ct));
        Assert.Null(await DispatchAsync(start.MessageId));
        Assert.Contains("pasó", detail.Text);
        var privacy = await SendAsync(Message(text: "  privado 123  "));
        var photos = await ClickAsync(privacy, "Privado");
        var photo = Message(photo: "img0");
        photos = await SendAsync(photo);
        Assert.True(await Writer().TryAcceptAsync(photo, Ct));
        for (var i = 1; i <= 5; i++) photos = await SendAsync(Message(photo: "img" + i));
        var review = await ClickAsync(photos, "Revisar pedido");
        Assert.Contains("privado 123", review.Text);
        Assert.Contains(_first.Name, review.Text);
        Assert.Empty(_orders);
        var send = Message(token: Option(review, "Enviar"));
        Assert.True(await Writer().TryAcceptAsync(send, Ct));
        Assert.Empty(_orders);
        _loseAck = true;
        await Assert.ThrowsAsync<TimeoutException>(() => DispatchAsync(send.MessageId));
        _loseAck = false;
        Assert.Contains("Recibimos", (await DispatchAsync(send.MessageId))!.Text);
        Assert.True(await Writer().TryAcceptAsync(send, Ct));
        Assert.True(await Writer().TryAcceptAsync(send with { MessageId = Guid.NewGuid() }, Ct));
        var saved = Assert.Single(_orders).Value;
        Assert.Equal(HelpdeskRequestOrigin.WhatsApp, saved.Origin);
        Assert.Equal(HelpdeskVisibility.Private, saved.Request.Visibility);
        Assert.Equal(HelpdeskRequestType.Problem, saved.Request.Type);
        Assert.Equal("privado 123", saved.Request.Description);
        Assert.Equal(_account!.UserId, saved.UserId);
        Assert.Equal(_first.PeriodId, saved.Organization.PeriodId);
        Assert.Equal(5, saved.Photos.Count);
        Assert.DoesNotContain(saved.Photos, x => x.MediaId == "img5");
    }

    [Theory]
    [InlineData("phone")]
    [InlineData("membership")]
    [InlineData("disabled")]
    [InlineData("expired")]
    [InlineData("operator")]
    [InlineData("revoked")]
    public async Task A_confirmation_cannot_cross_a_change_of_authority(string change)
    {
        var review = await ReviewAsync();
        var send = Message(token: Option(review, "Enviar"));
        if (change == "operator") send = send with { CanAdvance = false };
        Assert.True(await Writer().TryAcceptAsync(send, Ct));
        switch (change)
        {
            case "phone": _account = _account! with { MethodId = Guid.NewGuid() }; break;
            case "membership": _account = _account! with { Organizations = [_first with { PeriodId = Guid.NewGuid() }] }; break;
            case "disabled": _enabled = false; break;
            case "expired": _clock.Advance(TimeSpan.FromHours(24)); break;
            case "revoked": _account = null; break;
        }
        Assert.Null(await DispatchAsync(send.MessageId));
        Assert.Empty(_orders);
    }

    [Fact]
    public async Task Changing_the_summary_invalidates_old_buttons_and_stale_messages_stay_private()
    {
        var review = await ReviewAsync();
        var old = Message(token: Option(review, "Enviar"));
        var change = await ClickAsync(review, "Cambiar algo");
        Assert.True(await Writer().TryAcceptAsync(old, Ct));
        Assert.Null(await DispatchAsync(old.MessageId));
        var edit = await ClickAsync(change, "Mensaje");
        Assert.Contains("mejorar", edit.Text);
        _clock.Advance(TimeSpan.FromHours(24));
        var expired = await SendAsync(Message(text: "privado 123"));
        Assert.Contains("venció", expired.Text);
        Assert.DoesNotContain("privado 123", expired.Text);
        Assert.Empty(_orders);
    }

    [Fact]
    public async Task A_lost_permission_during_creation_withholds_the_receipt_in_both_languages()
    {
        var review = await ReviewAsync();
        var en = CultureInfo.GetCultureInfo("en");
        var dispatcher = new HelpdeskChatRequester(_repository, _source, _protector, _clock);
        var translated = await dispatcher.PrepareAsync(_chat, _current!.MessageId, en, Ct);
        Assert.Contains("Organization", translated!.Text);
        Assert.Contains("Send", translated.Options.Values);
        var send = Message(token: Option(review, "Enviar"));
        Assert.True(await Writer().TryAcceptAsync(send, Ct));
        _afterCreate = () => _account = null;
        Assert.Null(await dispatcher.PrepareAsync(_chat, send.MessageId, en, Ct));
        Assert.Null(await DispatchAsync(send.MessageId));
        Assert.Single(_orders);
    }

    private async Task<HelpdeskChatReply> ReviewAsync()
    {
        var type = await SendAsync(Message(start: true));
        await ClickAsync(type, "Una mejora");
        var privacy = await SendAsync(Message(text: "privado 123"));
        var photos = await ClickAsync(privacy, "Compartido");
        return await ClickAsync(photos, "Revisar pedido");
    }

    private string Seal(string text, Guid? scope)
    {
        var key = Guid.NewGuid().ToString("N");
        _vault.Add(key, (scope, text));
        return key;
    }

    private ServiceRequestInput Message(bool start = false, string? token = null, string? text = null, string? photo = null) =>
        new(Guid.NewGuid(), _channel, _chat, _clock.GetUtcNow().UtcDateTime, _account?.UserId, _account?.MethodId,
            _account?.VerifiedAtUtc, start, true, token, text is null ? null : Seal(text, null), photo is null ? "text" : "image",
            photo, photo is null ? null : "image/png", null);

    private readonly List<(string Channel, string Payload, Guid? User, OutboxEnqueueOptions Options)> _pending = [];

    private HelpdeskChatWriter Writer()
    {
        var outbox = InterfaceStub.Of<IOutbox>(new()
        {
            ["Enqueue"] = args =>
            {
                _pending.Add(((string)args[0]!, (string)args[1]!, (Guid?)args[2], (OutboxEnqueueOptions)args[3]!));
                return Guid.NewGuid();
            },
        });
        return new(_repository, _source, _protector, _clock, new HelpdeskChatReplyIssuer(outbox, new Validity(), _clock));
    }

    private sealed class Validity : IOutboxValidityPolicy
    {
        public ValueTask<OutboxValidityPeriods> GetPeriodsAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(OutboxValidityPeriods.Default);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_claimed_step_queues_a_single_reference_not_the_contact_or_private_body(bool verified)
    {
        var input = Message(start: true, text: "privado 123") with
        {
            OccurredAtUtc = _clock.GetUtcNow().AddDays(-1).AddSeconds(30).UtcDateTime,
        };
        _account = _account! with { VerifiedAtUtc = input.OccurredAtUtc };
        input = input with { VerifiedAtUtc = _account.VerifiedAtUtc };
        if (!verified) input = input with { CanAdvance = false, UserId = null, MethodId = null, VerifiedAtUtc = null };
        Assert.True(await Writer().TryAcceptAsync(input, Ct));
        Assert.True(await Writer().TryAcceptAsync(input, Ct));
        var item = Assert.Single(_pending);
        Assert.Equal(ServiceRequestReplyKey.Channel, item.Channel);
        Assert.Equal(input.UserId, item.User);
        Assert.Equal(JsonSerializer.Serialize(new { input.ChatId, input.MessageId }), item.Payload);
        Assert.True(item.Options.SuppressAmbientTenant);
        Assert.Equal(OutboxPriority.Reply, item.Options.Priority);
        Assert.Equal(input.OccurredAtUtc.AddDays(1), item.Options.DiscardAfterUtc);
        Assert.Empty(_orders);
    }

    [Theory]
    [InlineData("account")]
    [InlineData("method")]
    [InlineData("channel")]
    [InlineData("verification")]
    public async Task Delivery_binds_the_review_to_the_original_contact_and_current_membership(string difference)
    {
        var review = await ReviewAsync();
        var key = new ServiceRequestReplyKey(_chat, _current!.MessageId);
        var contact = new ServiceRequestContact(_channel, _account!.UserId, _account.MethodId, _account.VerifiedAtUtc);
        var other = difference switch
        {
            "account" => contact with { UserId = Guid.NewGuid() },
            "method" => contact with { MethodId = Guid.NewGuid() },
            "channel" => contact with { ChannelId = Guid.NewGuid() },
            _ => contact with { VerifiedAtUtc = _account.VerifiedAtUtc.AddTicks(1) },
        };
        var source = new HelpdeskChatReplyBuilder(_repository, _source, _protector, _clock);
        Assert.Null(await source.PrepareAsync(key, other, "es", Ct));
        var reply = Assert.IsType<ServiceRequestReply>(await source.PrepareAsync(key, contact, "es", Ct));
        Assert.Equal(review.Text, reply.Text);
        Assert.True(await source.IsCurrentAsync(reply, Ct));
        _account = _account with { Organizations = [_first with { PeriodId = Guid.NewGuid() }] };
        Assert.False(await source.IsCurrentAsync(reply, Ct));
        Assert.Empty(_orders);
    }

    [Fact]
    public async Task Verification_delivery_never_opens_a_draft_and_cannot_become_a_personal_answer()
    {
        _forbidReading = true;
        _account = null;
        var input = Message(start: true) with { CanAdvance = false };
        Assert.True(await Writer().TryAcceptAsync(input, Ct));
        var source = new HelpdeskChatReplyBuilder(_repository, _source, _protector, _clock);
        var key = new ServiceRequestReplyKey(_chat, input.MessageId);
        var contact = new ServiceRequestContact(_channel, null, null, null);
        var reply = Assert.IsType<ServiceRequestReply>(await source.PrepareAsync(key, contact, "es", Ct));
        Assert.Contains("verificado", reply.Text);
        Assert.Empty(reply.Options);
        Assert.True(await source.IsCurrentAsync(reply, Ct));
        Assert.Null(await source.PrepareAsync(key, contact with { UserId = Guid.NewGuid() }, "es", Ct));
        _enabled = false;
        Assert.False(await source.IsCurrentAsync(reply, Ct));
    }

    private Task<HelpdeskChatReply?> DispatchAsync(Guid id) =>
        new HelpdeskChatRequester(_repository, _source, _protector, _clock)
            .PrepareAsync(_chat, id, CultureInfo.GetCultureInfo("es-AR"), Ct);

    private static string Option(HelpdeskChatReply reply, string label) =>
        Assert.Single(reply.Options, item => item.Value == label).Key;

    private Task<HelpdeskChatReply> ClickAsync(HelpdeskChatReply reply, string label) =>
        SendAsync(Message(token: Option(reply, label)));

    private async Task<HelpdeskChatReply> SendAsync(ServiceRequestInput message)
    {
        Assert.True(await Writer().TryAcceptAsync(message, Ct));
        return Assert.IsType<HelpdeskChatReply>(await DispatchAsync(message.MessageId));
    }
}
