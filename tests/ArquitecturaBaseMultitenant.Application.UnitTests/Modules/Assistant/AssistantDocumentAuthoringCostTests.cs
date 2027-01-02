using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.Time;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>Crear un formulario desde un documento reserva y anota lo que de verdad puede gastar esa llamada, con los servicios reales.</summary>
public sealed class AssistantDocumentAuthoringCostTests
{
    private static readonly CurrencyCode Usd = CurrencyCode.Create("USD").Value;
    private static readonly AssistantPriceSnapshot Price = AssistantPriceSnapshot.Create(Guid.NewGuid(), "fake", "r1",
        Usd1(3), Usd1(15), Usd1(0.3m), Usd1(3.75m), Usd1(6), null, null, null, null, null, null);

    [Fact]
    public async Task A_long_answer_is_reserved_and_recorded_in_full()
    {
        var scene = new Scene(new AssistantCallUsage(1_000, 6_000, 0, 0, 0, 0, 0, true));

        var result = await scene.ProposeAsync(isCurrent: true);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal(AssistantCostPolicy.ReserveCall(Price, title: false, authoring: true), scene.Operation!.ReservedCost);
        Assert.Equal(6_000, scene.Call!.OutputTokens);
        Assert.Equal(new Money((1_000 * 3m + 6_000 * 15m) / 1_000_000m, Usd), scene.Call.Cost);
        Assert.False(scene.Call.IsEstimated);
    }

    [Fact]
    public async Task A_document_that_changed_before_the_call_costs_nothing()
    {
        var scene = new Scene(usage: null);

        var result = await scene.ProposeAsync(isCurrent: false);

        Assert.Equal(AssistantErrors.TurnNotFound, result.Error);
        Assert.Equal(0, scene.ProviderCalls);
        Assert.Equal(0m, scene.Call!.Cost.Amount);
        Assert.Equal(AssistantFinancialState.Completed, scene.Operation!.State);
    }

    private static Money Usd1(decimal amount) => new(amount, Usd);

    private sealed class Scene
    {
        private readonly AssistantOperatorChannelRequester _requester;
        private readonly ExecutionActor _actor = new(Guid.NewGuid(), Access.Business, Guid.NewGuid(), "es-AR", "UTC")
        { TenantKind = TenantKind.Business };

        public AssistantFinancialOperation? Operation { get; private set; }
        public AssistantFinancialCall? Call { get; private set; }
        public int ProviderCalls { get; private set; }

        public Scene(AssistantCallUsage? usage)
        {
            var clock = new FakeTimeProvider(new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero));
            AssistantPlatformKeyDailyQuota? quota = null;
            AssistantTurnWork? work = null;
            var finance = InterfaceStub.Of<IAssistantFinanceRepository>(new()
            {
                ["LockAsync"] = _ => Task.CompletedTask,
                ["GetOperationAsync"] = _ => Task.FromResult(Operation),
                ["GetPlatformQuotaAsync"] = _ => Task.FromResult(quota),
                ["ListOtherQuotaDaysAsync"] = _ => Task.FromResult<IReadOnlyList<AssistantDailyQuotaUsageRow>>([]),
                ["GetLatestMonthAsync"] = _ => Task.FromResult<AssistantBudgetMonth?>(null),
                ["GetCommittedAndReservedAmountAsync"] = _ => Task.FromResult(0m),
                ["ListCallsAsync"] = _ => Task.FromResult<IReadOnlyList<AssistantFinancialCall>>(Call is { } call ? [call] : []),
                ["Add"] = args =>
                {
                    if (args[0] is AssistantFinancialOperation operation) Operation = operation;
                    if (args[0] is AssistantFinancialCall call) Call = call;
                    if (args[0] is AssistantPlatformKeyDailyQuota row) quota = row;
                    return null;
                },
            });
            var zones = InterfaceStub.Of<ITimeZoneService>(new()
            {
                ["ConvertToLocal"] = args => (DateTime)args[0]!,
                ["GetDayRangeUtc"] = args =>
                {
                    var start = ((DateOnly)args[0]!).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                    return new DayRangeUtc(start, start.AddDays(1));
                },
            });
            var turns = InterfaceStub.Of<IAssistantTurnRepository>(new()
            {
                ["Add"] = args => { work = (AssistantTurnWork)args[0]!; return null; },
                ["GetWorkAsync"] = _ => Task.FromResult(work),
            });
            var identities = InterfaceStub.Of<IUserStatusReader>(new()
            {
                ["LockDeletionStatesAsync"] = _ => Task.FromResult(Result.Success<IReadOnlyList<UserDeletionStateRow>>(
                    [new(_actor.OwnerUserId, false)])),
            });
            var options = Options.Create(new AssistantOptions());
            var operations = InterfaceStub.Of<IAssistantOperationsReader>(new()
            {
                ["ReadAsync"] = _ => Task.FromResult(AssistantOperationsResponse.Default),
            });
            var writer = new AssistantUsageWriter(finance, clock);
            var preview = new AssistantAgentSimulationWriter(turns,
                new AssistantLimitGuard(finance, zones, new AssistantQuotaDayResolver(null!, null!, zones), clock, null!), writer,
                new AssistantChannelWorkFinalizer(writer), new AssistantSnapshotPrivacyGuard(identities),
                new AssistantRuntimePolicy(options, operations), clock);
            var ledger = new AssistantChannelLedgerService(null!, preview, new FakeUnitOfWork([]), clock,
                NullLogger<AssistantChannelLedgerService>.Instance);
            var authoring = InterfaceStub.Of<IAssistantChannelAuthoringProvider>(new()
            {
                ["Fits"] = _ => true,
                ["OpenAuthoringAsync"] = _ => Task.FromResult(Result.Success(InterfaceStub.Of<IChatClient>(new() { ["Dispose"] = _ => null }))),
                ["InvokeAuthoringAsync"] = _ =>
                {
                    ProviderCalls++;
                    return Task.FromResult(new AssistantChannelAuthoringProviderResponse([], "formulario", usage, null));
                },
            });
            var settings = InterfaceStub.Of<IAssistantSettingsService>(new()
            {
                ["RecordProviderOutcomeAsync"] = _ => Task.FromResult(Result.Success()),
            });
            _requester = new AssistantOperatorChannelRequester(null!, authoring, ledger, settings, options, clock);
        }

        public Task<Result<string>> ProposeAsync(bool isCurrent) => _requester.ExecuteAsync(Guid.NewGuid(), _actor,
            new AssistantChannelModel(new(AssistantMode.PlatformKey, Price.ModelId, "fake", AssistantEffort.Low), Price, Usd1(100), 1, 10,
                OffersAuthoring: true),
            new AssistantRequestPlace("es-AR", "UTC"), [new ChatMessage(ChatRole.User, "documento")], text => text,
            TestContext.Current.CancellationToken, _ => Task.FromResult(isCurrent));
    }
}
