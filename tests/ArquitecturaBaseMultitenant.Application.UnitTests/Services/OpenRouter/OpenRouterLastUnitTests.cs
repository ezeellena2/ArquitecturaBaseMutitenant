using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>
/// Contraste B5 con guarda y política reales. El doble aporta la operación y la reserva que ReadAsync no recibe.
/// No comprueba persistencia, exclusión entre réplicas ni conciliación real.
/// </summary>
public sealed class OpenRouterLastUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly OpenRouterUsageRequest Request =
        new("test.helpdesk.classification", "test-model", OpenRouterOwner.Organization);

    [Fact]
    public async Task Reading_only_free_balance_like_the_original_double_hides_the_last_answer()
    {
        var account = new Account();
        var operation = new Operation(account);
        var guard = new OpenRouterUsageGuard(operation);
        var binding = (await guard.ResolveAsync(Request, Ct)).Value;
        var response = await guard.ExecuteAsync<string>(binding, (original, _) =>
        {
            account.Free--;
            Assert.True(account.Attribute(operation.Id, original));
            return Task.FromResult<Result<string>>("classified");
        }, Ct);

        Assert.Equal(0, account.Free);
        Assert.Equal(AccessErrors.Wrong, response.Error);
        Assert.Equal(binding, Assert.Single(account.Receipts).Value);
        Assert.Equal(3, operation.Reads);
    }

    [Theory]
    [InlineData(false, "unchanged")]
    [InlineData(true, "unchanged")]
    [InlineData(false, "permission")]
    [InlineData(true, "rotation")]
    [InlineData(false, "policy")]
    [InlineData(true, "expired")]
    [InlineData(false, "identity")]
    public async Task Only_the_reserved_operation_can_finish_and_usage_stays_with_the_original_binding(
        bool lastDailyUnit, string change)
    {
        var account = new Account { LastDailyUnit = lastDailyUnit };
        var operation = new Operation(account);
        var guard = new OpenRouterUsageGuard(operation);
        var binding = (await guard.ResolveAsync(Request, Ct)).Value;
        var other = new Operation(account);
        var competitor = new OpenRouterUsageGuard(other);
        // Mismos datos y mismo vínculo antes de reservar. No identifican la operación.
        Assert.Equal(binding, (await competitor.ResolveAsync(Request, Ct)).Value);
        Assert.Equal(1, account.Free);
        account.Reserve(operation.Id, binding);
        Assert.Equal(0, account.Free);

        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = guard.ExecuteAsync<string>(binding, async (original, ct) =>
        {
            Assert.Equal(binding, original);
            sent.SetResult();
            await resume.Task.WaitAsync(ct);
            Assert.True(account.Attribute(operation.Id, original));
            return "classified";
        }, Ct);
        Assert.Same(sent.Task, await Task.WhenAny(sent.Task, pending).WaitAsync(Ct));
        try
        {
            await AssertBlockedAsync(competitor, binding);
            account.ChangeDuringCall(change);
        }
        finally
        {
            resume.TrySetResult();
        }

        var response = await pending;
        if (change == "unchanged") Assert.Equal("classified", response.Value);
        else
        {
            Assert.Equal(AccessErrors.Wrong, response.Error);
            Assert.Throws<InvalidOperationException>(() => response.Value);
        }

        Assert.Equal(3, operation.Reads);
        Assert.False(account.Attribute(operation.Id, binding));
        var receipt = Assert.Single(account.Receipts);
        Assert.Equal(operation.Id, receipt.Key);
        Assert.Equal(binding, receipt.Value);
        account.Held = null;
        Assert.Equal(0, account.Free);
        await AssertBlockedAsync(guard, binding);
        Assert.Single(account.Receipts);
    }

    private static async Task AssertBlockedAsync(OpenRouterUsageGuard guard, OpenRouterUsageBinding binding)
    {
        Assert.Equal(AccessErrors.Wrong, (await guard.ResolveAsync(Request, Ct)).Error);
        var result = await guard.ExecuteAsync<string>(binding,
            (_, _) => throw new InvalidOperationException("Unexpected second attempt."), Ct);
        Assert.Equal(AccessErrors.Wrong, result.Error);
    }

    private sealed record Reservation(Guid OperationId, OpenRouterUsageBinding Binding, DateTimeOffset Expires);

    /// <summary>Una única unidad ficticia. El comprobante se asienta por operación aun si se revoca la entrega.</summary>
    private sealed class Account
    {
        public FakeTimeProvider Clock { get; } = new();
        public bool LastDailyUnit { get; init; }
        public int Free { get; set; } = 1;
        public Reservation? Held { get; set; }
        public Dictionary<Guid, OpenRouterUsageBinding> Receipts { get; } = [];
        public OpenRouterUsageActor Actor { get; private set; } =
            new(Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(), Guid.CreateVersion7(), "web");
        public OpenRouterUsageConnection Connection { get; private set; }
        public bool Allowed { get; private set; } = true;
        public uint PolicyVersion { get; private set; } = 1;

        public Account() => Connection = new(Guid.CreateVersion7(), Actor.OrganizationId, 1, true);

        public void Reserve(Guid id, OpenRouterUsageBinding binding)
        {
            Assert.Null(Held);
            Assert.Equal(1, Free);
            Held = new(id, binding, Clock.GetUtcNow().AddTicks(1));
            Free--;
        }

        public bool Attribute(Guid id, OpenRouterUsageBinding binding) => Receipts.TryAdd(id, binding);

        public void ChangeDuringCall(string change)
        {
            switch (change)
            {
                case "unchanged": break;
                case "permission": Allowed = false; break;
                case "rotation": Connection = Connection with { Version = Connection.Version + 1 }; break;
                case "policy": PolicyVersion++; break;
                case "expired": Clock.SetUtcNow(Held!.Expires); break;
                case "identity": Actor = Actor with { UserId = Guid.CreateVersion7() }; break;
                default: throw new ArgumentOutOfRangeException(nameof(change));
            }
        }
    }

    /// <summary>Fuente por operación simulada. El identificador viene del servidor ficticio, nunca del pedido.</summary>
    private sealed class Operation(Account account) : IOpenRouterUsageSource
    {
        public Guid Id { get; } = Guid.CreateVersion7();
        public int Reads { get; private set; }

        public Task<OpenRouterUsageScope?> ReadAsync(OpenRouterUsageRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Reads++;
            var actor = account.Actor;
            var owner = new OpenRouterUsageAccount(actor.OrganizationId, Request.Owner);
            // Una reserva no repone saldo. Solo cubre a su operación mientras se ejecuta y vuelve la respuesta.
            var current = new OpenRouterUsageBinding(actor, request, owner, account.Connection.Id,
                account.Connection.Version, account.PolicyVersion);
            var covered = account.Held is { } held && held.OperationId == Id
                && held.Binding == current && account.Clock.GetUtcNow() < held.Expires;
            var available = account.Free > 0 || covered;
            var limits = new OpenRouterUsageLimits(owner, actor.UserId, account.PolicyVersion,
                !account.LastDailyUnit || available, account.LastDailyUnit || available);
            return Task.FromResult<OpenRouterUsageScope?>(new(actor, Request, account.Allowed, true, true,
                account.Connection, limits));
        }
    }
}
