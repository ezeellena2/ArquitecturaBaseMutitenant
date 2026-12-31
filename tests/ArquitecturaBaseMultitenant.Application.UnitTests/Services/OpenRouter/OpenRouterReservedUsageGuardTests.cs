using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Time.Testing;
using static ArquitecturaBaseMultitenant.Application.Models.OpenRouter.OpenRouterUsagePhase;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Una lectura favorable no cubre otra fase, una entrega diferida ni una espera que agotó la reserva.</summary>
public sealed class OpenRouterReservedUsageGuardTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new();
    private readonly Source _source = new();
    private readonly OpenRouterReservedUsageGuard _guard;
    private readonly OpenRouterUsageAttempt _attempt;
    private readonly OpenRouterUsageReservation _held;

    public OpenRouterReservedUsageGuardTests()
    {
        var actor = new OpenRouterUsageActor(Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(),
            Guid.CreateVersion7(), "web");
        var request = new OpenRouterUsageRequest("test.helpdesk.classification", "test-model", OpenRouterOwner.Organization);
        var scope = new OpenRouterUsageScope(actor, request, true, true, true,
            new(Guid.CreateVersion7(), actor.OrganizationId, 1, true),
            new(new(actor.OrganizationId, request.Owner), actor.UserId, 1, true, true));
        _attempt = new(Guid.CreateVersion7(), Guid.CreateVersion7(), OpenRouterUsagePolicy.Resolve(request, scope).Value);
        _held = new(_attempt.OperationId, _attempt.Binding, null, _clock.GetUtcNow().UtcDateTime.AddTicks(1), true, true);
        _source.Current = scope;
        _source.Reservation = _held;
        _guard = new(_source, _clock);
    }

    [Fact]
    public async Task Every_phase_reads_the_exact_attempt_including_a_delayed_delivery()
    {
        var other = _attempt with { AttemptId = Guid.CreateVersion7() };
        Assert.True((await _guard.RevalidateAsync(_attempt, Dispatch, Ct)).IsSuccess);
        Assert.True((await _guard.RevalidateAsync(other, Dispatch, Ct)).IsSuccess);

        _source.Reservation = _held with { ClaimedAttemptId = other.AttemptId };
        Assert.Equal(AccessErrors.Wrong, (await _guard.RevalidateAsync(_attempt, Delivery, Ct)).Error);
        Assert.True((await _guard.RevalidateAsync(other, Delivery, Ct)).IsSuccess);
        _source.Current = _source.Current! with { OperationAllowed = false };
        Assert.Equal(AccessErrors.Wrong, (await _guard.RevalidateAsync(other, Delivery, Ct)).Error);
        Assert.Equal([(_attempt, Dispatch), (other, Dispatch), (_attempt, Delivery), (other, Delivery), (other, Delivery)],
            _source.Reads);
    }

    [Fact]
    public async Task A_second_operation_cannot_reuse_the_previous_read_or_fill_in_missing_evidence()
    {
        Assert.True((await _guard.RevalidateAsync(_attempt, Dispatch, Ct)).IsSuccess);
        var next = _attempt with { OperationId = Guid.CreateVersion7(), AttemptId = Guid.CreateVersion7() };
        Assert.Equal(AccessErrors.Wrong, (await _guard.RevalidateAsync(next, Dispatch, Ct)).Error);
        _source.Reservation = _held with { OperationId = next.OperationId };
        Assert.True((await _guard.RevalidateAsync(next, Dispatch, Ct)).IsSuccess);
        _source.Reservation = null;
        Assert.Equal(AccessErrors.Wrong, (await _guard.RevalidateAsync(next, Dispatch, Ct)).Error);
        _source.Reservation = _held with { OperationId = next.OperationId };
        _source.Current = null;
        Assert.Equal(AccessErrors.Wrong, (await _guard.RevalidateAsync(next, Dispatch, Ct)).Error);
        Assert.Equal([(_attempt, Dispatch), (next, Dispatch), (next, Dispatch), (next, Dispatch), (next, Dispatch)],
            _source.Reads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expiry_during_the_read_blocks_dispatch_and_delivery(bool delivery)
    {
        if (delivery) _source.Reservation = _held with { ClaimedAttemptId = _attempt.AttemptId };
        _source.DuringRead = _ => _clock.Advance(TimeSpan.FromTicks(1));
        var result = await _guard.RevalidateAsync(_attempt, delivery ? Delivery : Dispatch, Ct);
        Assert.Equal(AccessErrors.Wrong, result.Error);
        Assert.Single(_source.Reads);
    }

    [Fact]
    public async Task Cancellation_prevents_reusing_a_late_answer_and_starting_another_read()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _source.Reservation = _held with { ClaimedAttemptId = _attempt.AttemptId };
        _source.DuringRead = token =>
        {
            Assert.Equal(stop.Token, token);
            stop.Cancel();
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _guard.RevalidateAsync(_attempt, Delivery, stop.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _guard.RevalidateAsync(_attempt, Delivery, stop.Token));
        Assert.Single(_source.Reads);
    }

    /// <summary>Simula el lector del servidor incluso cuando devuelve datos tras una cancelación.</summary>
    private sealed class Source : IOpenRouterReservedUsageSource
    {
        public OpenRouterUsageScope? Current { get; set; }
        public OpenRouterUsageReservation? Reservation { get; set; }
        public Action<CancellationToken>? DuringRead { get; set; }
        public List<(OpenRouterUsageAttempt, OpenRouterUsagePhase)> Reads { get; } = [];

        public Task<(OpenRouterUsageScope? Current, OpenRouterUsageReservation? Reservation)> ReadAsync(
            OpenRouterUsageAttempt attempt, OpenRouterUsagePhase phase, CancellationToken ct)
        {
            Reads.Add((attempt, phase));
            DuringRead?.Invoke(ct);
            return Task.FromResult((Current, Reservation));
        }
    }
}
