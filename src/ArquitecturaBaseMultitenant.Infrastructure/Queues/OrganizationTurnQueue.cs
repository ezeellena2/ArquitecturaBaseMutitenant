using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// La marca del turno vigente de cada organización en su cola (ADR 0080 §2): la clave es la cola, el mensaje y la organización
/// (Plataforma, <see cref="Guid.Empty"/>). Encolar marca con un id nuevo por la espera del envío más <see cref="MarkMargin"/>,
/// que cubre la demora de la cola; el turno común la vuelve a tomar al empezar, por su plazo más el mismo margen, y la suelta
/// al terminar. Un turno que vence antes (un archivo nuevo, el rescate) reemplaza al agendado para más tarde, que al llegar
/// termina sin trabajar: la organización no espera un reintento lejano para lo nuevo. Si la transacción en la que se encoló
/// se deshace o falla, la marca se suelta sola (KAN-706): las siguientes encolan enseguida y no esperan a que venza. Una marca
/// que vence sin turno (una copia caída) la retoma el rescate.
/// </summary>
internal sealed class OrganizationTurnQueue(IOrganizationTurnMarks marks, IMessageQueue queue, QueuedMessageCatalog catalog,
    TimeProvider clock, AfterCommitInterceptor? transactions = null)
    : IOrganizationTurnQueue
{
    internal static readonly TimeSpan MarkMargin = TimeSpan.FromMinutes(30);

    public Task<TTurn?> TrySendAsync<TTurn>(Func<Guid, TTurn> create, TimeSpan delay, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage
    {
        ArgumentNullException.ThrowIfNull(create);
        return TrySendAsync((id, _) => create(id), delay, ct);
    }

    public async Task<TTurn?> TrySendAsync<TTurn>(Func<Guid, int, TTurn> create, TimeSpan delay, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        // Prueba los carriles en orden: el primero libre (o agendado para más tarde que este) toma la marca.
        for (var lane = 0; lane < Lanes(typeof(TTurn)); lane++)
        {
            var turnId = Guid.NewGuid();
            var turn = create(turnId, lane);
            if (turn.TurnId != turnId || turn.Lane != lane)
                throw new InvalidOperationException("The organization turn must carry the id and the lane it was created with.");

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
    internal Task<bool> TryHoldAsync(IOrganizationTurnMessage turn, Guid turnId, TimeSpan duration, CancellationToken ct) =>
        // Un carril fuera de los declarados no es vigente: termina sin trabajar.
        turn.Lane < 0 || turn.Lane >= Lanes(turn.GetType())
            ? Task.FromResult(false)
            : marks.TryHoldAsync(Key(turn), turnId, clock.GetUtcNow(), replaceLater: false, duration + MarkMargin, ct);

    internal Task ReleaseAsync(IOrganizationTurnMessage turn, Guid turnId, CancellationToken ct) =>
        marks.ReleaseAsync(Key(turn), turnId, ct);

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
