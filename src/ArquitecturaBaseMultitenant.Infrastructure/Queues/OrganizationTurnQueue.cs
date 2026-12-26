using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// PostgreSQL reserva el turno por cola, contrato, organización y carril (ADR 0080 §2). Un turno más temprano
/// reemplaza al diferido. El plazo de la reserva incluye la espera y <see cref="MarkMargin"/> para la entrega.
/// La reserva y el evento del productor se confirman juntos. Si la transacción se revierte, otro productor puede
/// encolar de inmediato. El consumidor renueva la reserva al comenzar y la libera en el relevo.
/// </summary>
internal sealed class OrganizationTurnQueue(IMessageQueue queue, QueuedMessageCatalog catalog, ApplicationDbContext db)
    : IOrganizationTurnQueue
{
    internal static readonly TimeSpan MarkMargin = TimeSpan.FromMinutes(30);

    public Task<TTurn?> TrySendAsync<TTurn>(Func<Guid, TTurn> create, TimeSpan delay, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage
    {
        ArgumentNullException.ThrowIfNull(create);
        return TrySendAsync((id, _) => create(id), delay, ct);
    }

    public Task<TTurn?> TrySendAsync<TTurn>(Func<Guid, int, TTurn> create, TimeSpan delay, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage => SendAsync(create, null, delay, ct);

    public Task<TTurn?> TrySendOnLaneAsync<TTurn>(Func<Guid, int, TTurn> create, int lane, TimeSpan delay, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lane);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lane, Lanes(typeof(TTurn)));
        return SendAsync(create, lane, delay, ct);
    }

    public async Task ReplaceAsync<TTurn>(Func<Guid, TTurn> create, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage
    {
        ArgumentNullException.ThrowIfNull(create);
        db.RequireTransaction();
        var turnId = Guid.NewGuid();
        var turn = create(turnId);
        await ReserveAsync(turn, turnId, "replace", TimeSpan.Zero, MarkMargin, ct);
        await queue.SendAsync(turn, ct);
    }

    private async Task<TTurn?> SendAsync<TTurn>(Func<Guid, int, TTurn> create, int? currentLane, TimeSpan delay, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        // Un productor prueba los carriles en orden. El relevo ya bloqueó el suyo y nunca debe volver
        // a tomar uno anterior, para evitar un ciclo con un productor que va en sentido creciente.
        var end = currentLane + 1 ?? Lanes(typeof(TTurn));
        for (var lane = currentLane ?? 0; lane < end; lane++)
        {
            var turnId = Guid.NewGuid();
            var turn = create(turnId, lane);
            if (turn.TurnId != turnId || turn.Lane != lane)
                throw new InvalidOperationException("The organization turn must carry the id and the lane it was created with.");

            db.RequireTransaction();
            if (!await ReserveAsync(turn, turnId, "enqueue", delay, delay + MarkMargin, ct)) continue;
            await queue.SendAsync(turn, delay, ct);
            return turn;
        }

        return null;
    }

    public Task ReleaseAsync<TTurn>(TTurn turn, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage
    {
        ArgumentNullException.ThrowIfNull(turn);
        return turn.TurnId is { } turnId ? ReleaseAsync(turn, turnId, ct) : Task.CompletedTask;
    }

    /// <summary>
    /// Toma o renueva la marca para el turno que empieza ahora; <paramref name="turnId"/> es el suyo o, para un turno de la
    /// versión anterior sin id, uno nuevo. False si otro turno de la organización es el vigente, aunque esté agendado.
    /// </summary>
    internal Task<bool> TryHoldAsync(IOrganizationTurnMessage turn, Guid turnId, TimeSpan duration, CancellationToken ct)
    {
        // Un carril fuera de los declarados no es vigente: termina sin trabajar.
        if (turn.Lane < 0 || turn.Lane >= Lanes(turn.GetType())) return Task.FromResult(false);
        return ReserveAsync(turn, turnId, "consume", TimeSpan.Zero, duration + MarkMargin, ct);
    }

    public async Task<bool> TryStartAsync(IOrganizationTurnMessage turn, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(turn);
        db.RequireTransaction();
        var turnId = turn.TurnId ?? Guid.NewGuid();
        return await TryHoldAsync(turn, turnId, TimeSpan.Zero, ct) && await ReleaseAsync(turn, turnId, ct);
    }

    public Task<bool> TryReleaseForHandoffAsync(IOrganizationTurnMessage turn, Guid turnId, CancellationToken ct)
    {
        db.RequireTransaction();
        return ReleaseAsync(turn, turnId, ct);
    }

    internal Task<bool> ReleaseAsync(IOrganizationTurnMessage turn, Guid turnId, CancellationToken ct) =>
        ReserveAsync(turn, turnId, "release", TimeSpan.Zero, TimeSpan.Zero, ct);

    // El bloqueo se mantiene hasta el commit para que el relevo vea los ítems del productor concurrente.
    private async Task<bool> ReserveAsync(IOrganizationTurnMessage turn, Guid turnId, string operation,
        TimeSpan delay, TimeSpan duration, CancellationToken ct)
    {
        var definition = catalog.GetRequired(turn.GetType());
        return await db.Database.SqlQuery<bool?>($"""
            SELECT messaging.hold_turn({definition.Queue}, {definition.Identity}, {turn.TenantId}::uuid,
                {turn.Lane}, {turnId}, {operation}, {delay}, {duration}) AS "Value"
            """).SingleAsync(ct) ?? throw DispatchMessageQueue.RouteUnavailable();
    }

    private int Lanes(Type turnType) => catalog.GetRequired(turnType).Fairness?.LanesPerOrganization ?? 1;
}
