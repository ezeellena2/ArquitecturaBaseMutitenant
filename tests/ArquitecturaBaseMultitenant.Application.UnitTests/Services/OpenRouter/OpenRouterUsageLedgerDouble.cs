using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Simula el bloqueo transaccional compartido entre dos instancias. No comprueba bloqueos de PostgreSQL.</summary>
internal sealed class OpenRouterUsageLedgerDouble : IOpenRouterUsageRepository, IUnitOfWork, IDisposable
{
    private readonly SemaphoreSlim gate = new(1);
    private readonly Dictionary<Guid, OpenRouterUsageEntry> entries = [];
    private readonly HashSet<string> references = new(StringComparer.Ordinal);
    private bool inside;

    internal static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);

    internal FakeTimeProvider Clock { get; } = new();
    internal OpenRouterUsageScope Scope { get; set; }
    internal OpenRouterUsageQuote Quote { get; set; }
    internal OpenRouterUsageBudget Budget { get; set; }
    internal OpenRouterUsageReceipt? Receipt { get; set; }
    internal bool CanReadLedger { get; set; } = true;
    internal int Writes { get; private set; }
    internal Action? OnLock { get; set; }
    internal Func<OpenRouterUsageEntry?, OpenRouterUsageBudget>? LoadPeriod { get; set; }
    internal Action<OpenRouterUsageBudget>? SavePeriod { get; set; }
    internal Dictionary<Guid, OpenRouterUsageBinding> Operations { get; } = [];
    internal OpenRouterUsageEntry Stored(Guid operationId) => entries[operationId];
    internal Func<OpenRouterTariffReading, OpenRouterTariffReading?> ReadTariff { get; set; } = reading => reading;
    internal Func<OpenRouterReceiptReading, OpenRouterReceiptReading?> ReadReceipt { get; set; } = reading => reading;
    internal OpenRouterUsageAttempt Attempt { get; }
    internal OpenRouterUsageEntry Entry => entries[Attempt.OperationId];

    internal OpenRouterUsageLedgerDouble(bool own = false) : this(DefaultScope(own)) { }

    private static OpenRouterUsageScope DefaultScope(bool own)
    {
        var actor = new OpenRouterUsageActor(Guid.CreateVersion7(), Access.Business,
            Guid.CreateVersion7(), Guid.CreateVersion7(), "test");
        var request = new OpenRouterUsageRequest("test.purpose", "test-model",
            own ? OpenRouterOwner.Organization : OpenRouterOwner.Platform);
        var account = new OpenRouterUsageAccount(actor.OrganizationId, request.Owner);
        return new(actor, request, true, true, true,
            new(Guid.CreateVersion7(), own ? actor.OrganizationId : null, 1, true),
            new(account, actor.UserId, 1, true, true));
    }

    internal OpenRouterUsageLedgerDouble(OpenRouterUsageScope scope)
    {
        Scope = scope;
        Attempt = new(Guid.CreateVersion7(), Guid.CreateVersion7(), OpenRouterUsagePolicy.Resolve(scope.Allowed, scope).Value);
        Budget = new(Attempt.Binding.Account, Guid.CreateVersion7(), Usd(1), Usd(0), Usd(0));
        Quote = new(Attempt.OperationId, Attempt.Binding, Guid.CreateVersion7(), Guid.CreateVersion7(),
            Budget.WindowId, Usd(1), Clock.GetUtcNow().UtcDateTime.AddMinutes(1));
    }

    internal OpenRouterUsageService Replica() =>
        new(this, this, new OpenRouterConnectionResolver(Clock), Clock, NullLogger<OpenRouterUsageService>.Instance);

    public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work,
        CommitPolicy policy, CancellationToken cancellationToken) where TResult : Result
    {
        Assert.Equal(CommitPolicy.OnSuccess, policy);
        await gate.WaitAsync(cancellationToken);
        try
        {
            inside = true;
            return await work(cancellationToken);
        }
        finally
        {
            inside = false;
            gate.Release();
        }
    }

    public async Task<OpenRouterUsageLedger?> ReadAsync(OpenRouterUsageAttempt attempt, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            return Snapshot(attempt);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<OpenRouterUsageLedger?> LockAsync(OpenRouterUsageAttempt attempt, CancellationToken ct)
    {
        Assert.True(inside);
        await Task.Yield();
        OnLock?.Invoke();
        return Snapshot(attempt);
    }

    private OpenRouterUsageLedger? Snapshot(OpenRouterUsageAttempt attempt)
    {
        if (!CanReadLedger) return null;
        var quote = Quote with { OperationId = attempt.OperationId };
        var scope = Scope;
        if (Operations.TryGetValue(attempt.OperationId, out var binding))
        {
            quote = quote with { Binding = binding };
            scope = scope with { Allowed = binding.Request };
        }
        var entry = entries.GetValueOrDefault(attempt.OperationId);
        var budget = LoadPeriod?.Invoke(entry) ?? Budget;
        if (budget.Daily is { } day)
        {
            quote = entry?.Quote ?? quote with
            {
                WindowId = budget.WindowId,
                DayUtc = day.DayUtc,
                ExpiresAtUtc = Clock.GetUtcNow().UtcDateTime.AddMinutes(1),
            };
        }
        var tariff = ReadTariff(new(entry?.Attempt.AttemptId ?? attempt.AttemptId, quote,
            quote.ExpiresAtUtc.AddMinutes(-1), quote.ExpiresAtUtc, true));
        return new(budget, scope, tariff, entry);
    }

    public Task<OpenRouterReceiptReading?> LockReceiptAsync(OpenRouterUsageAttempt attempt, CancellationToken ct)
    {
        Assert.True(inside);
        var entry = entries[attempt.OperationId];
        if (Receipt is not { } receipt || references.Contains(receipt.Reference) && entry.Receipt != receipt)
            return Task.FromResult<OpenRouterReceiptReading?>(null);
        return Task.FromResult(ReadReceipt(new(entry.Quote, receipt, true, true)));
    }

    public void Set(OpenRouterUsageEntry entry, OpenRouterUsageBudget budget)
    {
        Assert.True(inside);
        if (entry.Receipt is { } receipt) Assert.True(references.Add(receipt.Reference));
        entries[entry.Attempt.OperationId] = entry;
        SavePeriod?.Invoke(budget);
        Budget = budget;
        Writes++;
    }

    public void Dispose() => gate.Dispose();
}
