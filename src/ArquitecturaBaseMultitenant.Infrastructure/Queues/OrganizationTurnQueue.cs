using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// La marca del turno vigente de cada organización en su cola (ADR 0080 §2): la clave es la cola del mensaje y la organización
/// (Plataforma, <see cref="Guid.Empty"/>). Encolar marca con un id nuevo por la espera del envío más <see cref="MarkMargin"/>,
/// que cubre la demora de la cola; el turno común la vuelve a tomar al empezar, por su plazo más el mismo margen, y la suelta
/// al terminar. Un turno que vence antes (un archivo nuevo, el rescate) reemplaza al agendado para más tarde, que al llegar
/// termina sin trabajar: la organización no espera un reintento lejano para lo nuevo. Una marca que vence sin turno (un
/// rollback después de marcar, una copia caída) la retoma el rescate.
/// </summary>
internal sealed class OrganizationTurnQueue(IOrganizationTurnMarks marks, IMessageQueue queue, QueuedMessageCatalog catalog,
    TimeProvider clock)
    : IOrganizationTurnQueue
{
    internal static readonly TimeSpan MarkMargin = TimeSpan.FromMinutes(30);

    public async Task<TTurn?> TrySendAsync<TTurn>(Func<Guid, TTurn> create, TimeSpan delay, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        var turnId = Guid.NewGuid();
        var turn = create(turnId);
        if (turn.TurnId != turnId) throw new InvalidOperationException("The organization turn must carry the id it was created with.");

        var key = Key(turn);
        if (!await marks.TryHoldAsync(key, turnId, clock.GetUtcNow() + delay, replaceLater: true, delay + MarkMargin, ct)) return null;
        try
        {
            await queue.SendAsync(turn, delay, ct);
        }
        catch
        {
            await marks.ReleaseAsync(key, turnId, CancellationToken.None);
            throw;
        }

        return turn;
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
    internal Task<bool> TryHoldAsync(IOrganizationTurnMessage turn, Guid turnId, TimeSpan duration, CancellationToken ct) =>
        marks.TryHoldAsync(Key(turn), turnId, clock.GetUtcNow(), replaceLater: false, duration + MarkMargin, ct);

    internal Task ReleaseAsync(IOrganizationTurnMessage turn, Guid turnId, CancellationToken ct) =>
        marks.ReleaseAsync(Key(turn), turnId, ct);

    private string Key(IOrganizationTurnMessage turn) =>
        catalog.GetRequired(turn.GetType()).Queue + ":" + (turn.TenantId ?? Guid.Empty).ToString("N");
}
