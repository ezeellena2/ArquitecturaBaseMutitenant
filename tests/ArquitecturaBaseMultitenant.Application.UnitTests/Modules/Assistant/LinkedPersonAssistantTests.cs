using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>El puerto usa la cuenta del consumidor y vuelve a autorizar el resultado, incluso con recibo.</summary>
public sealed class LinkedPersonAssistantTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Repeated_message_keeps_the_engine_receipt_and_the_next_question_uses_its_own_key()
    {
        var f = new Fixture();
        var first = (await f.Port.AskAsync(f.Question, Ct)).Value;
        Assert.Equal(first, (await f.Port.AskAsync(f.Question, Ct)).Value);
        Assert.Single(f.Receipts);
        f.Request = new(Guid.NewGuid(), "second", "fixture");
        f.Origin = f.Origin with { MessageId = Guid.NewGuid() };
        var second = (await f.Port.AskAsync(f.Question, Ct)).Value;
        Assert.NotEqual(first.TurnId, second.TurnId);
        Assert.Equal(first.ConversationId, second.ConversationId);
        Assert.Equal(f.Request.Key, second.RequestId);
        Assert.Equal(2, f.Receipts.Count);
        Assert.DoesNotContain(f.Question.Text, f.Question.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_engine_decides_limits_without_a_second_attempt(bool monthly)
    {
        var f = new Fixture
        {
            Limit = monthly ? AssistantErrors.LimitMonthlyReached(60)
                : AssistantErrors.LimitDailyReached(60, 1, TimeProvider.System.GetUtcNow().UtcDateTime),
        };
        var result = await f.Port.AskAsync(f.Question, Ct);
        Assert.Equal(f.Limit, result.Error);
        Assert.Equal(1, f.Attempts);
        Assert.Empty(f.Receipts);
    }

    [Theory]
    [InlineData("actor")]
    [InlineData("channel")]
    [InlineData("account")]
    [InlineData("tenant")]
    [InlineData("session")]
    [InlineData("period")]
    [InlineData("phone")]
    [InlineData("module")]
    [InlineData("notice")]
    [InlineData("credential")]
    [InlineData("key")]
    [InlineData("permission")]
    public async Task An_unverified_scope_never_reaches_admission(string missing)
    {
        var f = new Fixture();
        var input = f.Question;
        switch (missing)
        {
            case "actor": f.Actor = null; break;
            case "channel": f.Actor = f.Actor! with { Channel = CapabilityChannel.Assistant }; break;
            case "account": f.Actor = f.Actor! with { OwnerUserId = Guid.NewGuid() }; break;
            case "tenant": f.Tenant.TenantId = Guid.NewGuid(); break;
            case "session": f.Active = false; break;
            case "period": f.Origin = f.Origin with { PeriodId = Guid.NewGuid() }; break;
            case "phone": f.Origin = f.Origin with { PhoneId = Guid.NewGuid() }; break;
            case "module": f.Module = false; break;
            case "notice": f.Notice = false; break;
            case "credential": f.Credential = Guid.NewGuid(); break;
            case "key": f.Request = null; break;
            case "permission": f.Use = false; break;
        }
        Assert.Equal(AccessErrors.Wrong, (await f.Port.AskAsync(input, Ct)).Error);
        Assert.Equal(0, f.Attempts);
    }

    [Theory]
    [InlineData("missing-scope")]
    [InlineData("whole")]
    [InlineData("lost-company")]
    [InlineData("permission")]
    [InlineData("module")]
    [InlineData("session")]
    [InlineData("chat")]
    [InlineData("message")]
    [InlineData("conversation")]
    [InlineData("other-turn")]
    [InlineData("regranted")]
    [InlineData("other-owner")]
    [InlineData("other-tenant")]
    [InlineData("request")]
    public async Task A_receipt_never_lets_the_caller_expand_the_scope_or_deliver_after_revocation(string change)
    {
        var f = new Fixture();
        var turn = (await f.Port.AskAsync(f.Question, Ct)).Value;
        var allowed = (await f.Port.ReadAsync(turn, Ct)).Value;
        Assert.Equal("privado", allowed.Text);
        Assert.DoesNotContain("privado", allowed.ToString());
        switch (change)
        {
            case "missing-scope": f.Reads = null; break;
            case "whole": f.Reads = [f.Reads![0] with { CompanyIds = null }]; break;
            case "lost-company": f.AfterRead = () => f.Companies.Remove(f.Company); break;
            case "permission": f.AfterRead = () => f.Use = false; break;
            case "module": f.AfterRead = () => f.Forms = false; break;
            case "session": f.AfterRead = () => f.Active = false; break;
            case "chat": turn = turn with { Origin = turn.Origin with { ChatId = Guid.NewGuid() } }; break;
            case "message": turn = turn with { Origin = turn.Origin with { MessageId = Guid.NewGuid() } }; break;
            case "conversation": turn = turn with { ConversationId = Guid.NewGuid() }; break;
            case "other-turn": turn = turn with { TurnId = Guid.NewGuid() }; break;
            case "regranted": f.AfterRead = () => f.Origin = f.Origin with { AllowedAtUtc = f.Origin.AllowedAtUtc.AddMinutes(1) }; break;
            case "other-owner": turn = turn with { AccountId = Guid.NewGuid() }; break;
            case "other-tenant": turn = turn with { TenantId = Guid.NewGuid() }; break;
            case "request": turn = turn with { RequestId = Guid.NewGuid() }; break;
        }
        Assert.Equal(AccessErrors.Wrong, (await f.Port.ReadAsync(turn, Ct)).Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_read_that_changed_is_not_reported_as_a_lost_permission(bool permitted)
    {
        var f = new Fixture();
        var turn = (await f.Port.AskAsync(f.Question, Ct)).Value;
        // La misma consulta ya no trae lo mismo.
        var read = new ReadCapability("probe_read", 1, Access.Business, [Permissions.Company.Members.Read], null, [])
        { Exposure = CapabilityExposure.Person, Routes = [], Screen = null };
        f.Reads = [f.Reads![0] with { Recheck = CapabilityReadCheck.Restore(read, System.Text.Json.JsonSerializer.SerializeToElement(new { }), _ => false) }];
        if (!permitted) f.Companies.Remove(f.Company);
        var answer = await f.Port.ReadAsync(turn, Ct);
        if (!permitted) Assert.Equal(AccessErrors.Wrong, answer.Error);
        else Assert.Equal((LinkedPersonAnswerState.Changed, null), (answer.Value.State, answer.Value.Text));
    }

    [Fact]
    public async Task A_different_message_cannot_reuse_a_receipt_and_revocation_during_admission_hides_it()
    {
        var f = new Fixture();
        var turn = (await f.Port.AskAsync(f.Question, Ct)).Value;
        f.Origin = f.Origin with { MessageId = Guid.NewGuid() };
        Assert.Equal(AccessErrors.Wrong, (await f.Port.AskAsync(f.Question, Ct)).Error);
        Assert.Equal(turn, Assert.Single(f.Receipts).Value);
        f.Request = new(Guid.NewGuid(), "other", "fixture");
        f.AfterAdmission = () => f.Active = false;
        Assert.Equal(AccessErrors.Wrong, (await f.Port.AskAsync(f.Question, Ct)).Error);
        Assert.Equal(2, f.Receipts.Count);
    }

    [Theory]
    [InlineData(LinkedPersonAnswerState.Pending)]
    [InlineData(LinkedPersonAnswerState.Stopped)]
    [InlineData(LinkedPersonAnswerState.Expired)]
    [InlineData(LinkedPersonAnswerState.Failed)]
    public async Task Non_completed_turns_expose_only_their_state(LinkedPersonAnswerState state)
    {
        var f = new Fixture { State = state };
        var turn = (await f.Port.AskAsync(f.Question, Ct)).Value;
        var result = await f.Port.ReadAsync(turn, Ct);
        Assert.Equal(new LinkedPersonAnswer(state, null), result.Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delivery_rechecks_both_companies_after_the_last_link_lookup(bool revoke)
    {
        var f = new Fixture();
        var turn = (await f.Port.AskAsync(f.Question, Ct)).Value;
        var checkedAfterRead = false;
        f.AfterRead = () => f.DuringLinkCheck = () =>
        {
            checkedAfterRead = true;
            if (revoke) f.Companies.Remove(f.Company);
        };

        var result = await f.Port.ReadAsync(turn, Ct);

        Assert.True(checkedAfterRead);
        Assert.True(f.Use);
        if (revoke)
        {
            Assert.Single(f.Companies);
            Assert.Equal(AccessErrors.Wrong, result.Error);
        }
        else
        {
            Assert.Equal(2, f.Companies.Count);
            Assert.Equal("privado", result.Value.Text);
        }
    }

    [Fact]
    public async Task Delivery_requires_assistant_use_in_the_same_final_read_as_both_companies()
    {
        var f = new Fixture();
        var turn = (await f.Port.AskAsync(f.Question, Ct)).Value;
        var approved = await f.Port.ReadAsync(turn, Ct);
        Assert.Equal("privado", approved.Value.Text);

        f.DuringScopeCheck = () => f.Use = false;
        var revoked = await f.Port.ReadAsync(turn, Ct);

        Assert.False(f.Use);
        Assert.Equal(2, f.Companies.Count);
        Assert.Equal(AccessErrors.Wrong, revoked.Error);
    }

    [Fact]
    public async Task A_new_session_cannot_take_over_the_original_actor_during_admission_or_delivery()
    {
        var f = new Fixture();
        var started = f.Origin.AllowedAtUtc.AddMinutes(-1);
        f.UserSession = started;
        f.Actor = f.Actor! with { SessionStartedAtUtc = started };
        var turn = (await f.Port.AskAsync(f.Question, Ct)).Value;
        Assert.Equal("privado", (await f.Port.ReadAsync(turn, Ct)).Value.Text);

        f.AfterRead = () => f.UserSession = started.AddSeconds(1);
        Assert.Equal(AccessErrors.Wrong, (await f.Port.ReadAsync(turn, Ct)).Error);
        Assert.Equal(AccessErrors.Wrong, (await f.Port.AskAsync(f.Question, Ct)).Error);
        Assert.Equal(1, f.Attempts);
    }

    [Theory]
    [InlineData("entry", 0)]
    [InlineData("notice", 0)]
    [InlineData("admission", 1)]
    [InlineData("receipt", 1)]
    public async Task Cancellation_prevents_admission_or_withholds_the_receipt_even_when_the_source_finishes(string at, int attempts)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var f = new Fixture();
        if (at == "entry") f.DuringLinkCheck = stop.Cancel;
        if (at == "notice") f.DuringNoticeCheck = stop.Cancel;
        if (at == "admission") f.AfterAdmission = stop.Cancel;
        if (at == "receipt") f.AfterAdmission = () => f.DuringLinkCheck = stop.Cancel;

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Port.AskAsync(f.Question, stop.Token));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(attempts, f.Attempts);
        Assert.Equal(attempts, f.Receipts.Count);
    }

    [Theory]
    [InlineData("entry", LinkedPersonAnswerState.Complete)]
    [InlineData("read", LinkedPersonAnswerState.Complete)]
    [InlineData("link", LinkedPersonAnswerState.Complete)]
    [InlineData("link", LinkedPersonAnswerState.Pending)]
    [InlineData("scope", LinkedPersonAnswerState.Complete)]
    public async Task Cancellation_withholds_the_answer_even_when_readers_finish(string at, LinkedPersonAnswerState state)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var f = new Fixture { State = state };
        var turn = (await f.Port.AskAsync(f.Question, Ct)).Value;
        if (at == "entry") f.DuringLinkCheck = stop.Cancel;
        if (at == "read") f.AfterRead = stop.Cancel;
        if (at == "link") f.AfterRead = () => f.DuringLinkCheck = stop.Cancel;
        if (at == "scope") f.DuringScopeCheck = stop.Cancel;

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Port.ReadAsync(turn, stop.Token));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(at == "entry" ? 0 : 1, f.Lookups);
    }

    private sealed class Fixture : ILinkedPersonTurnSource
    {
        private readonly Guid _user = Guid.NewGuid();
        private readonly Guid _conversation = Guid.NewGuid();
        internal FakeTenantContext Tenant { get; } = new() { TenantId = Guid.NewGuid(), TenantKind = TenantKind.Business };
        internal Guid Company { get; } = Guid.NewGuid();
        internal Dictionary<Guid, IReadOnlyList<string>> Companies { get; } = [];
        internal Dictionary<Guid, LinkedPersonTurn> Receipts { get; } = [];
        internal LinkedPersonOrigin Origin { get; set; } = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            TimeProvider.System.GetUtcNow().UtcDateTime);
        internal LinkedPersonQuestion Question => new(Origin, "texto privado");
        internal ExecutionActor? Actor { get; set; }
        internal IdempotentRequest? Request { get; set; } = new(Guid.NewGuid(), "first", "fixture");
        internal Guid? Credential { get; set; }
        internal DateTime? UserSession { get; set; }
        internal LinkedPersonAssistantRequester Port { get; }
        internal Error? Limit { get; init; }
        internal int Attempts { get; private set; }
        internal int Lookups { get; private set; }
        internal Action? DuringLinkCheck { get; set; }
        internal Action? DuringNoticeCheck { get; set; }
        internal Action? DuringScopeCheck { get; set; }
        internal bool Active { get; set; } = true;
        internal bool Module { get; set; } = true;
        internal bool Forms { get; set; } = true;
        internal bool Notice { get; set; } = true;
        internal bool Use { get; set; } = true;
        internal Action? AfterAdmission { get; set; }
        internal Action? AfterRead { get; set; }
        internal LinkedPersonAnswerState State { get; init; } = LinkedPersonAnswerState.Complete;
        internal AssistantReadRequirement[]? Reads { get; set; }

        internal Fixture()
        {
            Actor = new ExecutionActor(_user, Access.Business, Tenant.TenantId, "es-AR", "UTC")
            {
                TenantKind = TenantKind.Business,
                Channel = CapabilityChannel.WhatsApp,
            };
            Companies[Company] = [Permissions.Company.Members.Read];
            Companies[Guid.NewGuid()] = [Permissions.Company.Members.Read];
            Reads = [new([Permissions.Company.Members.Read], [], "forms", Companies.Keys.ToHashSet())];
            var user = InterfaceStub.Of<ICurrentUser>(new()
            {
                ["get_UserId"] = _ => _user,
                ["get_Access"] = _ => Access.Business,
                ["get_IntegrationCredentialId"] = _ => Credential,
                ["get_SessionStartedAtUtc"] = _ => UserSession,
            });
            Port = new LinkedPersonAssistantRequester(
                InterfaceStub.Of<IExecutionActorContext>(new() { ["get_Actor"] = _ => Actor }),
                user, Tenant, InterfaceStub.Of<IIdempotentRequestContext>(new() { ["get_Request"] = _ => Request }),
                Policy(user), this);
        }

        private AssistantAccessPolicy Policy(ICurrentUser user)
        {
            var session = new AssistantSessionPolicy(user, Tenant,
                InterfaceStub.Of<IActiveSessionReader>(new() { ["IsActiveAsync"] = _ => Task.FromResult(Active) }),
                InterfaceStub.Of<ILegalAcceptanceService>(new()
                {
                    ["GetPendingAsync"] = _ => Task.FromResult(Result.Success<IReadOnlyList<PendingLegalDocumentResponse>>([])),
                }));
            return new(user, session, InterfaceStub.Of<IFeatureService>(new()
            {
                ["IsEnabledAsync"] = args =>
                {
                    if ((string?)args[0] != "forms") return Task.FromResult(Module);
                    DuringScopeCheck?.Invoke();
                    return Task.FromResult(Forms);
                },
            }), InterfaceStub.Of<IPermissionService>(new()
            {
                ["GetBusinessPermissionsAsync"] = _ => Task.FromResult(new BusinessPermissions(
                    Use ? [Permissions.Assistant.Use] : [], Companies, [])
                { TenantId = Tenant.TenantId }),
            }), InterfaceStub.Of<IPlatformPermissionService>(new()), InterfaceStub.Of<IAssistantNoticeReader>(new()
            {
                ["get_CurrentVersion"] = _ => "v1",
                ["ExistsAsync"] = _ =>
                {
                    DuringNoticeCheck?.Invoke();
                    return Task.FromResult(Notice);
                },
            }));
        }

        public Task<bool> IsCurrentAsync(ExecutionActor actor, LinkedPersonOrigin origin, CancellationToken ct)
        {
            DuringLinkCheck?.Invoke();
            return Task.FromResult(actor == Actor && origin == Origin);
        }

        public Task<Result<LinkedPersonTurn>> AdmitAsync(ExecutionActor actor, LinkedPersonQuestion question,
            IdempotentRequest request, CancellationToken ct)
        {
            Attempts++;
            if (Limit is { } limit) return Task.FromResult(Result.Failure<LinkedPersonTurn>(limit));
            if (!Receipts.TryGetValue(request.Key, out var turn))
                Receipts.Add(request.Key, turn = new(Tenant.RequiredTenantId, _user, question.Origin, request.Key, _conversation, Guid.NewGuid()));
            AfterAdmission?.Invoke();
            return Task.FromResult(Result.Success(turn));
        }

        public Task<LinkedPersonReply?> FindAsync(ExecutionActor actor, Guid turnId, CancellationToken ct)
        {
            Lookups++;
            var receipt = Receipts.Values.SingleOrDefault(turn => turn.TurnId == turnId);
            AfterRead?.Invoke();
            return Task.FromResult(receipt is null ? null : new LinkedPersonReply(receipt, new(State, "privado"), Reads));
        }
    }
}
