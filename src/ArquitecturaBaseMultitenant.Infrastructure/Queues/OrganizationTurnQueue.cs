using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// La marca del turno vigente de cada organización en su cola (ADR 0080 §2): la clave es la cola, el mensaje y la organización
/// (Plataforma, <see cref="Guid.Empty"/>). Encolar marca con un id nuevo por la espera del envío más <see cref="MarkMargin"/>,
/// que cubre la demora de la cola; el turno común la vuelve a tomar al empezar, por su plazo más el mismo margen, y la suelta
/// al terminar. Un turno que vence antes (un archivo nuevo, el rescate) reemplaza al agendado para más tarde, que al llegar
/// termina sin trabajar: la organización no espera un reintento lejano para lo nuevo. Si la transacción en la que se encoló
/// se deshace o falla, la marca se suelta sola (KAN-706): las siguientes encolan enseguida y no esperan a que venza. Una marca
/// que vence sin turno (una copia caída) la retoma el rescate. Desde el primer corte de la familia la marca y el
/// sobre se confirman juntos en PostgreSQL, incluso al volver a Wolverine mientras se drena RabbitMQ.
/// </summary>
internal sealed class OrganizationTurnQueue(IOrganizationTurnMarks marks, IMessageQueue queue, QueuedMessageCatalog catalog,
    TimeProvider clock, AfterCommitInterceptor? transactions = null, ApplicationDbContext? db = null)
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

            db?.RequireTransaction();
            if (await ReserveAsync(turn, turnId, "enqueue", delay, delay + MarkMargin, ct) is { } held)
            {
                if (!held) continue;
                await queue.SendAsync(turn, delay, ct);
                return turn;
            }

            var key = Key(turn);
            if (!await marks.TryHoldAsync(key, turnId, clock.GetUtcNow() + delay, replaceLater: true, delay + MarkMargin, ct)) continue;
            try
            {
                await queue.SendAsync(turn, delay, ct);
            }
            catch
            {
                await marks.ReleaseAsync(key, turnId, CancellationToken.None);
                throw;
            }

            transactions?.AddIfRolledBack(_ => marks.ReleaseAsync(key, turnId, CancellationToken.None));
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
    internal async Task<(bool Held, bool Durable)> TryHoldAsync(IOrganizationTurnMessage turn, Guid turnId, TimeSpan duration, CancellationToken ct)
    {
        // Un carril fuera de los declarados no es vigente: termina sin trabajar.
        if (turn.Lane < 0 || turn.Lane >= Lanes(turn.GetType())) return (false, false);
        if (await ReserveAsync(turn, turnId, "consume", TimeSpan.Zero, duration + MarkMargin, ct) is { } held)
            return (held, true);
        return (await marks.TryHoldAsync(Key(turn), turnId, clock.GetUtcNow(), replaceLater: false, duration + MarkMargin, ct), false);
    }

    public Task<bool> TryReleaseForHandoffAsync(IOrganizationTurnMessage turn, Guid turnId, CancellationToken ct)
    {
        db?.RequireTransaction();
        return ReleaseAsync(turn, turnId, ct);
    }

    internal async Task<bool> ReleaseAsync(IOrganizationTurnMessage turn, Guid turnId, CancellationToken ct)
    {
        if (await ReserveAsync(turn, turnId, "release", TimeSpan.Zero, TimeSpan.Zero, ct) is { } released)
            return released;

        await marks.ReleaseAsync(Key(turn), turnId, ct);
        return true;
    }

    // Solo NULL permite usar Redis. Ante un error SQL se aborta. Un productor concurrente espera a que el
    // anterior confirme o revierta. Si pierde la marca, la fila sigue bloqueada hasta confirmar sus propios
    // ítems y el consumidor no puede soltarla y mirar el próximo vencimiento antes de ese commit.
    private async Task<bool?> ReserveAsync(IOrganizationTurnMessage turn, Guid turnId, string operation,
        TimeSpan delay, TimeSpan duration, CancellationToken ct)
    {
        if (db is null) return null;
        var definition = catalog.GetRequired(turn.GetType());
        return await db.Database.SqlQuery<bool?>($"""
            SELECT messaging.hold_turn({definition.Queue}, {definition.Identity}, {turn.TenantId}::uuid,
                {turn.Lane}, {turnId}, {operation}, {delay}, {duration}) AS "Value"
            """).SingleAsync(ct);
    }

    // La marca es de cada mensaje de turno en su cola (las descargas y los avisos en whatsapp no se tapan uno al otro) y de
    // cada carril; el carril 0 conserva la clave de un solo carril.
    private string Key(IOrganizationTurnMessage turn)
    {
        var definition = catalog.GetRequired(turn.GetType());
        var key = definition.Queue + ":" + definition.Identity + ":" + (turn.TenantId ?? Guid.Empty).ToString("N");
        return turn.Lane == 0 ? key : key + ":" + VersionWireFormatter.Format(turn.Lane);
    }

    private int Lanes(Type turnType) => catalog.GetRequired(turnType).Fairness?.LanesPerOrganization ?? 1;
}
