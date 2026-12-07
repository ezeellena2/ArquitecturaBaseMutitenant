using System.Collections.Concurrent;
using System.Collections.Frozen;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using JasperFx;
using JasperFx.CodeGeneration;
using Wolverine;
using Wolverine.Configuration;
using Wolverine.ErrorHandling;
using Wolverine.Postgresql;
using Wolverine.Runtime.Handlers;
using Wolverine.Util;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Catálogo validado de todos los <see cref="QueuedMessageDefinition"/> aportados por <see cref="IQueuedMessageContributor"/>
/// en el contenedor (ADR 0076 §4). Falla al arrancar si hay identidades o tipos repetidos.
/// </summary>
public sealed class QueuedMessageCatalog
{
    private readonly FrozenDictionary<Type, QueuedMessageDefinition> _byType;

    public QueuedMessageCatalog(IEnumerable<IQueuedMessageContributor> contributors)
    {
        ArgumentNullException.ThrowIfNull(contributors);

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
        _byType = byType.ToFrozenDictionary();
    }

    public IReadOnlyList<QueuedMessageDefinition> All { get; }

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
/// Conecta en Wolverine todos los mensajes declarados en <see cref="QueuedMessageCatalog"/> una vez que los módulos y
/// las pruebas terminaron de registrar sus <see cref="IQueuedMessageContributor"/> en DI.
/// </summary>
internal sealed class QueuedMessageContributorsExtension(QueuedMessageCatalog catalog) : IWolverineExtension
{
    public void Configure(WolverineOptions options)
    {
        QueuedMessageTypeNaming.Register(catalog.All);

        foreach (var definition in catalog.All)
        {
            options.RegisterMessageType(definition.MessageType, definition.Identity);
            options.PublishMessage(definition.MessageType).ToPostgresqlQueue(QueuesRegistration.WorkQueueName);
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
    public void Apply(IReadOnlyList<HandlerChain> chains, GenerationRules rules, IServiceContainer container)
    {
        foreach (var chain in chains)
        {
            if (!catalog.TryGet(chain.MessageType, out var definition))
            {
                continue;
            }

            if (definition.RetryDelays.Count > 0)
            {
                chain.OnAnyException().ScheduleRetry([.. definition.RetryDelays]);
            }
            else
            {
                chain.OnAnyException().MoveToErrorQueue();
            }
        }
    }
}
