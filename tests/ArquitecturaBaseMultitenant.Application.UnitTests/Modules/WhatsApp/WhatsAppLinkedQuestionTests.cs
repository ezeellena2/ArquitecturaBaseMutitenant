using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>Una respuesta privada solo sale por el chat de la concesión que originó la pregunta.</summary>
public sealed class WhatsAppLinkedQuestionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_stored_question_has_one_stable_key_and_only_the_authorized_recipient_gets_text(bool audio)
    {
        using var f = new Scenario();
        if (audio) f.Message = f.Message with
        {
            Kind = WhatsAppChatMessageKind.Media,
            MediaKind = WhatsAppMediaKind.Audio,
            Text = null,
            Transcript = Scenario.Question,
        };
        var first = (await f.AskAsync(Ct)).Value;
        Assert.Null(f.Request);
        var again = (await f.AskAsync(Ct)).Value;
        Assert.Equal(first, again);
        Assert.Equal(f.Message.Id, first.RequestId);
        Assert.Equal(f.Accepted[0], f.Accepted[1]);
        Assert.DoesNotContain(Scenario.Question, f.Accepted[0].ToString(), StringComparison.Ordinal);
        var answer = (await f.Channel().ReadAsync(first, Ct)).Value;
        Assert.Equal("Respuesta privada", answer.Text);
        Assert.DoesNotContain(Assert.IsType<string>(answer.Text), answer.ToString(), StringComparison.Ordinal);
        Assert.Equal(2, f.Accepted.Count);
        Assert.Equal(1, f.Reads);
    }

    [Theory]
    [InlineData("chat")]
    [InlineData("account")]
    [InlineData("company")]
    [InlineData("period")]
    [InlineData("phone")]
    [InlineData("renewed")]
    [InlineData("human")]
    [InlineData("module")]
    [InlineData("expired")]
    [InlineData("channel")]
    public async Task A_change_during_the_last_read_prevents_delivery(string change)
    {
        using var f = new Scenario();
        var turn = (await f.AskAsync(Ct)).Value;
        f.OnRead = () => f.Change(change);
        Assert.True((await f.Channel().ReadAsync(turn, Ct)).IsFailure);
        Assert.Equal(1, f.Reads);
    }

    [Fact]
    public async Task A_shared_phone_only_receives_the_link_even_when_it_changed_while_reading()
    {
        using var f = new Scenario();
        var turn = (await f.AskAsync(Ct)).Value;
        f.OnRead = () => f.Row = f.Row with { Coexistence = true };
        var answer = (await f.Channel().ReadAsync(turn, Ct)).Value;
        Assert.Null(answer.Text);
        Assert.Equal(LinkedPersonAnswerState.Complete, answer.State);
    }

    [Fact]
    public async Task Do_not_return_a_receipt_after_a_cut_or_accept_one_for_another_message()
    {
        using var f = new Scenario();
        f.OnAsk = () => f.Change("human");
        Assert.True((await f.AskAsync(Ct)).IsFailure);
        Assert.Single(f.Accepted);
        Assert.Null(f.Request);
        using var other = new Scenario { WrongReceipt = true };
        Assert.True((await other.AskAsync(Ct)).IsFailure);
        Assert.Single(other.Accepted);
    }

    [Fact]
    public async Task Reject_unrelated_or_stale_messages_before_admission()
    {
        using var f = new Scenario();
        var original = f.Message;
        foreach (var message in new[]
        {
            original with { Id = Guid.NewGuid() },
            original with { Direction = WhatsAppMessageDirection.Outbound },
            original with { Kind = WhatsAppChatMessageKind.Note },
            original with { Kind = WhatsAppChatMessageKind.Media, MediaKind = WhatsAppMediaKind.Image },
            original with { CreatedAtUtc = original.CreatedAtUtc.AddSeconds(1) },
            original with { CreatedAtUtc = f.Grant.AllowedAtUtc.AddHours(-2) },
        })
        {
            f.Message = message;
            Assert.True((await f.AskAsync(Ct)).IsFailure);
        }
        f.Message = original;
        f.Change("expired");
        Assert.True((await f.AskAsync(Ct)).IsFailure);
        Assert.Empty(f.Accepted);
    }

    [Fact]
    public async Task A_wrong_key_cannot_read_and_cancellation_cannot_release_an_answer()
    {
        using var f = new Scenario();
        var turn = (await f.AskAsync(Ct)).Value;
        var other = turn with { RequestId = Guid.NewGuid() };
        Assert.True((await f.Channel().ReadAsync(other, Ct)).IsFailure);
        Assert.Equal(0, f.Reads);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        f.OnRead = cancellation.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Channel().ReadAsync(turn, cancellation.Token));
    }

    [Theory]
    [InlineData(LinkedPersonAnswerState.Pending)]
    [InlineData(LinkedPersonAnswerState.Failed)]
    [InlineData(LinkedPersonAnswerState.Expired)]
    [InlineData(LinkedPersonAnswerState.Stopped)]
    public async Task Only_finished_turns_can_return_text(LinkedPersonAnswerState state)
    {
        using var f = new Scenario { State = state };
        var turn = (await f.AskAsync(Ct)).Value;
        var answer = (await f.Channel().ReadAsync(turn, Ct)).Value;
        Assert.Equal(state, answer.State);
        Assert.Null(answer.Text);
    }

    [Theory]
    [InlineData("channel")]
    [InlineData("expired")]
    public async Task A_change_while_checking_the_last_permissions_stops_delivery(string change)
    {
        using var f = new Scenario();
        var turn = (await f.AskAsync(Ct)).Value;
        f.AfterCheck = () => f.Change(change);
        Assert.True((await f.Channel().ReadAsync(turn, Ct)).IsFailure);
        Assert.Equal(1, f.Reads);
    }

    private sealed class Scenario : ILinkedPersonAssistant, IIdempotentRequestScope, IDisposable, IExecutionActorContext
    {
        internal const string Question = "¿Qué respondió Soporte?";
        private readonly FakeTimeProvider _clock = new();
        private readonly FakeTenantContext _tenant = new() { TenantId = Guid.NewGuid(), TenantKind = TenantKind.Business };
        private readonly Guid _messageId = Guid.NewGuid();
        private readonly Guid _conversation = Guid.NewGuid();
        private readonly Guid _turn = Guid.NewGuid();
        private bool _enabled = true;
        internal WhatsAppAssistantGrant Grant { get; }
        internal WhatsAppAssistantAccessRow Row { get; set; }
        internal WhatsAppChatMessageResponse Message { get; set; }
        internal List<IdempotentRequest> Accepted { get; } = [];
        internal IdempotentRequest? Request { get; private set; }
        internal Action? OnRead { get; set; }
        internal Action? OnAsk { get; set; }
        internal Action? AfterCheck { get; set; }
        internal LinkedPersonAnswerState State { get; init; } = LinkedPersonAnswerState.Complete;
        internal bool WrongReceipt { get; init; }
        internal int Reads { get; private set; }
        public ExecutionActor Actor { get; private set; }
        public (string Kind, Guid TargetId)? CommittedBinding => null;

        internal Scenario()
        {
            var now = _clock.GetUtcNow().UtcDateTime;
            Grant = new(_tenant.RequiredTenantId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now.AddMinutes(-5));
            Row = new(Grant, false, false);
            Message = new(_messageId, WhatsAppChatMessageKind.Text, WhatsAppMessageDirection.Inbound, null,
                Question, null, WhatsAppChatMessageStatus.Received, null, now);
            Actor = new(Grant.UserId, Access.Business, Grant.TenantId, "es-AR", "UTC")
            { Channel = CapabilityChannel.WhatsApp, TenantKind = TenantKind.Business };
        }

        internal WhatsAppLinkedQuestionRequester Channel()
        {
            var reader = InterfaceStub.Of<IWhatsAppAssistantAccessReader>(new() { ["FindAsync"] = _ => Task.FromResult(Row) });
            var gate = InterfaceStub.Of<IEmployeeAssistantAccess>(new() { ["CanUseAsync"] = _ => Task.FromResult(_enabled) });
            var feature = InterfaceStub.Of<IFeatureService>(new() { ["IsEnabledAsync"] = _ => Task.FromResult(true) });
            var messages = InterfaceStub.Of<IWhatsAppConversationReader>(new()
            {
                ["FindMessageAsync"] = args =>
                {
                    Assert.Equal(WhatsAppInbox.Internal, args[0]);
                    Assert.Equal(Grant.ChatId, args[1]);
                    Assert.Equal(_messageId, args[2]);
                    return Task.FromResult(Message);
                },
            });
            return new(this, new(_tenant, reader, [gate], feature, _clock), messages, this, [this], _clock);
        }

        internal Task<Result<LinkedPersonTurn>> AskAsync(CancellationToken ct) => Channel().AskAsync(Grant, _messageId, ct);

        internal void Change(string change)
        {
            switch (change)
            {
                case "human": Row = Row with { TakenOrRequested = true }; break;
                case "module": _enabled = false; break;
                case "expired": _clock.Advance(WhatsAppChatBase.Window); break;
                case "channel": Actor = Actor with { Channel = CapabilityChannel.Assistant }; break;
                default:
                    Row = Row with
                    {
                        Grant = change switch
                        {
                            "chat" => Grant with { ChatId = Guid.NewGuid() },
                            "account" => Grant with { UserId = Guid.NewGuid() },
                            "company" => Grant with { TenantId = Guid.NewGuid() },
                            "period" => Grant with { PeriodId = Guid.NewGuid() },
                            "phone" => Grant with { PhoneId = Guid.NewGuid() },
                            "renewed" => Grant with { AllowedAtUtc = Grant.AllowedAtUtc.AddSeconds(1) },
                            _ => throw new ArgumentOutOfRangeException(nameof(change)),
                        },
                    };
                    break;
            }
        }

        public IDisposable Enter(IdempotentRequest request)
        {
            Assert.Null(Request);
            Request = request;
            return this;
        }

        public void Dispose() => Request = null;

        public Task<Result<LinkedPersonTurn>> AskAsync(LinkedPersonQuestion question, CancellationToken ct)
        {
            Assert.NotNull(Request);
            Assert.Equal(Question, question.Text);
            Accepted.Add(Request);
            OnAsk?.Invoke();
            var id = WrongReceipt ? Guid.NewGuid() : Request.Key;
            return Task.FromResult(Result.Success(new LinkedPersonTurn(Grant.TenantId, Grant.UserId, question.Origin, id, _conversation, _turn)));
        }

        public Task<Result<LinkedPersonAnswer>> ReadAsync(LinkedPersonTurn turn, CancellationToken ct)
            => throw new InvalidOperationException("Falta revalidar el canal.");

        async Task<Result<LinkedPersonAnswer>> ILinkedPersonAssistant.ReadAsync(LinkedPersonTurn turn,
            Func<CancellationToken, Task<bool>> channelAllowed, CancellationToken ct)
        {
            Reads++;
            OnRead?.Invoke();
            if (!await channelAllowed(ct)) return AccessErrors.Wrong;
            AfterCheck?.Invoke();
            return new LinkedPersonAnswer(State, "Respuesta privada");
        }
    }
}
