using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Tras perder una reserva o vencer el plazo. Solo se repite trabajo idempotente.</summary>
public enum QueuedMessageInterruption { Review, Retry, RetryThenClose }

/// <summary>
/// Declaración de un mensaje durable encolado por <see cref="IMessageQueue"/>: su tipo CLR, su identidad estable
/// <c>&lt;área&gt;.&lt;qué&gt;</c> (ADR 0060 y 0076 §4), las esperas de sus reintentos, si requiere el anillo de claves,
/// si puede encolarse hacia una organización desde una ingesta de sistema sin usuario ni alcance activo (ADR 0076 §3),
/// si corre siempre en alcance de Plataforma (<see cref="RunsAsPlatform"/>, con <c>TenantId</c> nulo) y en qué cola
/// de RabbitMQ se publica y escucha (<see cref="Queue"/>, por defecto <c>work</c>) y cuánto puede correr su
/// consumidor antes de que la cola le cancele el token (<see cref="ExecutionTimeout"/>; sin valor, 60 s). Un
/// consumidor que gobierna su propio plazo (un turno del Asistente, una publicación con su lease) declara uno más largo, para que
/// el corte de la cola no se adelante al suyo. <see cref="Fairness"/> declara cómo se reparte entre organizaciones (ADR 0080);
/// todo mensaje de producción lo declara (<c>QueuedMessageFairnessArchitectureTests</c>).
/// </summary>
public sealed partial record QueuedMessageDefinition(
    Type MessageType,
    string Identity,
    IReadOnlyList<TimeSpan> RetryDelays,
    bool RequiresKeyRing,
    bool AllowsSystemRouting = false,
    bool RunsAsPlatform = false,
    string Queue = QueuedMessageDefinition.DefaultQueue,
    TimeSpan? ExecutionTimeout = null,
    QueuedMessageFairness? Fairness = null)
{
    private readonly QueuedMessageResolution? _resolvedBy;

    /// <summary>Clave de la función instalada que se demora cuando no termina este mensaje.</summary>
    public string Function { get; init; } = string.Empty;

    /// <summary>Una regla específica prevalece sobre la forma de ejecución, incluso para una señal de drenaje.</summary>
    public QueuedMessageResolution ResolvedBy
    {
        get => _resolvedBy ?? (IsDrainSignal || Fairness?.Kind == QueuedMessageFairnessKind.PerOrganizationTurn
            ? QueuedMessageResolution.LaterByOrganization
            : QueuedMessageResolution.Itself);
        init => _resolvedBy = value;
    }

    public const string DefaultQueue = "work";

    /// <summary>El plazo predeterminado para un consumidor que no declara <see cref="ExecutionTimeout"/>.</summary>
    public static readonly TimeSpan DefaultExecutionTimeout = TimeSpan.FromSeconds(60);

    /// <summary>El plazo efectivo del consumidor: el declarado o el predeterminado.</summary>
    public TimeSpan EffectiveExecutionTimeout => ExecutionTimeout ?? DefaultExecutionTimeout;

    /// <summary>Resuelve la clase del tenant antes de consumir un trabajo que la necesita para acceder a datos privados.</summary>
    public bool ResolvesTenantKind { get; init; }

    /// <summary>
    /// Un <c>Result</c> fallido del consumidor cuenta como intento fallido y se reintenta con <see cref="RetryDelays"/>, en vez de
    /// dar el mensaje por hecho. Solo para lo que se puede repetir sin duplicar y falla por algo pasajero.
    /// </summary>
    public bool RetriesFailures { get; init; }

    /// <summary>
    /// El pedido es de Plataforma y de nadie más, así que un operador puede ver su caso sin elegir una organización. Los demás que viajan sin
    /// organización tienen dueño y nunca aparecen ahí.
    /// </summary>
    public bool OwnedByPlatform { get; init; }

    /// <summary>Solo para avisos cuyo consumidor vuelve a reclamar cada efecto de negocio en su propia tabla.</summary>
    public bool IsDrainSignal { get; init; }

    /// <summary>RetryThenClose permite retomar por ID y exige cerrar el trabajo si se agotan los intentos.</summary>
    public QueuedMessageInterruption OnInterruption { get; init; }

    /// <summary>El plazo más largo que admite <see cref="ExecutionTimeout"/>: un día, muy por debajo del tope de los timers.</summary>
    public static readonly TimeSpan MaxExecutionTimeout = TimeSpan.FromDays(1);

    /// <summary>Longitud máxima de los identificadores de cola del contrato existente.</summary>
    public const int MaxQueueNameLength = 37;

    public static QueuedMessageDefinition For<TMessage>(
        string identity,
        IReadOnlyList<TimeSpan> retryDelays,
        bool requiresKeyRing = false,
        bool allowsSystemRouting = false,
        bool runsAsPlatform = false,
        string queue = DefaultQueue,
        TimeSpan? executionTimeout = null,
        QueuedMessageFairness? fairness = null)
        where TMessage : class, IQueuedMessage
    {
        if (!IsValidIdentity(identity))
        {
            throw new ArgumentException(
                "Message identity must follow '<area>.<name>' in lowercase ASCII with hyphens.",
                nameof(identity));
        }

        if (!IsValidQueueName(queue))
        {
            throw new ArgumentException(
                $"Queue name must follow lowercase ASCII with hyphens and at most {MaxQueueNameLength} characters.",
                nameof(queue));
        }

        if (executionTimeout is { } timeout)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.FromSeconds(1), nameof(executionTimeout));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(timeout, MaxExecutionTimeout, nameof(executionTimeout));
        }

        if (fairness is { Kind: QueuedMessageFairnessKind.PerOrganizationTurn } turn
            && turn.MaxTurnDuration >= (executionTimeout ?? DefaultExecutionTimeout) / 2)
        {
            // El tramo deja lugar para el último ítem que empezó a tiempo, sin que la cola corte el turno (0080 §5).
            throw new ArgumentException(
                "A per-organization turn must last at most half of its execution timeout.",
                nameof(fairness));
        }

        ArgumentNullException.ThrowIfNull(retryDelays);
        var copy = new TimeSpan[retryDelays.Count];
        for (var index = 0; index < retryDelays.Count; index++)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(retryDelays[index], TimeSpan.Zero, nameof(retryDelays));
            copy[index] = retryDelays[index];
        }

        return new QueuedMessageDefinition(
            typeof(TMessage),
            identity,
            Array.AsReadOnly(copy),
            requiresKeyRing,
            allowsSystemRouting,
            runsAsPlatform,
            queue,
            executionTimeout,
            fairness);
    }

    /// <summary>
    /// Arma una secuencia de esperas que empieza en <paramref name="first"/>, duplica cada paso hasta
    /// <paramref name="max"/> y suma pasos hasta alcanzar o superar <paramref name="total"/> (ADR 0075 §8 y 0076 §4).
    /// </summary>
    public static IReadOnlyList<TimeSpan> DoublingDelays(TimeSpan first, TimeSpan max, TimeSpan total)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(first, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(max, first);
        ArgumentOutOfRangeException.ThrowIfLessThan(total, first);

        var delays = new List<TimeSpan>();
        var current = first;
        var elapsed = TimeSpan.Zero;
        while (elapsed < total)
        {
            var step = current <= max ? current : max;
            delays.Add(step);
            elapsed += step;
            current = step < max && step <= TimeSpan.MaxValue / 2 && step * 2 <= max
                ? step * 2
                : max;
        }

        return delays.AsReadOnly();
    }

    public static bool IsValidIdentity(string? identity) =>
        !string.IsNullOrEmpty(identity) && IdentityPattern().IsMatch(identity);

    public static bool IsValidQueueName(string? queue) =>
        !string.IsNullOrEmpty(queue) && queue.Length <= MaxQueueNameLength && QueueNamePattern().IsMatch(queue);

    [GeneratedRegex(@"^[a-z][a-z0-9]*(?:-[a-z0-9]+)*\.[a-z][a-z0-9]*(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentityPattern();

    [GeneratedRegex(@"^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex QueueNamePattern();
}
