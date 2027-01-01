using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using Microsoft.Extensions.Logging.Abstractions;
using static ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter.OpenRouterUsageLedgerDouble;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Almacenamiento sin red. Dos instancias comparten las claves y la transacción simulada del libro.</summary>
public sealed partial class PlatformClassificationPersistenceTests
{
    internal sealed class Store : IPlatformClassificationStore, IDisposable
    {
        private readonly PlatformClassificationBudgetTests.Bank bank = new();
        internal OpenRouterUsageLedgerDouble Data => bank.Store;
        internal PlatformClassificationAuthorization Grant { get; }
        internal OpenRouterUsageAttempt Attempt { get; }
        internal PlatformClassificationStorage State { get; set; }
        internal List<string> Locks { get; } = [];
        internal List<PlatformClassificationQuota> Quotas { get; } = [];
        internal Guid? AttemptOwner { get; set; }
        internal Guid? ReferenceOwner { get; set; }
        internal Action? AfterDay { get; set; }
        internal Action? AfterReference { get; set; }
        internal OpenRouterReceiptReading? Evidence { get; set; }

        internal Store()
        {
            Grant = bank.Add();
            var binding = Data.Operations[Grant.RequestId];
            Attempt = new(Grant.RequestId, Grant.AuthorizationId, binding);
            var quote = Data.Quote with { OperationId = Grant.RequestId, Binding = binding, DayUtc = Data.Budget.Daily!.DayUtc };
            var scope = Data.Scope with { Allowed = binding.Request };
            State = new(binding, new(Data.Budget, scope,
                new(Attempt.AttemptId, quote, Data.Clock.GetUtcNow().UtcDateTime, quote.ExpiresAtUtc, true), null), true);
            Evidence = new(quote, new(Attempt, "reference", Usd(0.25m)), true, true);
        }

        internal PlatformClassificationResolver Reader => new(this, Data.Clock);
        internal PlatformClassificationUsageWriter Writer => new(this, Data.Clock);
        internal OpenRouterUsageService Usage => new(Writer, Data, new(Data.Clock), Data.Clock, NullLogger<OpenRouterUsageService>.Instance);

        internal void Revoke() => State = State with { Ledger = State.Ledger with { Current = null, Tariff = null } };

        public Task<PlatformClassificationStorage?> ReadAsync(Guid organizationId, Guid requestId, CancellationToken ct) =>
            Task.FromResult<PlatformClassificationStorage?>(State);

        public Task<PlatformClassificationStorage?> LockOperationAsync(Guid organizationId, Guid requestId, CancellationToken ct)
        {
            Assert.Equal(Grant.OrganizationId, organizationId);
            Assert.Equal(Grant.RequestId, requestId);
            Locks.Add("operation");
            return ReadAsync(organizationId, requestId, ct);
        }

        public Task<Guid?> LockAttemptAsync(Guid authorizationId, CancellationToken ct)
        {
            Assert.Equal(Grant.AuthorizationId, authorizationId);
            Locks.Add("attempt");
            return Task.FromResult(AttemptOwner);
        }

        public Task LockQuotaAsync(Guid userId, DateOnly dayUtc, CancellationToken ct)
        {
            Assert.Equal(Attempt.Binding.Actor.UserId, userId);
            Assert.Equal(Data.Budget.Daily!.DayUtc, dayUtc);
            Locks.Add("quota");
            return Task.CompletedTask;
        }

        public Task LockMonthAsync(DateOnly monthUtc, CancellationToken ct)
        {
            Assert.Equal(Data.Budget.MonthUtc, monthUtc);
            Locks.Add("month");
            return Task.CompletedTask;
        }

        public Task LockDayAsync(DateOnly dayUtc, CancellationToken ct)
        {
            Assert.Equal(Data.Budget.Daily!.DayUtc, dayUtc);
            Locks.Add("day");
            AfterDay?.Invoke();
            return Task.CompletedTask;
        }

        public Task<OpenRouterReceiptReading?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct)
        {
            Assert.Equal(Grant.RequestId, operationId);
            Assert.Equal(Grant.AuthorizationId, attemptId);
            return Task.FromResult(Evidence);
        }

        public Task<Guid?> LockReferenceAsync(string reference, CancellationToken ct)
        {
            Assert.Equal("reference", reference);
            Locks.Add("reference");
            AfterReference?.Invoke();
            return Task.FromResult(ReferenceOwner);
        }

        public void Set(OpenRouterUsageEntry entry, OpenRouterUsageBudget budget, PlatformClassificationQuota quota)
        {
            Data.Set(entry, budget);
            AttemptOwner = entry.Attempt.OperationId;
            if (entry.Receipt is not null) ReferenceOwner = entry.Attempt.OperationId;
            Quotas.Add(quota);
            State = State with { Ledger = State.Ledger with { Entry = entry, Budget = budget } };
        }

        public void Dispose() => bank.Dispose();
    }
}
