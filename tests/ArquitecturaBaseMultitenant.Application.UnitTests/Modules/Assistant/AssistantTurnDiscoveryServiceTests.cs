using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// KAN-120: el descubrimiento corre en cada vuelta del worker (cada 100 ms). Sin turnos listos no abre una transacción; con
/// turnos, los reserva en una sola, y la reserva los retiene con un lease corto que el claim de la misma copia extiende al
/// entero: si la copia falla antes del claim, otra vuelta los retoma enseguida.
/// </summary>
public sealed class AssistantTurnDiscoveryServiceTests
{
    private static readonly DateTime NowUtc = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_ready_turn_the_reserve_opens_no_transaction()
    {
        var turns = new ReadyTurns([]);
        var unitOfWork = new FakeUnitOfWork();

        var reserved = await Service(turns, unitOfWork, new AssistantOptions()).ReserveAsync(Guid.CreateVersion7(), Ct);

        Assert.True(reserved.IsSuccess);
        Assert.Null(reserved.Value);
        Assert.Equal(0, unitOfWork.Transactions);
        Assert.Empty(turns.Reservations);
    }

    [Fact]
    public async Task With_ready_turn_the_reserve_claims_it_in_one_transaction()
    {
        var ready = Discovery();
        var turns = new ReadyTurns([ready]);
        var unitOfWork = new FakeUnitOfWork();

        var reserved = await Service(turns, unitOfWork, new AssistantOptions()).ReserveAsync(ready.TurnId, Ct);

        Assert.True(reserved.IsSuccess);
        Assert.Equal(ready.TurnId, reserved.Value!.TurnId);
        Assert.NotNull(reserved.Value.LeaseId);
        Assert.Equal((1, 1), (unitOfWork.Transactions, unitOfWork.Commits));
        Assert.Single(turns.Reservations);
    }

    [Fact]
    public async Task The_reservation_holds_a_turn_for_a_short_lease_that_the_claim_of_the_same_copy_extends()
    {
        var options = new AssistantOptions();
        var ready = Discovery();
        var turns = new ReadyTurns([ready]);

        await Service(turns, new FakeUnitOfWork(), options).ReserveAsync(ready.TurnId, Ct);

        var reservation = Assert.Single(turns.Reservations);
        Assert.True(reservation < options.LeaseDuration, $"The reservation lease ({reservation}) must be shorter than the claimed one.");
        Assert.True(reservation <= TimeSpan.FromSeconds(10), $"The reservation lease ({reservation}) must expire within seconds.");

        var work = AssistantTurnWork.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), Access.Platform, null, null, "es-AR",
            "America/Argentina/Buenos_Aires", null, Guid.CreateVersion7(), "fixture-model", "Low", AssistantKeyFunding.PlatformKey,
            NowUtc.AddMinutes(-1), NowUtc.AddMinutes(3));
        var lease = Guid.CreateVersion7();
        Assert.True(work.Claim(lease, NowUtc, reservation));
        Assert.False(work.Claim(Guid.CreateVersion7(), NowUtc.AddSeconds(1), options.LeaseDuration));
        Assert.True(work.Claim(lease, NowUtc.AddSeconds(1), options.LeaseDuration));
        Assert.Equal(NowUtc.AddSeconds(1).Add(options.LeaseDuration), work.LeaseExpiresAtUtc);
    }

    [Fact]
    public async Task A_guard_that_wakes_with_the_lease_alive_rearms_itself_for_the_lease_expiry()
    {
        // KAN-709: una sola guardia viva por turno. El latido ya no agenda otra; la que despierta antes del vencimiento se
        // vuelve a agendar para el vencimiento más el margen, en su propia transacción.
        var turnId = Guid.CreateVersion7();
        var turns = new ReadyTurns([]) { LiveLeaseExpiry = NowUtc.AddSeconds(30) };
        var unitOfWork = new FakeUnitOfWork();
        var scheduled = new List<(object Message, TimeSpan Delay)>();

        var reserved = await Service(turns, unitOfWork, new AssistantOptions(), scheduled).ReserveAsync(turnId, Ct);

        Assert.True(reserved.IsSuccess);
        Assert.Null(reserved.Value);
        Assert.Equal((1, 1), (unitOfWork.Transactions, unitOfWork.Commits));
        var guard = Assert.Single(scheduled);
        Assert.Equal(new ExecuteAssistantTurn(turnId), guard.Message);
        Assert.Equal(TimeSpan.FromSeconds(30) + AssistantTurnDiscoveryService.GuardMargin, guard.Delay);
        Assert.Empty(turns.Reservations);
    }

    [Fact]
    public async Task A_guard_for_a_finished_turn_schedules_nothing()
    {
        var unitOfWork = new FakeUnitOfWork();
        var scheduled = new List<(object Message, TimeSpan Delay)>();

        await Service(new ReadyTurns([]), unitOfWork, new AssistantOptions(), scheduled).ReserveAsync(Guid.CreateVersion7(), Ct);

        Assert.Empty(scheduled);
        Assert.Equal(0, unitOfWork.Transactions);
    }

    [Fact]
    public async Task A_guard_that_loses_the_reservation_to_a_lock_retries_shortly()
    {
        // KAN-709: listo pero bloqueado por otro (SKIP LOCKED devuelve nada): la guardia no se consume sin sucesora.
        var ready = Discovery();
        var turns = new ReadyTurns([ready]) { Locked = true };
        var unitOfWork = new FakeUnitOfWork();
        var scheduled = new List<(object Message, TimeSpan Delay)>();

        var reserved = await Service(turns, unitOfWork, new AssistantOptions(), scheduled).ReserveAsync(ready.TurnId, Ct);

        Assert.True(reserved.IsSuccess);
        Assert.Null(reserved.Value);
        Assert.Equal((1, 1), (unitOfWork.Transactions, unitOfWork.Commits));
        var guard = Assert.Single(scheduled);
        Assert.Equal(new ExecuteAssistantTurn(ready.TurnId), guard.Message);
        Assert.Equal(AssistantTurnDiscoveryService.ContendedGuardRetry, guard.Delay);
        Assert.True(guard.Delay < new AssistantOptions().LeaseDuration);
    }

    [Fact]
    public async Task A_guard_that_loses_the_reservation_to_a_renewal_rearms_itself_for_the_new_expiry()
    {
        // KAN-709: entre la lectura y la reserva un latido renovó el lease; la guardia pasa al nuevo vencimiento.
        var ready = Discovery();
        var turns = new ReadyTurns([ready]) { Locked = true, RenewedWhileLocked = NowUtc.AddSeconds(30) };
        var unitOfWork = new FakeUnitOfWork();
        var scheduled = new List<(object Message, TimeSpan Delay)>();

        var reserved = await Service(turns, unitOfWork, new AssistantOptions(), scheduled).ReserveAsync(ready.TurnId, Ct);

        Assert.True(reserved.IsSuccess);
        Assert.Null(reserved.Value);
        Assert.Equal((1, 1), (unitOfWork.Transactions, unitOfWork.Commits));
        var guard = Assert.Single(scheduled);
        Assert.Equal(TimeSpan.FromSeconds(30) + AssistantTurnDiscoveryService.GuardMargin, guard.Delay);
    }

    private static AssistantTurnDiscoveryService Service(ReadyTurns turns, FakeUnitOfWork unitOfWork, AssistantOptions options,
        List<(object Message, TimeSpan Delay)>? scheduled = null)
    {
        var queue = InterfaceStub.Of<IMessageQueue>(new()
        {
            ["SendAsync"] = args =>
            {
                scheduled?.Add((args[0]!, (TimeSpan)args[1]!));
                return Task.CompletedTask;
            },
        });
        var signals = new AssistantTurnSignalIssuer(queue, Options.Create(options), new FakeLiveNoticeOutbox());
        return new(turns, signals, Options.Create(options), unitOfWork, new FakeTimeProvider(new DateTimeOffset(NowUtc)),
            new FakeLogger<AssistantTurnDiscoveryService>());
    }

    private static AssistantTurnDiscovery Discovery() =>
        new(Guid.CreateVersion7(), new ExecutionActor(Guid.CreateVersion7(), Access.Platform, null, "es-AR", "America/Argentina/Buenos_Aires"), true);

    /// <summary>Lo listo sin lock y la reserva por id, que anota el lease con que retiene cada turno.</summary>
    private sealed class ReadyTurns(IReadOnlyList<AssistantTurnDiscovery> ready) : IAssistantTurnRepository
    {
        public List<TimeSpan> Reservations { get; } = [];

        public DateTime? LiveLeaseExpiry { get; init; }

        public Task<IReadOnlyList<Guid>> ListRescuableIdsAsync(DateTime nowUtc, DateTime createdBeforeUtc, int take, CancellationToken ct) =>
            throw new NotSupportedException();
        /// <summary>Otro tiene la fila bloqueada: la reserva con <c>SKIP LOCKED</c> no devuelve nada.</summary>
        public bool Locked { get; init; }

        /// <summary>El que la bloqueaba era un latido que renovó el lease hasta este vencimiento.</summary>
        public DateTime? RenewedWhileLocked { get; init; }

        private bool renewed;

        public Task<bool> IsReadyAsync(Guid turnId, DateTime nowUtc, CancellationToken ct) =>
            Task.FromResult(!renewed && ready.Any(item => item.TurnId == turnId));
        public Task<DateTime?> FindLiveLeaseExpiryAsync(Guid turnId, DateTime nowUtc, CancellationToken ct) =>
            Task.FromResult(renewed ? RenewedWhileLocked : LiveLeaseExpiry);
        public Task<AssistantTurnDiscovery?> ReserveAsync(Guid turnId, DateTime nowUtc, TimeSpan leaseDuration, CancellationToken ct)
        {
            renewed = Locked && RenewedWhileLocked is not null;
            if (Locked || ready.FirstOrDefault(item => item.TurnId == turnId) is not { } match) return Task.FromResult<AssistantTurnDiscovery?>(null);
            Reservations.Add(leaseDuration);
            return Task.FromResult<AssistantTurnDiscovery?>(match with { LeaseId = Guid.CreateVersion7() });
        }
        public Task<AssistantTurnWork?> GetWorkAsync(Guid turnId, bool forUpdate, CancellationToken ct) => throw new NotSupportedException();
        public Task<IAssistantTurn?> GetAsync(Guid owner, Access access, Guid turnId, bool forUpdate, CancellationToken ct) => throw new NotSupportedException();
        public Task<Guid?> FindActiveAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IAssistantConversation?> GetConversationAsync(Guid owner, Access access, Guid id, uint? version, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<AssistantHistoryMessageRow>> ListHistoryPrivacyAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<AssistantMessageResponse>> ListMessagesAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct, IReadOnlyList<Guid>? messageIds = null, System.Globalization.CultureInfo? culture = null) => throw new NotSupportedException();
        public Task<bool> ValidateAttachmentsAsync(Guid owner, Access access, Guid conversationId, IReadOnlyList<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task BindAttachmentsAsync(Guid owner, Access access, Guid conversationId, Guid messageId, IReadOnlyList<Guid> ids, CancellationToken ct) => throw new NotSupportedException();
        public IAssistantTurn Add(Guid conversationId, Access access, DateTime nowUtc) => throw new NotSupportedException();
        public Guid AddMessage(Guid conversationId, Access access, string role, string status, string? text, DateTime nowUtc, IReadOnlyCollection<Guid>? subjects = null, IReadOnlyCollection<AssistantSubjectLabel>? subjectLabels = null) => throw new NotSupportedException();
        public void Add(AssistantTurnWork work) => throw new NotSupportedException();
        public void Touch(IAssistantConversation conversation, DateTime nowUtc) => throw new NotSupportedException();
        public void TouchActivity(IAssistantConversation conversation, DateTime nowUtc) => throw new NotSupportedException();
        public Task CheckpointMessageAsync(Guid owner, Access access, IAssistantTurn turn, string? text, string? status, CancellationToken ct) => throw new NotSupportedException();
        public Task FinishMessageStatusAsync(Guid owner, Access access, IAssistantTurn turn, string status, CancellationToken ct) => throw new NotSupportedException();
        public Task AddSubjectsAsync(Guid owner, Access access, Guid bindingId, IReadOnlyList<Guid> subjects, IReadOnlyList<AssistantSubjectLabel> subjectLabels, CancellationToken ct) => throw new NotSupportedException();
        public Task SetSnapshotAsync(Guid owner, Access access, Guid bindingId, string? snapshot, CancellationToken ct) => throw new NotSupportedException();
        public Task CancelConversationAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => throw new NotSupportedException();
    }
}
