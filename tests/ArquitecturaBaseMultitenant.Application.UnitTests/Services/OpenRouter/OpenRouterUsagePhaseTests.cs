using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>
/// B5 sin Asistente. Dos copias ficticias comparten una reserva para la misma operación de Soporte.
/// Solo la guarda y su política son reales. No prueba almacenamiento ni exclusión entre procesos.
/// </summary>
public sealed class OpenRouterUsagePhaseTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly OpenRouterUsageRequest Classification =
        new("test.helpdesk.classification", "test-model", OpenRouterOwner.Organization);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Two_admitted_attempts_dispatch_once_and_only_the_winner_can_return_its_answer(bool stillAuthorized)
    {
        var helpdesk = new Helpdesk();
        var reservation = await helpdesk.ReserveAsync();
        var slow = new Attempt(helpdesk, reservation);
        var fast = new Attempt(helpdesk, reservation);
        var admitted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = slow.RunAsync(async () =>
        {
            admitted.SetResult();
            await resume.Task.WaitAsync(Ct);
        });

        Assert.Same(admitted.Task, await Task.WhenAny(admitted.Task, first).WaitAsync(Ct));
        Result<string> answer;
        try
        {
            answer = await fast.RunAsync(afterSend: async () =>
            {
                // La primera copia ya pasó la guarda. Ahora intenta despachar con esa lectura vieja.
                resume.SetResult();
                Assert.Equal(AccessErrors.Wrong, (await first).Error);
                helpdesk.UseAuthorized = stillAuthorized;
            });
        }
        finally
        {
            resume.TrySetResult();
        }

        Assert.True(helpdesk.CanRequestHelp);
        if (stillAuthorized) Assert.Equal("classified", answer.Value);
        else Assert.Equal(AccessErrors.Wrong, answer.Error);
        Assert.Equal(reservation, Assert.Single(helpdesk.Dispatches));
        Assert.Equal([Phase.Send, Phase.Return], fast.Reads);
        helpdesk.UseAuthorized = true;
        // La respuesta ya está disponible y la reserva sigue vigente. No habilita un intento nuevo.
        Assert.Equal(AccessErrors.Wrong, (await new Attempt(helpdesk, reservation).RunAsync()).Error);
        // Incluso reutilizando la fuente que puede entregar, la toma para enviar ya se consumió.
        Assert.Equal(AccessErrors.Wrong, (await fast.RunAsync()).Error);
        Assert.Single(helpdesk.Dispatches);
    }

    [Fact]
    public async Task Losing_the_answer_after_dispatch_never_reopens_the_same_operation_for_retry()
    {
        var helpdesk = new Helpdesk();
        var reservation = await helpdesk.ReserveAsync();
        var first = new Attempt(helpdesk, reservation);
        await Assert.ThrowsAsync<TimeoutException>(() =>
            first.RunAsync(afterSend: () => throw new TimeoutException()));

        Assert.Equal([Phase.Send], first.Reads);
        var retry = new Attempt(helpdesk, reservation);
        Assert.Equal(AccessErrors.Wrong, (await retry.RunAsync()).Error);
        Assert.Equal([Phase.Send], retry.Reads);
        Assert.Equal(reservation, Assert.Single(helpdesk.Dispatches));
    }

    private enum Phase { Send, Return }

    private sealed record Reservation(Guid OperationId, OpenRouterUsageBinding Binding);

    /// <summary>La operación y su vínculo se crean en el servidor ficticio. Una única reserva queda abierta.</summary>
    private sealed class Helpdesk : IOpenRouterUsageSource
    {
        private readonly OpenRouterUsageActor _actor =
            new(Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(), Guid.CreateVersion7(), "web");
        private readonly Guid _connectionId = Guid.CreateVersion7();
        private Reservation? _held;
        private Attempt? _winner;
        public bool CanRequestHelp { get; } = true;
        public bool UseAuthorized { get; set; } = true;
        public List<Reservation> Dispatches { get; } = [];

        public async Task<Reservation> ReserveAsync()
        {
            var binding = (await new OpenRouterUsageGuard(this).ResolveAsync(Classification, Ct)).Value;
            return _held = new(Guid.CreateVersion7(), binding);
        }

        public bool Covered(Reservation reservation, Attempt attempt, Phase phase)
        {
            var winner = Volatile.Read(ref _winner);
            return reservation == _held && (phase == Phase.Send ? winner is null : winner == attempt);
        }

        public bool TryDispatch(Reservation reservation, Attempt attempt)
        {
            // Dos lecturas favorables pueden preceder al envío. Una sola copia toma la reserva del doble.
            if (!CanRequestHelp || !UseAuthorized || _held != reservation
                || Interlocked.CompareExchange(ref _winner, attempt, null) is not null)
                return false;
            Dispatches.Add(reservation);
            return true;
        }

        public Task<OpenRouterUsageScope?> ReadAsync(OpenRouterUsageRequest request, CancellationToken ct) =>
            ReadScopeAsync(_held is null, ct);

        public Task<OpenRouterUsageScope?> ReadScopeAsync(bool covered, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var owner = new OpenRouterUsageAccount(_actor.OrganizationId, OpenRouterOwner.Organization);
            return Task.FromResult<OpenRouterUsageScope?>(new(_actor, Classification, CanRequestHelp && UseAuthorized,
                true, true, new(_connectionId, _actor.OrganizationId, 1, true), new(owner, _actor.UserId, 1, true, covered)));
        }
    }

    /// <summary>Fuente por intento. La fase cambia al recibir respuesta, nunca por el número de lecturas.</summary>
    private sealed class Attempt(Helpdesk helpdesk, Reservation reservation) : IOpenRouterUsageSource
    {
        private Phase _phase = Phase.Send;
        public List<Phase> Reads { get; } = [];

        public Task<OpenRouterUsageScope?> ReadAsync(OpenRouterUsageRequest request, CancellationToken ct)
        {
            Reads.Add(_phase);
            return helpdesk.ReadScopeAsync(helpdesk.Covered(reservation, this, _phase), ct);
        }

        public Task<Result<string>> RunAsync(Func<Task>? beforeSend = null, Func<Task>? afterSend = null) =>
            new OpenRouterUsageGuard(this).ExecuteAsync<string>(reservation.Binding, async (binding, ct) =>
            {
                if (beforeSend is not null) await beforeSend();
                ct.ThrowIfCancellationRequested();
                if (binding != reservation.Binding || !helpdesk.TryDispatch(reservation, this))
                    return AccessErrors.Wrong;
                if (afterSend is not null) await afterSend();
                _phase = Phase.Return;
                return "classified";
            }, Ct);
    }
}
