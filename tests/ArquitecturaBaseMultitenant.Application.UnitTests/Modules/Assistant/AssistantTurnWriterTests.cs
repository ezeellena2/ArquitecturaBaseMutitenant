using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// KAN-66: al completar un turno, <see cref="AssistantTurnWriter"/> lee la cuota diaria una sola vez por turno (tanto con
/// la clave de la plataforma como con la clave propia) para calcular las consultas restantes del día.
/// </summary>
public sealed class AssistantTurnWriterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(AssistantKeyFunding.PlatformKey)]
    [InlineData(AssistantKeyFunding.OwnKey)]
    public async Task Complete_reads_the_daily_quota_once_for_each_funding(AssistantKeyFunding funding)
    {
        var fixture = new Fixture(funding);

        var completed = await fixture.Writer.CompleteAsync(fixture.Turn.Id, fixture.Lease, "Complete", null, Ct);

        Assert.True(completed.IsSuccess, completed.IsFailure ? completed.Error.Code : null);
        Assert.Equal(funding == AssistantKeyFunding.PlatformKey ? 1 : 0, fixture.Finance.PlatformQuotaReads);
        Assert.Equal(funding == AssistantKeyFunding.OwnKey ? 1 : 0, fixture.Finance.OwnQuotaReads);
        Assert.NotNull(fixture.Turns.SavedSnapshotJson);
        var snapshot = AssistantTurnJson.Restore<AssistantTurnSnapshot>(fixture.Turns.SavedSnapshotJson);
        Assert.Equal(3, snapshot.Result.Usage.RemainingMessages);
    }

    /// <summary>
    /// Lo que le queda a la persona al terminar el turno. Si cambió la zona, descuenta también lo usado en la otra fecha que no
    /// terminó. Si el turno cruzó la medianoche, informa su propio día: lo del siguiente no es de otra zona.
    /// </summary>
    [Theory]
    [InlineData(AssistantKeyFunding.PlatformKey, false, 1)]
    [InlineData(AssistantKeyFunding.OwnKey, false, 1)]
    [InlineData(AssistantKeyFunding.PlatformKey, true, 3)]
    [InlineData(AssistantKeyFunding.OwnKey, true, 3)]
    public async Task Complete_discounts_the_day_that_a_time_zone_change_left_open(AssistantKeyFunding funding, bool dayIsOver, int remaining)
    {
        var fixture = new Fixture(funding, dayEndsAtUtc: Fixture.NowUtc.AddHours(dayIsOver ? -1 : 3),
            otherDays: [new(DateOnly.FromDateTime(Fixture.NowUtc).AddDays(1), 1, 1, Fixture.NowUtc.AddHours(9))]);

        var completed = await fixture.Writer.CompleteAsync(fixture.Turn.Id, fixture.Lease, "Complete", null, Ct);

        Assert.True(completed.IsSuccess, completed.IsFailure ? completed.Error.Code : null);
        var snapshot = AssistantTurnJson.Restore<AssistantTurnSnapshot>(fixture.Turns.SavedSnapshotJson!);
        Assert.Equal(remaining, snapshot.Result.Usage.RemainingMessages);
    }

    [Theory]
    [InlineData(Access.Consumer, true)]
    [InlineData(Access.Business, false)]
    public async Task Complete_hides_monthly_used_cost_for_consumer_access(Access access, bool expectNullMonthlyUsed)
    {
        var fixture = new Fixture(AssistantKeyFunding.PlatformKey, access, budgetMonthId: Guid.CreateVersion7(), committedCost: 12.34m);

        var completed = await fixture.Writer.CompleteAsync(fixture.Turn.Id, fixture.Lease, "Complete", null, Ct);

        Assert.True(completed.IsSuccess, completed.IsFailure ? completed.Error.Code : null);
        Assert.NotNull(fixture.Turns.SavedSnapshotJson);
        var snapshot = AssistantTurnJson.Restore<AssistantTurnSnapshot>(fixture.Turns.SavedSnapshotJson);
        if (expectNullMonthlyUsed) Assert.Null(snapshot.Result.Usage.MonthlyUsedCost);
        else Assert.Equal(12.34m, snapshot.Result.Usage.MonthlyUsedCost?.Amount);
    }

    [Theory]
    [InlineData(AssistantKeyFunding.PlatformKey)]
    [InlineData(AssistantKeyFunding.OwnKey)]
    public async Task The_handoff_accounts_for_each_model_with_one_daily_query(AssistantKeyFunding funding)
    {
        var fixture = new Fixture(funding, openAuthoringMonth: true, operationAlreadyInvoked: false);
        var clock = new FakeTimeProvider(new DateTimeOffset(Fixture.NowUtc));
        var binding = new AssistantFinancialBinding(fixture.Owner, Access.Business, fixture.TenantId);
        var usage = new AssistantUsageWriter(fixture.Finance, clock);
        var ordinary = await usage.BeginCallAsync(binding, fixture.Turn.Id, 1, false, Ct);
        Assert.True(ordinary.IsSuccess);
        var costs = new AssistantCallUsage(1000, 4000, 0, 0, 0, 0, null, true);
        Assert.True((await usage.RecordUsageAsync(binding, fixture.Turn.Id, 1, costs, Ct)).IsSuccess);
        var usd = ordinary.Value.Call.Price.Input.Currency;
        Money rate = new(7m, usd);
        var qualified = AssistantPriceSnapshot.Create(Guid.NewGuid(), "qualified", "r2", rate, rate, rate, rate, rate,
            null, null, null, null, null, null);
        var denied = await usage.ReserveAuthoringRemainderAsync(binding, fixture.Turn.Id, 1, qualified, new Money(0.02m, usd), Ct);
        Assert.Equal(AssistantErrors.LimitMonthlyReachedCode, denied.Error.Code);
        Assert.Null(fixture.Finance.Operation.AuthoringPrice);

        var allowed = await usage.ReserveAuthoringRemainderAsync(binding, fixture.Turn.Id, 1, qualified, new Money(50m, usd), Ct);
        Assert.True(allowed.IsSuccess, allowed.IsFailure ? allowed.Error.Code : null);
        var next = await usage.BeginCallAsync(binding, fixture.Turn.Id, 2, false, Ct);
        Assert.True(next.IsSuccess);
        Assert.True((await usage.RecordUsageAsync(binding, fixture.Turn.Id, 2, costs, Ct)).IsSuccess);

        Assert.Equal("fixture-model", ordinary.Value.Call.Price.ProviderModelId);
        Assert.Equal(AssistantTechnicalLimits.MaxOutputTokens, ordinary.Value.Call.OutputTokens);
        Assert.Equal("qualified", next.Value.Call.Price.ProviderModelId);
        Assert.Equal(4000, next.Value.Call.OutputTokens);
        Assert.Equal(0.035m, next.Value.Call.Cost.Amount);
        Assert.Equal(funding == AssistantKeyFunding.PlatformKey ? 1 : 0, fixture.Finance.PlatformQuotaReads);
        Assert.Equal(funding == AssistantKeyFunding.OwnKey ? 1 : 0, fixture.Finance.OwnQuotaReads);
        Assert.True(fixture.Finance.Operation.ReservedCost.Amount > 0.01m);
        Assert.Equal([1, 2], fixture.Finance.Calls.Select(call => call.Sequence));
    }

    [Fact]
    public async Task The_handoff_renews_the_lease_without_a_second_guard()
    {
        var fixture = new Fixture(AssistantKeyFunding.PlatformKey, openAuthoringMonth: true, homeAuthoring: true);
        var originalDue = fixture.Work.LeaseExpiresAtUtc!.Value;
        Assert.True((await fixture.Writer.BeginCallAsync(fixture.Turn.Id, fixture.Lease, 1, Ct)).IsSuccess);
        Assert.True((await fixture.Writer.CheckpointAsync(fixture.Turn.Id, fixture.Lease, null,
            new AssistantCallUsage(10, 1, 0, 0, 0, 0, null, true), true, Ct)).IsSuccess);
        fixture.Clock.Advance(TimeSpan.FromSeconds(10));

        var checkpoint = await fixture.Writer.StartHomeAuthoringAsync(fixture.Turn.Id, fixture.Lease, 1, AssistantHomeAuthoringKind.Form, Ct);

        Assert.True(checkpoint.IsSuccess, checkpoint.IsFailure ? checkpoint.Error.Code : null);
        // KAN-709: la guardia del claim sigue viva y se reagenda sola al vencimiento renovado; el pase no arma otra cadena.
        Assert.Empty(fixture.Guards);
        var renewedDue = fixture.Work.LeaseExpiresAtUtc!.Value;
        Assert.Equal(originalDue.AddSeconds(10), renewedDue);
        var replacement = Guid.NewGuid();
        Assert.False(fixture.Work.Claim(replacement, originalDue, TimeSpan.FromSeconds(45)));
        Assert.True(fixture.Work.Claim(replacement, renewedDue, TimeSpan.FromSeconds(45)));
        Assert.Equal(AssistantHomeAuthoringKind.Form, fixture.Work.AuthoringHandoffKind);
        Assert.Equal(1, fixture.Finance.Operation.AuthoringAfterSequence);
    }

    /// <summary>
    /// IA-02: a quien pregunta le quitan el permiso de lo que la respuesta ya consultó. El texto que falta no se guarda; el uso del paso,
    /// sí. Mirarlo cuesta una lectura de permisos por guardado, sin importar cuánto consultó, y ninguna si no consultó nada.
    /// </summary>
    [Fact]
    public async Task Text_written_with_a_revoked_read_is_not_saved_but_the_usage_of_its_call_is()
    {
        var fixture = new Fixture(AssistantKeyFunding.PlatformKey);
        var (writer, turnId, lease) = (fixture.Writer, fixture.Turn.Id, fixture.Lease);
        Assert.True((await writer.BeginCallAsync(turnId, lease, 1, Ct)).IsSuccess);

        var gate = await fixture.ReadsOfAsync(() => writer.CheckpointAsync(turnId, lease, "Hola. ", null, false, Ct));
        for (var index = 0; index < 5; index++) writer.Remember(Fixture.RolesRead);
        Assert.Equal(gate + 1, await fixture.ReadsOfAsync(() => writer.CheckpointAsync(turnId, lease, "Hay tres roles", null, false, Ct)));

        fixture.Held.Granted.Remove(Permissions.Roles.Read);
        var refused = await writer.CheckpointAsync(turnId, lease, ": Dueño", null, false, Ct);
        Assert.Equal(AssistantErrors.TurnAccessRevoked, refused.Error);
        Assert.Equal(["Hola. ", "Hay tres roles"], fixture.Turns.SavedText);

        var usage = new AssistantCallUsage(1_200, 40, 0, 0, 0, 0, null, true);
        Assert.True((await writer.CheckpointAsync(turnId, lease, null, usage, true, Ct)).IsSuccess);
        Assert.Equal(1_200, Assert.Single(fixture.Finance.Calls).InputTokens);
        // Tampoco sale otra llamada al modelo con lo que ya no puede ver.
        Assert.Equal(AssistantErrors.TurnAccessRevoked, (await writer.BeginCallAsync(turnId, lease, 2, Ct)).Error);
    }

    /// <summary>
    /// La respuesta que iba a terminar se cierra con su motivo y conserva su copia, así la persona no recibe «No encontramos esa
    /// conversación.». La que ya había fallado se queda con el suyo: no entrega nada nuevo, como una retomada después de una caída.
    /// </summary>
    [Theory]
    [InlineData("Complete", null, AssistantErrors.TurnAccessRevokedCode)]
    [InlineData("Stopped", null, AssistantErrors.TurnAccessRevokedCode)]
    [InlineData("Failed", AssistantErrors.ProviderUncertainCode, AssistantErrors.ProviderUncertainCode)]
    public async Task Closing_after_the_revocation_says_why_and_keeps_the_copy(string status, string? code, string shown)
    {
        var fixture = new Fixture(AssistantKeyFunding.PlatformKey);
        fixture.Writer.Remember(Fixture.RolesRead);
        fixture.Held.Granted.Remove(Permissions.Roles.Read);

        var closed = await fixture.Writer.CompleteAsync(fixture.Turn.Id, fixture.Lease, status, code, Ct);

        Assert.True(closed.IsSuccess, closed.IsFailure ? closed.Error.Code : null);
        Assert.NotNull(fixture.Turns.SavedSnapshotJson);
        var snapshot = AssistantTurnJson.Restore<AssistantTurnSnapshot>(fixture.Turns.SavedSnapshotJson);
        Assert.Equal((shown, AssistantMessageStatus.Failed), (snapshot.ErrorCode, snapshot.Result.Message.Status));
        Assert.Equal((AssistantTurnStatus.Failed, AssistantTurnStatus.Failed), (fixture.Turn.Status, fixture.Work.Status));
    }

    /// <summary>
    /// Con una pregunta hecha desde una pantalla, a la IA se le explica qué recibe de ella. No al seguir con la autoría: ese pedido no
    /// lleva la pantalla.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_screen_is_explained_to_the_model_unless_the_turn_goes_on_with_authoring(bool handoff)
    {
        var fixture = new Fixture(AssistantKeyFunding.PlatformKey, openAuthoringMonth: handoff, homeAuthoring: handoff);
        fixture.AskFromScreen("business.forms");
        if (handoff)
        {
            Assert.True((await fixture.Writer.BeginCallAsync(fixture.Turn.Id, fixture.Lease, 1, Ct)).IsSuccess);
            Assert.True((await fixture.Writer.CheckpointAsync(fixture.Turn.Id, fixture.Lease, null,
                new AssistantCallUsage(10, 1, 0, 0, 0, 0, null, true), true, Ct)).IsSuccess);
            Assert.True((await fixture.Writer.StartHomeAuthoringAsync(fixture.Turn.Id, fixture.Lease, 1, AssistantHomeAuthoringKind.Form, Ct)).IsSuccess);
        }

        var claimed = await fixture.Writer.ClaimAsync(fixture.Turn.Id, fixture.Lease, Ct);

        Assert.True(claimed.IsSuccess, claimed.IsFailure ? claimed.Error.Code : null);
        Assert.Equal(!handoff, claimed.Value.Messages[0].Text.Contains("sin tu filtro", StringComparison.Ordinal));
    }

    private sealed class Fixture
    {
        /// <summary>La pregunta del turno, hecha desde una pantalla con un filtro puesto.</summary>
        public void AskFromScreen(string screen)
        {
            Turn.CaptureContext([Turn.UserMessageId]);
            Turns.Question = new(Turn.UserMessageId, AssistantMessageRole.User, "¿Cuántos hay?", AssistantMessageStatus.Complete, NowUtc, 0, [], [], null)
            {
                Context = new(screen, Filtered: true),
            };
        }

        internal static readonly AssistantReadRequirement RolesRead = new([Permissions.Roles.Read], [], null, new HashSet<Guid>());
        public StubPermissionService Held { get; }

        /// <summary>Cuántas veces se leen los permisos en un paso que sale bien.</summary>
        public async Task<int> ReadsOfAsync(Func<Task<Result>> step)
        {
            var before = Held.Reads;
            var result = await step();
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
            return Held.Reads - before;
        }

        internal static readonly DateTime NowUtc = new(2026, 11, 28, 15, 0, 0, DateTimeKind.Utc);
        public Guid Owner { get; } = Guid.CreateVersion7();
        public Guid TenantId { get; } = Guid.CreateVersion7();
        public Guid Lease { get; } = Guid.CreateVersion7();
        public AssistantTurn Turn { get; }
        public AssistantTurnWork Work { get; }
        public FakeTimeProvider Clock { get; }
        public List<(Guid TurnId, DateTime DueAtUtc)> Guards { get; } = [];
        public CountingFinanceRepository Finance { get; }
        public StubTurnRepository Turns { get; }
        public AssistantTurnWriter Writer { get; }

        public Fixture(AssistantKeyFunding funding, Access access = Access.Business, Guid? budgetMonthId = null, decimal committedCost = 0m,
            bool openAuthoringMonth = false, bool operationAlreadyInvoked = true, bool homeAuthoring = false,
            DateTime? dayEndsAtUtc = null, IReadOnlyList<AssistantDailyQuotaUsageRow>? otherDays = null)
        {
            var kind = access == Access.Consumer ? TenantKind.Personal : TenantKind.Business;
            var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc));
            Clock = clock;
            var actor = new StubActor(Owner, access, TenantId, kind);
            var conversation = AssistantConversation.Create(Owner, access, NowUtc);
            Turn = AssistantTurn.Create(conversation.Id, NowUtc);
            var userMessageId = Guid.CreateVersion7();
            var assistantMessageId = Guid.CreateVersion7();
            var bindingId = Guid.CreateVersion7();
            Turn.Bind(userMessageId, assistantMessageId, bindingId);

            var modelId = Guid.CreateVersion7();
            var work = AssistantTurnWork.Create(Turn.Id, Owner, access, TenantId, kind,
                "es-AR", "America/Argentina/Buenos_Aires", NowUtc.AddMinutes(-10), modelId, "fixture-model", "Low",
                funding, NowUtc.AddMinutes(-1), NowUtc.AddMinutes(5), offersAuthoringHandoff: homeAuthoring);
            Work = work;
            if (homeAuthoring) Turn.OfferActions(AssistantHomeAuthoringTool.Seal([AssistantAuthoringTools.ProposeForm]).ToArray());
            Assert.True(work.Claim(Lease, NowUtc, TimeSpan.FromSeconds(45)));

            var usd = CurrencyCode.Create("USD").Value;
            var price = AssistantPriceSnapshot.Create(modelId, "fixture-model", "r1",
                new(1m, usd), new(2m, usd), new(1m, usd), new(1m, usd), new(0.1m, usd), null, null, null, null, null, null);
            var day = DateOnly.FromDateTime(NowUtc);
            var month = openAuthoringMonth
                ? AssistantBudgetMonth.Create(TenantId, new DateOnly(day.Year, day.Month, 1), "America/Argentina/Buenos_Aires",
                    NowUtc.AddDays(-20), NowUtc.AddDays(2)) : null;
            budgetMonthId ??= month?.Id;
            var binding = new AssistantFinancialBinding(Owner, access, TenantId);
            var operation = AssistantFinancialOperation.Create(Turn.Id, binding, funding, day, dailyLimit: 10,
                budgetMonthId: budgetMonthId, budget: budgetMonthId is null ? null : new(50m, usd),
                reservation: new(0.01m, usd), price: price, titlePrice: null, nowUtc: NowUtc);
            if (operationAlreadyInvoked) operation.MarkInvoked();

            var platformQuota = AssistantPlatformKeyDailyQuota.Create(Owner, access == Access.Business ? TenantId : null, day);
            var ownQuota = AssistantOwnKeyDailyQuota.Create(Owner, day);
            for (var index = 0; index < 6; index++)
            {
                platformQuota.Reserve();
                platformQuota.Consume();
                ownQuota.Reserve();
                ownQuota.Consume();
            }
            platformQuota.Reserve();
            ownQuota.Reserve();
            if (dayEndsAtUtc is { } endsAtUtc)
            {
                platformQuota.KeepUntil(endsAtUtc);
                ownQuota.KeepUntil(endsAtUtc);
            }

            Finance = new CountingFinanceRepository(operation, platformQuota, ownQuota, committedCost, month, otherDays ?? []);
            Turns = new StubTurnRepository(Turn, work, conversation, NowUtc);
            var durable = new StubDurableRepository(bindingId, conversation.Id, NowUtc);
            var identities = new StubIdentityReader(Owner);
            var session = new AssistantSessionPolicy(actor, actor, new StubSession(Owner, TenantId, kind), new StubLegalService());
            var features = new StubFeatureService();
            var noticeReader = new StubNoticeReader();
            var permissions = Held = new StubPermissionService(TenantId, homeAuthoring);
            var platformPermissions = new StubPlatformPermissionService();
            var accessPolicy = new AssistantAccessPolicy(actor, session, features, permissions, platformPermissions, noticeReader);
            var noticePolicy = new AssistantNoticePolicy(actor, new StubLegalReader(), accessPolicy, features, platformPermissions, noticeReader, clock);
            var tools = new AssistantToolResolver(new AssistantToolCatalog([], new CapabilityInvoker(new AssistantCapabilityCaller(accessPolicy, features), new StubReadOnlyScope())), new StubReadOnlyScope());
            var conversationPolicy = new AssistantConversationPolicy(noticePolicy, tools, null!, actor, accessPolicy, null!, null!, null!);
            var usageWriter = new AssistantUsageWriter(Finance, clock);
            var identityResolver = new AssistantExecutionIdentityResolver(actor, actor);
            var privacy = new AssistantSnapshotPrivacyGuard(identities);
            var options = Options.Create(new AssistantOptions());
            var queue = AssistantAccessPolicyTests.Stub.Of<IMessageQueue>(new()
            {
                ["SendAsync"] = args =>
                {
                    var queued = Assert.IsType<ExecuteAssistantTurn>(args[0]);
                    Guards.Add((queued.TurnId, clock.GetUtcNow().UtcDateTime.Add(Assert.IsType<TimeSpan>(args[1]))));
                    return Task.CompletedTask;
                },
            });
            var rate = new Money(7m, usd);
            var technical = new AssistantModelTechnicalResponse(true, true, true, true, true, [AssistantEffort.Low],
                AssistantTechnicalLimits.MaxInputTokens, AssistantTechnicalLimits.AuthoringMaxOutputTokens, rate, rate, rate, null);
            var qualified = new AssistantModelPriceResponse(Guid.NewGuid(), "Calificado", AssistantProvider.Anthropic, "qualified",
                rate, rate, true, 0, technical);
            var reference = AssistantModelReferenceBuilder.Build(qualified);
            var config = new AssistantRuntimeConfiguration(AssistantMode.PlatformKey, qualified, reference, AssistantEffort.Low, 10,
                new Money(50m, usd), 30);
            var model = AssistantAccessPolicyTests.Stub.Of<IAssistantConfigurationPolicy>(new()
            {
                ["ResolveAuthoringAsync"] = _ => Task.FromResult(Result.Success(config)),
            });
            var selector = homeAuthoring ? new AssistantHomeAuthoringPolicy(new AssistantAuthoringTools(new StubReadOnlyScope(), accessPolicy),
                model, null!, null!, options) : null;
            Writer = new AssistantTurnWriter(Turns, durable, conversationPolicy, usageWriter, identityResolver,
                privacy, new AssistantTurnSignalIssuer(queue, options, new FakeLiveNoticeOutbox(), Turns,
                    InterfaceStub.Of<IAssistantTurnPlacesReader>(new()
                    {
                        ["ReadTurnPlacesAsync"] = _ => Task.FromResult(new AssistantTurnPlaceLimitsRow(10, 50)),
                    })), clock,
                selector);
        }
    }

    private sealed class CountingFinanceRepository(
        AssistantFinancialOperation operation,
        AssistantPlatformKeyDailyQuota platformQuota,
        AssistantOwnKeyDailyQuota ownQuota,
        decimal committedCost, AssistantBudgetMonth? month, IReadOnlyList<AssistantDailyQuotaUsageRow> otherDays) : IAssistantFinanceRepository
    {
        public int PlatformQuotaReads { get; private set; }
        public int OwnQuotaReads { get; private set; }
        public AssistantFinancialOperation Operation => operation;
        public List<AssistantFinancialCall> Calls { get; } = [];

        public Task LockAsync(AssistantFinancialBinding binding, Guid operationId, CancellationToken ct) => Task.CompletedTask;
        public Task<AssistantFinancialOperation?> GetOperationAsync(AssistantFinancialBinding binding, Guid operationId, CancellationToken ct) =>
            Task.FromResult<AssistantFinancialOperation?>(operation);
        public Task<AssistantPlatformKeyDailyQuota?> GetPlatformQuotaAsync(Guid userId, Guid? organizationId, DateOnly dayUtc, CancellationToken ct)
        {
            PlatformQuotaReads++;
            return Task.FromResult<AssistantPlatformKeyDailyQuota?>(platformQuota);
        }
        public Task<AssistantOwnKeyDailyQuota?> GetOwnQuotaAsync(Guid userId, DateOnly dayUtc, CancellationToken ct)
        {
            OwnQuotaReads++;
            return Task.FromResult<AssistantOwnKeyDailyQuota?>(ownQuota);
        }
        public Task<IReadOnlyList<AssistantDailyQuotaUsageRow>> ListOtherQuotaDaysAsync(Guid userId, Guid? organizationId, AssistantKeyFunding funding,
            DateOnly day, DateTime nowUtc, CancellationToken ct) => Task.FromResult(otherDays);
        public Task<AssistantBudgetMonth?> GetLatestMonthAsync(Guid organizationId, DateTime nowUtc, CancellationToken ct) => Task.FromResult<AssistantBudgetMonth?>(null);
        public Task<AssistantBudgetMonth?> GetLatestPersonalMonthAsync(DateTime nowUtc, CancellationToken ct) => Task.FromResult<AssistantBudgetMonth?>(null);
        public Task<AssistantBudgetMonth?> GetMonthAsync(Guid monthId, CancellationToken ct) =>
            Task.FromResult(month?.Id == monthId ? month : null);
        public Task<decimal> GetCommittedAndReservedAmountAsync(Guid monthId, AssistantKeyFunding funding, CancellationToken ct) =>
            Task.FromResult(operation.ReservedCost.Amount);
        public Task<decimal> GetCommittedCostAsync(Guid monthId, AssistantKeyFunding funding, CancellationToken ct) => Task.FromResult(committedCost);
        public Task<IReadOnlyList<AssistantFinancialCall>> ListCallsAsync(Guid operationId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AssistantFinancialCall>>(Calls);
        public void Add(AssistantFinancialOperation value) { }
        public void Add(AssistantPlatformKeyDailyQuota quota) { }
        public void Add(AssistantOwnKeyDailyQuota quota) { }
        public void Add(AssistantBudgetMonth month) { }
        public void Add(AssistantFinancialCall call) => Calls.Add(call);
        public void Add(AssistantUsageFact fact) { }
    }

    private sealed class StubTurnRepository(AssistantTurn turn, AssistantTurnWork work, AssistantConversation conversation, DateTime nowUtc) : IAssistantTurnRepository
    {
        public string? SavedSnapshotJson { get; private set; }
        public List<string> SavedText { get; } = [];
        public AssistantMessageResponse? Question { get; set; }

        public Task<IReadOnlyList<RecoveryPosition>> ListRescuableAsync(DateTime now, DateTime createdBeforeUtc, RecoveryPosition? after, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> IsReadyAsync(Guid turnId, DateTime now, CancellationToken ct) => throw new NotSupportedException();
        public Task<DateTime?> FindLiveLeaseExpiryAsync(Guid turnId, DateTime now, CancellationToken ct) => throw new NotSupportedException();
        public Task<AssistantTurnWork?> LockReadyAsync(Guid turnId, DateTime now, CancellationToken ct) => throw new NotSupportedException();
        public Task<AssistantTurnLoad> CountPlacesAsync(AssistantTurnWork turn, DateTime now, bool lockPlaces, CancellationToken ct) => throw new NotSupportedException();
        public Task LockPlacesAsync(Guid? scopeTenantId, bool platformKey, CancellationToken ct) => Task.CompletedTask;
        public Task<AssistantTurnWork?> LockNextQueuedAsync(Guid? scopeTenantId, IReadOnlyCollection<Guid> except, CancellationToken ct) =>
            Task.FromResult<AssistantTurnWork?>(null);
        public Task<AssistantTurnWork?> LockNextPlatformKeyQueuedAsync(IReadOnlyCollection<Guid> except, int organizationPlaces, DateTime nowUtc,
            CancellationToken ct) => Task.FromResult<AssistantTurnWork?>(null);
        public Task<AssistantTurnWork?> GetWorkAsync(Guid turnId, bool forUpdate, CancellationToken ct) => Task.FromResult<AssistantTurnWork?>(turnId == work.Id ? work : null);
        public Task<AssistantTurnStreamRow?> ReadStreamAsync(Guid owner, Access access, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<AssistantTurnTitleRow?> ReadTitleAsync(Guid owner, Access access, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TurnExistsAsync(Guid owner, Access access, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IAssistantTurn?> GetAsync(Guid owner, Access access, Guid turnId, bool forUpdate, CancellationToken ct) => Task.FromResult<IAssistantTurn?>(turnId == turn.Id ? turn : null);
        public Task<Guid?> FindActiveAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => Task.FromResult<Guid?>(null);
        public Task<IAssistantConversation?> GetConversationAsync(Guid owner, Access access, Guid id, uint? version, CancellationToken ct) => Task.FromResult<IAssistantConversation?>(conversation);
        public Task<IReadOnlyList<AssistantHistoryMessageRow>> ListHistoryPrivacyAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AssistantHistoryMessageRow>>(Question is null ? [] : [new(Question.Id, nameof(AssistantMessageRole.User), true, [], true)]);
        public Task<IReadOnlyList<AssistantMessageResponse>> ListMessagesAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct, IReadOnlyList<Guid>? messageIds = null, System.Globalization.CultureInfo? culture = null) =>
            Task.FromResult<IReadOnlyList<AssistantMessageResponse>>(Question is { } asked && messageIds?.Contains(asked.Id) == true ? [asked] : [new(turn.AssistantMessageId, AssistantMessageRole.Assistant, "Respuesta", AssistantMessageStatus.Generating, nowUtc, 0, [], [], null)]);
        public Task<bool> ValidateAttachmentsAsync(Guid owner, Access access, Guid conversationId, IReadOnlyList<Guid> ids, CancellationToken ct) => Task.FromResult(true);
        public Task BindAttachmentsAsync(Guid owner, Access access, Guid conversationId, Guid messageId, IReadOnlyList<Guid> ids, CancellationToken ct) => Task.CompletedTask;
        public IAssistantTurn Add(Guid conversationId, Access access, DateTime now) => throw new NotSupportedException();
        public Guid AddMessage(Guid conversationId, Access access, string role, string status, string? text, DateTime now, IReadOnlyCollection<Guid>? subjects = null, IReadOnlyCollection<AssistantSubjectLabel>? subjectLabels = null, string? contextJson = null) => throw new NotSupportedException();
        public void Add(AssistantTurnWork value) => throw new NotSupportedException();
        public void Touch(IAssistantConversation value, DateTime now) => value.Touch(now);
        public void TouchActivity(IAssistantConversation value, DateTime now) => value.Touch(now);
        public Task CheckpointMessageAsync(Guid owner, Access access, IAssistantTurn value, string? text, string? status, CancellationToken ct)
        {
            if (text is not null) SavedText.Add(text);
            return Task.CompletedTask;
        }
        public Task FinishMessageStatusAsync(Guid owner, Access access, IAssistantTurn value, string status, CancellationToken ct) => Task.CompletedTask;
        public Task AddSubjectsAsync(Guid owner, Access access, Guid bindingId, IReadOnlyList<Guid> subjects, IReadOnlyList<AssistantSubjectLabel> subjectLabels, CancellationToken ct, IReadOnlyList<Guid>? memberSubjects = null, AssistantStoredSource? source = null, string? queryKey = null, IReadOnlyList<AssistantMessageChoiceResponse>? choices = null, System.Text.Json.JsonElement? choiceArguments = null) => Task.CompletedTask;
        public Task SetSnapshotAsync(Guid owner, Access access, Guid bindingId, string? snapshot, CancellationToken ct)
        {
            SavedSnapshotJson = snapshot;
            return Task.CompletedTask;
        }
        public Task CancelConversationAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class StubDurableRepository(Guid bindingId, Guid conversationId, DateTime nowUtc) : IAssistantDurableRepository
    {
        private readonly AssistantDurableOperationRow _row = new(new("assistant.turn", bindingId, 200, null), conversationId, "hash", "/messages", "{}", null, 1, nowUtc);
        public Task LockAsync(Guid owner, Access access, Guid key, Guid? conversation, CancellationToken ct) => Task.CompletedTask;
        public Task<AssistantDurableOperationRow?> GetByKeyAsync(Guid owner, Access access, Guid key, CancellationToken ct) => Task.FromResult<AssistantDurableOperationRow?>(_row);
        public Task<AssistantDurableOperationRow?> GetByIdAsync(Guid owner, Access access, Guid id, CancellationToken ct) => Task.FromResult<AssistantDurableOperationRow?>(id == bindingId ? _row : null);
        public Entity Add(Guid owner, Access access, IdempotentRequest request, Guid conversation, IdempotentReference reference, string snapshot, string? quickKey, DateTime now, Guid[]? subjectUserIds = null) => throw new NotSupportedException();
        public Task RemoveContentAsync(Guid owner, Access access, Guid conversation, CancellationToken ct) => Task.CompletedTask;
        public Task<bool> StageFileCleanupAsync(Guid owner, Access access, Guid conversation, DateTime now, CancellationToken ct) => Task.FromResult(false);
    }

    private sealed class StubActor(Guid owner, Access access, Guid tenantId, TenantKind kind) : ICurrentUser, ITenantContext
    {
        public Guid? UserId => owner;
        public Access? Access => access;
        public Guid? TenantId => tenantId;
        public TenantKind? TenantKind => kind;
        public Guid RequiredTenantId => tenantId;
    }

    private sealed class StubIdentityReader(Guid owner) : IUserStatusReader
    {
        public Task<UserStatus?> GetStatusAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<UserStatus?>(userId == owner ? UserStatus.Active : null);
        public Task<IReadOnlyCollection<Guid>> ListActiveAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<Guid>>([owner]);
        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> ListDeletionStatesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success<IReadOnlyList<UserDeletionStateRow>>(userIds.Select(id => new UserDeletionStateRow(id, false)).ToArray()));
        public Task LockForCleanupAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> LockDeletionStatesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            ListDeletionStatesAsync(userIds, cancellationToken);
    }

    private sealed class StubSession(Guid owner, Guid tenant, TenantKind expected) : IActiveSessionReader
    {
        public Task<bool> IsActiveAsync(Guid userId, Access access, Guid? tenantId, TenantKind? kind, CancellationToken ct) =>
            Task.FromResult(userId == owner && tenantId == tenant && kind == expected);
    }

    private sealed class StubLegalReader : ILegalReader
    {
        public Task<IReadOnlyList<PendingLegalDocumentResponse>> ListPendingAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PendingLegalDocumentResponse>>([]);
        public Task<IReadOnlyList<LegalVersionRow>> ListVersionsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<PlatformLegalContentResponse>> ListContentsAsync(Guid documentId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LegalDocumentRow?> FindCurrentAsync(LegalDocumentKind kind, string culture, DateTime nowUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class StubLegalService : ILegalAcceptanceService
    {
        public Task<Result<IReadOnlyList<PendingLegalDocumentResponse>>> GetPendingAsync(CancellationToken ct) =>
            Task.FromResult(Result.Success<IReadOnlyList<PendingLegalDocumentResponse>>([]));
        public Task<Result> AcceptAsync(AcceptLegalRequest request, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class StubFeatureService : IFeatureService
    {
        public Task<bool> IsEnabledAsync(string key, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<IReadOnlyList<string>> ListEnabledAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>(["assistant"]);
    }

    private sealed class StubNoticeReader : IAssistantNoticeReader
    {
        public string CurrentVersion => "v1";
        public Task<bool> ExistsAsync(Guid ownerUserId, string noticeVersion, CancellationToken ct) => Task.FromResult(true);
    }

    private sealed class StubPermissionService(Guid tenantId, bool homeAuthoring) : IPermissionService
    {
        public List<string> Granted { get; } = homeAuthoring ? [Permissions.Assistant.Use, Permissions.Forms.Manage]
            : [Permissions.Assistant.Use, Permissions.Roles.Read];
        public int Reads { get; private set; }
        private BusinessPermissions Current => new([.. Granted], new Dictionary<Guid, IReadOnlyList<string>>(), [Permissions.Assistant.Use])
        { TenantId = tenantId };
        public Task<IReadOnlyList<string>> GetAssignedOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Current.Assigned);
        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Current.Organization);
        public Task<IReadOnlyList<string>> GetCompanyPermissionsAsync(Guid userId, Guid companyId, CancellationToken cancellationToken) => Task.FromResult(Current.Organization);
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetPermissionsByCompanyAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Current.ByCompany);
        public Task<BusinessPermissions> GetBusinessPermissionsAsync(Guid userId, CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Current);
        }
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<bool> HasCompanyPermissionAsync(Guid userId, Guid companyId, string permission, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<bool> HasCompanyPermissionAsync(BusinessPermissions granted, Guid companyId, string permission, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<bool> HasCompanyRequirementAsync(Guid userId, Guid companyId, string permission, string? organizationPermission, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class StubPlatformPermissionService : IPlatformPermissionService
    {
        public Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class StubReadOnlyScope : ICapabilityReadOnlyScope
    {
        public Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work, CancellationToken ct) where TService : notnull =>
            throw new NotSupportedException();
        public bool IsStatementTimeout(Exception exception) => false;
    }
}
