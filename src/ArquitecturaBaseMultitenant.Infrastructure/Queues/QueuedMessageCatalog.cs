using System.Collections.Concurrent;
using System.Collections.Frozen;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using JasperFx;
using JasperFx.CodeGeneration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Wolverine;
using Wolverine.Configuration;
using Wolverine.ErrorHandling;
using Wolverine.Postgresql;
using Wolverine.Postgresql.Transport;
using Wolverine.Runtime.Handlers;
using Wolverine.Util;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Catálogo validado de todos los <see cref="QueuedMessageDefinition"/> aportados por <see cref="IQueuedMessageContributor"/>
/// en el contenedor (ADR 0076 §4). Falla al arrancar si hay identidades o tipos repetidos, o si un mensaje apunta a una
/// cola dedicada que ningún módulo declaró con <see cref="QueuesRegistration.AddQueuedMessageListener"/>.
/// </summary>
public sealed class QueuedMessageCatalog
{
    private readonly FrozenDictionary<Type, QueuedMessageDefinition> _byType;

    public QueuedMessageCatalog(IEnumerable<IQueuedMessageContributor> contributors)
        : this(contributors, listeners: null, enforceDeclaredListeners: false)
    {
    }

    [ActivatorUtilitiesConstructor]
    public QueuedMessageCatalog(
        IEnumerable<IQueuedMessageContributor> contributors,
        IEnumerable<QueuedMessageListenerRegistration> listeners)
        : this(contributors, listeners, enforceDeclaredListeners: true)
    {
    }

    private QueuedMessageCatalog(
        IEnumerable<IQueuedMessageContributor> contributors,
        IEnumerable<QueuedMessageListenerRegistration>? listeners,
        bool enforceDeclaredListeners)
    {
        ArgumentNullException.ThrowIfNull(contributors);

        var declaredQueues = new HashSet<string>(StringComparer.Ordinal) { QueuesRegistration.WorkQueueName };
        var registeredListeners = new List<QueuedMessageListenerRegistration>();
        if (listeners is not null)
        {
            foreach (var listener in listeners)
            {
                ArgumentNullException.ThrowIfNull(listener);

                if (!QueuedMessageDefinition.IsValidQueueName(listener.QueueName)
                    || string.Equals(listener.QueueName, QueuesRegistration.WorkQueueName, StringComparison.Ordinal)
                    || listener.MaxParallelMessages < 1)
                {
                    throw new InvalidOperationException(
                        $"Invalid dedicated queue listener registration '{listener.QueueName}' (maxParallelMessages={listener.MaxParallelMessages}).");
                }

                if (!declaredQueues.Add(listener.QueueName))
                {
                    throw new InvalidOperationException(
                        $"Duplicate dedicated queue listener registration '{listener.QueueName}'.");
                }

                registeredListeners.Add(listener);
            }
        }

        var definitions = new List<QueuedMessageDefinition>();
        var byIdentity = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var byType = new Dictionary<Type, QueuedMessageDefinition>();

        foreach (var contributor in contributors)
        {
            if (contributor is null)
            {
                continue;
            }

            foreach (var definition in contributor.Messages)
            {
                ArgumentNullException.ThrowIfNull(definition);

                if (definition.MessageType is not { IsClass: true, IsAbstract: false }
                    || !typeof(IQueuedMessage).IsAssignableFrom(definition.MessageType))
                {
                    throw new InvalidOperationException(
                        $"Queued message type '{definition.MessageType?.FullName}' must be a concrete class implementing IQueuedMessage.");
                }

                if (!QueuedMessageDefinition.IsValidIdentity(definition.Identity))
                {
                    throw new InvalidOperationException(
                        $"Queued message identity '{definition.Identity}' does not follow '<area>.<name>'.");
                }

                if (!QueuedMessageDefinition.IsValidQueueName(definition.Queue))
                {
                    throw new InvalidOperationException(
                        $"Queued message '{definition.Identity}' declares invalid queue name '{definition.Queue}'.");
                }

                if (enforceDeclaredListeners && !declaredQueues.Contains(definition.Queue))
                {
                    throw new InvalidOperationException(
                        $"Queued message '{definition.Identity}' targets undeclared queue '{definition.Queue}'. Register it with AddQueuedMessageListener.");
                }

                if (!byIdentity.Add(definition.Identity))
                {
                    throw new InvalidOperationException(
                        $"Duplicate queued message identity '{definition.Identity}'.");
                }

                if (!byType.TryAdd(definition.MessageType, definition))
                {
                    throw new InvalidOperationException(
                        $"Queued message type '{definition.MessageType.FullName}' is declared more than once.");
                }

                definitions.Add(definition);
            }
        }

        All = definitions.AsReadOnly();
        Listeners = registeredListeners.AsReadOnly();
        _byType = byType.ToFrozenDictionary();
    }

    public IReadOnlyList<QueuedMessageDefinition> All { get; }

    public IReadOnlyList<QueuedMessageListenerRegistration> Listeners { get; }

    public bool TryGet(Type messageType, out QueuedMessageDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(messageType);
        return _byType.TryGetValue(messageType, out definition!);
    }

    public QueuedMessageDefinition GetRequired(Type messageType) =>
        TryGet(messageType, out var definition)
            ? definition
            : throw new InvalidOperationException(
                $"Queued message type '{messageType.FullName}' is not registered in QueuedMessageCatalog.");
}

/// <summary>
/// Conecta en Wolverine las colas dedicadas y todos los mensajes declarados en <see cref="QueuedMessageCatalog"/> una vez
/// que los módulos y las pruebas terminaron de registrar sus oyentes e <see cref="IQueuedMessageContributor"/> en DI.
/// </summary>
internal sealed class QueuedMessageContributorsExtension(
    QueuedMessageCatalog catalog,
    IConfiguration configuration,
    IServiceProvider serviceProvider) : IWolverineExtension
{
    public void Configure(WolverineOptions options)
    {
        var queueOptions = QueuesRegistration.ReadQueueOptions(configuration);
        var transport = options.Transports.OfType<PostgresqlTransport>().FirstOrDefault();
        var cutover = serviceProvider.GetService<LocalQueueCutover>();
        var work = new QueuedMessageListenerRegistration(QueuesRegistration.WorkQueueName, queueOptions.WorkParallelMessages);
        var listeners = catalog.All.Any(entry => entry.Queue == work.QueueName)
            ? catalog.Listeners.Prepend(work)
            : catalog.Listeners;
        foreach (var listener in listeners)
        {
            if (cutover?.Retired.Contains(listener.QueueName) == true || listener.IsEnabled?.Invoke(serviceProvider) == false)
            {
                if (transport is not null)
                {
                    var endpoint = transport.Queues[transport.MaybeCorrectName(listener.QueueName)];
                    endpoint.EndpointName = listener.QueueName;
                }

                continue;
            }

            QueuesRegistration.ConfigureQueueListener(
                options.ListenToPostgresqlQueue(listener.QueueName),
                listener.MaxParallelMessages,
                queueOptions);
        }

        QueuedMessageTypeNaming.Register(catalog.All);

        foreach (var definition in catalog.All)
        {
            options.RegisterMessageType(definition.MessageType, definition.Identity);
            options.PublishMessage(definition.MessageType).ToPostgresqlQueue(definition.Queue);
            options.Discovery.IncludeType(typeof(QueuedMessageConsumerAdapter<>).MakeGenericType(definition.MessageType));
        }

        options.Policies.Add(new QueuedMessageRetryPolicy(catalog));
    }
}

/// <summary>
/// Estrategia de nombres de Wolverine para que todo <see cref="IQueuedMessage"/> registrado en
/// <see cref="QueuedMessageCatalog"/> viaje con su identidad estable <c>&lt;área&gt;.&lt;qué&gt;</c> en
/// <see cref="Envelope.MessageType"/> sin atributos de Wolverine en <c>Application</c> (ADR 0060 y 0076 §4).
/// </summary>
public sealed class QueuedMessageTypeNaming : IMessageTypeNaming
{
    private static readonly Lock Sync = new();
    private static readonly ConcurrentDictionary<Type, string> Identities = new();
    private static bool _installed;

    internal static void Register(IReadOnlyList<QueuedMessageDefinition> definitions)
    {
        if (definitions.Count == 0)
        {
            return;
        }

        lock (Sync)
        {
            var changed = false;
            foreach (var definition in definitions)
            {
                if (!Identities.TryGetValue(definition.MessageType, out var existing)
                    || !string.Equals(existing, definition.Identity, StringComparison.Ordinal))
                {
                    Identities[definition.MessageType] = definition.Identity;
                    changed = true;
                }
            }

            if (!_installed)
            {
                WolverineMessageNaming.InsertFirst<QueuedMessageTypeNaming>();
                _installed = true;
            }
            else if (changed)
            {
                WolverineMessageNaming.PrepopulateCache(definitions.Select(definition => definition.MessageType));
            }
        }
    }

    public bool TryDetermineName(Type messageType, out string messageTypeName)
    {
        if (Identities.TryGetValue(messageType, out var registered))
        {
            messageTypeName = registered;
            return true;
        }

        messageTypeName = string.Empty;
        return false;
    }
}

internal sealed class QueuedMessageRetryPolicy(QueuedMessageCatalog catalog) : IHandlerPolicy
{
    // Wolverine agrega los intentos al mismo match con Then y admite hasta 25 esperas por llamada a ScheduleRetry.
    private const int ScheduleRetryBatchSize = 25;

    /// <summary>
    /// Cada espera se alarga al azar hasta un 25 % (KAN-680): si un proveedor se cae, los mensajes que fallaron juntos no
    /// vuelven todos en el mismo instante a tirarlo otra vez. Solo alarga, así ninguna espera queda por debajo de la declarada.
    /// </summary>
    internal const double RetryJitter = 0.25;

    public void Apply(IReadOnlyList<HandlerChain> chains, GenerationRules rules, IServiceContainer container)
    {
        foreach (var chain in chains)
        {
            if (!catalog.TryGet(chain.MessageType, out var definition))
            {
                continue;
            }

            // Sin plazo propio rige el de Wolverine (60 s); un consumidor que gobierna su plazo lo declara para que la cola no
            // le cancele el token antes (ADR 0076 §4).
            if (definition.ExecutionTimeout is { } timeout)
            {
                chain.ExecutionTimeoutInSeconds = (int)Math.Ceiling(timeout.TotalSeconds);
            }

            chain.OnException<QueuedMessageFailedException>(static exception => exception.IsPermanentFailure)
                .MoveToErrorQueue();

            if (definition.RetryDelays.Count > 0)
            {
                // El azar es de la regla entera (Wolverine admite uno por regla) y se aplica a los reintentos que ya tiene: se declara
                // una sola vez, después de agregar todas las tandas, así también alcanza a los que pasan de 25.
                IFailureActions retries = chain.OnAnyException();
                IAdditionalActions? scheduled = null;
                foreach (var delays in definition.RetryDelays.Chunk(ScheduleRetryBatchSize))
                {
                    scheduled = retries.ScheduleRetry(delays);
                    retries = scheduled.Then;
                }

                scheduled?.WithBoundedJitter(RetryJitter);
            }
            else
            {
                chain.OnAnyException().MoveToErrorQueue();
            }
        }
    }
}
