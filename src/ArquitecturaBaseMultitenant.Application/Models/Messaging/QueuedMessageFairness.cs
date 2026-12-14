namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Cómo reparte una cola un mensaje entre organizaciones (ADR 0080 §1).</summary>
public enum QueuedMessageFairnessKind
{
    /// <summary>Llega acotado por organización; el motivo queda escrito en <see cref="QueuedMessageFairness.Reason"/>.</summary>
    Bounded,

    /// <summary>
    /// Una organización puede generarlo en ráfaga: lo pendiente vive en la tabla del módulo y en la cola va solo el turno de la
    /// organización, que trabaja un tramo y vuelve al final.
    /// </summary>
    PerOrganizationTurn,

    /// <summary>
    /// Todavía un sobre por ítem aunque una organización puede mandarlo en ráfaga: una deuda escrita con su motivo, que solo
    /// baja (<c>QueuedMessageFairnessArchitectureTests</c> fija la lista). Pasa a
    /// <see cref="PerOrganizationTurn"/> en su ticket.
    /// </summary>
    PerItemUntilTurn,
}

/// <summary>
/// El reparto declarado de un mensaje (ADR 0080). Un <see cref="QueuedMessageFairnessKind.Bounded"/> dice por qué ya llega
/// acotado, y un <see cref="QueuedMessageFairnessKind.PerItemUntilTurn"/>, por qué todavía no es turno (los dos en
/// <see cref="Reason"/>); un <see cref="QueuedMessageFairnessKind.PerOrganizationTurn"/> declara el tramo (cantidad y tiempo), las esperas de
/// los reintentos de cada ítem, que viven en su fila (0080 §3), y las entidades de esas filas, las únicas con
/// <c>Attempts</c> y <c>NextAttemptAtUtc</c>.
/// </summary>
public sealed record QueuedMessageFairness
{
    private QueuedMessageFairness(
        QueuedMessageFairnessKind kind,
        string? reason,
        int maxItemsPerTurn,
        TimeSpan maxTurnDuration,
        IReadOnlyList<TimeSpan> itemRetryDelays,
        IReadOnlyList<Type> itemTypes)
    {
        Kind = kind;
        Reason = reason;
        MaxItemsPerTurn = maxItemsPerTurn;
        MaxTurnDuration = maxTurnDuration;
        ItemRetryDelays = itemRetryDelays;
        ItemTypes = itemTypes;
    }

    public QueuedMessageFairnessKind Kind { get; }

    public string? Reason { get; }

    public int MaxItemsPerTurn { get; }

    public TimeSpan MaxTurnDuration { get; }

    public IReadOnlyList<TimeSpan> ItemRetryDelays { get; }

    public IReadOnlyList<Type> ItemTypes { get; }

    /// <summary>
    /// Cuántos turnos de una misma organización corren a la vez (ADR 0080, enmienda de KAN-706): 1 en lo que puede esperar
    /// (descargas, avisos, audios); más en lo que una persona espera, como el bot, sin pasar del paralelismo de la copia. Cada
    /// carril tiene su marca y su lugar; los ítems se reparten entre carriles con el reclamo <c>FOR UPDATE SKIP LOCKED</c>.
    /// </summary>
    public int LanesPerOrganization { get; private init; } = 1;

    /// <summary>El mismo turno con <paramref name="lanes"/> carriles por organización.</summary>
    public QueuedMessageFairness WithLanesPerOrganization(int lanes)
    {
        if (Kind != QueuedMessageFairnessKind.PerOrganizationTurn)
            throw new InvalidOperationException("Only a per-organization turn has lanes.");
        ArgumentOutOfRangeException.ThrowIfLessThan(lanes, 1);
        return this with { LanesPerOrganization = lanes };
    }

    public static QueuedMessageFairness Bounded(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new(QueuedMessageFairnessKind.Bounded, reason.Trim(), 0, TimeSpan.Zero, [], []);
    }

    /// <summary>La deuda de un mensaje que todavía va por ítem; <paramref name="reason"/> dice por qué y dónde se resuelve.</summary>
    public static QueuedMessageFairness PerItemUntilTurn(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new(QueuedMessageFairnessKind.PerItemUntilTurn, reason.Trim(), 0, TimeSpan.Zero, [], []);
    }

    public static QueuedMessageFairness PerOrganizationTurn(
        int maxItemsPerTurn,
        TimeSpan maxTurnDuration,
        IReadOnlyList<TimeSpan> itemRetryDelays,
        params Type[] itemTypes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxItemsPerTurn, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxTurnDuration, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(itemRetryDelays);
        ArgumentNullException.ThrowIfNull(itemTypes);
        if (itemTypes.Length == 0) throw new ArgumentException("A per-organization turn declares the entities of its pending items.", nameof(itemTypes));
        foreach (var delay in itemRetryDelays) ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(delay, TimeSpan.Zero, nameof(itemRetryDelays));

        return new(QueuedMessageFairnessKind.PerOrganizationTurn, null, maxItemsPerTurn, maxTurnDuration,
            Array.AsReadOnly(itemRetryDelays.ToArray()), Array.AsReadOnly(itemTypes.ToArray()));
    }

    /// <summary>
    /// La próxima vez de un ítem que falló por <paramref name="attempts"/>-ésima vez, o null si se agotaron sus esperas y queda
    /// en su estado final.
    /// </summary>
    public DateTime? NextAttemptAtUtc(int attempts, DateTime nowUtc)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);
        return attempts <= ItemRetryDelays.Count ? nowUtc + ItemRetryDelays[attempts - 1] : null;
    }
}
