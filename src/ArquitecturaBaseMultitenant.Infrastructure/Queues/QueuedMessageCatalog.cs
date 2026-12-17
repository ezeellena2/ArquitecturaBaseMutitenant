using System.Collections.Frozen;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using Microsoft.Extensions.DependencyInjection;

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
