using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantDocumentReplayTests
{
    [Fact]
    public async Task A_redelivered_extraction_returns_the_validated_receipt_before_accessing_the_provider_or_reserving_again()
    {
        var ct = TestContext.Current.CancellationToken;
        var scope = Guid.NewGuid();
        var target = new StructuredDocumentCandidate(Guid.NewGuid(), Guid.NewGuid(), "Remito", "Entrega", []);
        var job = new StructuredDocumentInput(new StructuredDocumentText("Ejemplo"), [target])
        {
            OperationId = Guid.NewGuid(),
            ChannelId = Guid.NewGuid(),
            DocumentId = Guid.NewGuid(),
            BeforeProviderAttempt = _ => throw new InvalidOperationException("El replay no llega al proveedor."),
        };
        var result = new StructuredDocumentExtraction([new(new StructuredCapturedValue(Guid.NewGuid(), Text: "REM-4"))]);
        var receipt = AssistantDocumentReplayPolicy.Write(AssistantDocumentReadKind.Extract, job, result);
        var ledger = new ReplayLedger(scope, job, Result.Success<string?>(receipt));
        var reader = new AssistantDocumentReader(null!, null!, null!, ledger, null!,
            new FakeTenantContext { TenantId = scope, TenantKind = TenantKind.Business }, null!, new FakeTimeProvider(),
            NullLogger<AssistantDocumentReader>.Instance);

        var reapplied = await reader.ExtractAsync(job, ct);
        var changedTarget = await reader.ExtractAsync(job with { Candidates = [target with { VersionId = Guid.NewGuid() }] }, ct);
        var changedReader = await reader.ClassifyAsync(job, ct);

        Assert.True(reapplied.IsSuccess);
        Assert.Equal("REM-4", Assert.Single(reapplied.Value.Values).Value.Text);
        Assert.Equal(ConversationAgentErrors.Uncertain, changedTarget.Error);
        Assert.Equal(ConversationAgentErrors.Uncertain, changedReader.Error);
        Assert.Null(AssistantDocumentReplayPolicy.Read<StructuredDocumentExtraction>(AssistantDocumentReadKind.Extract,
            job with { OperationId = Guid.NewGuid() }, receipt));
        Assert.Equal(3, ledger.Replays);
    }

    [Fact]
    public async Task An_uncertain_terminal_work_without_a_receipt_is_never_sent_again()
    {
        var scope = Guid.NewGuid();
        var job = new StructuredDocumentInput(new StructuredDocumentText("Ejemplo"), [])
        {
            OperationId = Guid.NewGuid(),
            ChannelId = Guid.NewGuid(),
            DocumentId = Guid.NewGuid(),
        };
        var ledger = new ReplayLedger(scope, job, Result.Failure<string?>(ConversationAgentErrors.Uncertain));
        var reader = new AssistantDocumentReader(null!, null!, null!, ledger, null!,
            new FakeTenantContext { TenantId = scope, TenantKind = TenantKind.Business }, null!, new FakeTimeProvider(),
            NullLogger<AssistantDocumentReader>.Instance);

        var stopped = await reader.ClassifyAsync(job, TestContext.Current.CancellationToken);

        Assert.Equal(ConversationAgentErrors.Uncertain, stopped.Error);
        Assert.Equal(1, ledger.Replays);
    }

    [Fact]
    public async Task The_financial_close_and_receipt_share_the_commit_and_the_real_work_writer_replays_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = new DateTime(2026, 12, 12, 19, 0, 0, DateTimeKind.Utc);
        var clock = new FakeTimeProvider(now);
        var identity = new AssistantChannelWorkIdentity(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var binding = new AssistantFinancialBinding(null, Access.Business, Guid.NewGuid(), identity.ChannelId, identity.ChannelConversationId);
        var work = AssistantTurnWork.CreateChannel(identity.TurnId, binding, "es-AR", "America/Argentina/Buenos_Aires", Guid.NewGuid(),
            "fake", "Low", AssistantKeyFunding.PlatformKey, now, now.AddMinutes(3));
        Assert.True(work.Claim(Guid.NewGuid(), now, TimeSpan.FromSeconds(45)));
        work.BeginCall(1);
        var cost = new Money(1m, CurrencyCode.Create("USD").Value);
        var price = AssistantPriceSnapshot.Create(work.ModelId, "fake", "r1", cost, cost, cost, cost, cost, null, null, null, null, null, null);
        var operation = AssistantFinancialOperation.Create(work.Id, binding, work.Funding, DateOnly.FromDateTime(now), 0, null, null,
            cost, price, null, now);
        operation.MarkInvoked();
        var finance = InterfaceStub.Of<IAssistantFinanceRepository>(new()
        {
            ["LockAsync"] = _ => Task.CompletedTask,
            ["GetOperationAsync"] = _ => Task.FromResult<AssistantFinancialOperation?>(operation),
            ["ListCallsAsync"] = _ => Task.FromResult<IReadOnlyList<AssistantFinancialCall>>([]),
        });
        var events = new List<string>();
        var uow = new FakeUnitOfWork(events);
        var channels = InterfaceStub.Of<IAssistantChannelWorkRepository>(new() { ["LockAsync"] = _ => Task.CompletedTask });
        var turns = InterfaceStub.Of<IAssistantTurnRepository>(new() { ["GetWorkAsync"] = _ => Task.FromResult<AssistantTurnWork?>(work) });
        string? receipt = null;
        var results = InterfaceStub.Of<IAssistantDocumentWorkResultRepository>(new()
        {
            ["Add"] = args =>
            {
                Assert.True(uow.InTransaction);
                Assert.Equal(AssistantFinancialState.Completed, operation.State);
                Assert.Equal(work.Id, args[0]);
                receipt = Assert.IsType<string>(args[1]);
                events.Add("receipt");
                return null;
            },
            ["FindAsync"] = _ => Task.FromResult(receipt),
        });
        var usage = new AssistantUsageWriter(finance, clock);
        var writer = new AssistantChannelWorkWriter(channels, turns, null!, usage, new AssistantChannelWorkFinalizer(usage), null!,
            Options.Create(new AssistantOptions()), clock, results);
        var ledger = new AssistantChannelLedgerService(writer, null!, uow, clock, NullLogger<AssistantChannelLedgerService>.Instance);

        var settled = await ledger.FinishDocumentAsync(identity, binding, new(null, null, null), "validado", ct);
        var replayed = await ledger.ReplayDocumentAsync(identity, binding, ct);
        var otherTenant = await ledger.ReplayDocumentAsync(identity, binding with { ScopeTenantId = Guid.NewGuid() }, ct);

        Assert.True(settled.IsSuccess);
        Assert.Equal("validado", replayed.Value);
        Assert.Equal(new[] { "receipt", "commit" }, events);
        Assert.Equal(AssistantErrors.TurnNotFound, otherTenant.Error);
    }

    private sealed class ReplayLedger(Guid tenantId, StructuredDocumentInput request, Result<string?> result) : IAssistantChannelWorkLedgerService
    {
        public int Replays { get; private set; }

        public Task<Result<string?>> ReplayDocumentAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, CancellationToken ct)
        {
            Assert.Equal(request.OperationId, turn.TurnId);
            Assert.Equal(request.DocumentId, turn.ChannelConversationId);
            Assert.Equal(request.ChannelId, turn.ChannelId);
            Assert.Equal(tenantId, binding.ScopeTenantId);
            Replays++;
            return Task.FromResult(result);
        }

        public Task<Result<AssistantTurnWork>> AdmitAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
            AssistantChannelModel model, AssistantRequestPlace place, CancellationToken ct) => throw new InvalidOperationException("No se vuelve a reservar.");

        public Task<Result> BeginAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, CancellationToken ct) =>
            throw new InvalidOperationException("No se vuelve a abrir la llamada.");

        public Task<Result> FinishAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
            AssistantChannelProviderResponse response, bool succeeded, CancellationToken ct) =>
            throw new InvalidOperationException("No se vuelve a cobrar.");

        public Task<Result> FinishDocumentAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
            AssistantChannelProviderResponse response, string? validatedResult, CancellationToken ct) =>
            throw new InvalidOperationException("No se vuelve a cobrar.");
    }
}
