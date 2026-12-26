using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Un mensaje de <c>work</c> con interruptor por copia (<c>AddQueuedMessageCopySwitch</c>) usa una cola propia en RabbitMQ,
/// <c>dispatch.work.&lt;contrato&gt;</c>. Solo Development y Testing la crean al suscribirse. En otro ambiente la crea quien despliega:
/// si falta, la copia reintenta en silencio y nunca llega a escuchar <c>work</c>. Por eso cada una figura en la guía de despliegue.
/// </summary>
public sealed class WorkQueueCopySwitchTests
{
    private const string Guide = "docs/despliegue/base-de-datos.md";
    private const string WorkRoute = "dispatch.work.";

    private static readonly Assembly[] Assemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    [Fact]
    public void Every_work_message_with_a_copy_switch_names_its_queue_in_the_deployment_guide()
    {
        using var provider = QueuedMessageShapeTests.BuildApplicationAndModuleServices().BuildServiceProvider();
        var messages = new QueuedMessageCatalog(provider.GetServices<IQueuedMessageContributor>()).All;

        var missing = Missing(SwitchedQueues(Assemblies.SelectMany(assembly => CallSites.Calls(assembly)), messages),
            File.ReadAllText(Path.Combine(SolutionRoot.FullPath, Guide)));

        Assert.True(missing.Length == 0, $"{Guide} no pide crear {string.Join(", ", missing)}. Sumala ahí, o sacá el interruptor si "
            + "cualquier copia puede consumir el mensaje.");
    }

    [Fact]
    public void The_control_reads_the_switches_of_work_and_flags_a_queue_until_the_guide_names_it()
    {
        QueuedMessageDefinition[] messages =
        [
            QueuedMessageDefinition.For<WorkProbe>("probe.shared", []),
            QueuedMessageDefinition.For<DedicatedProbe>("probe.dedicated", [], queue: "probe"),
        ];
        var calls = CallSites.Calls(typeof(WorkQueueCopySwitchTests).Assembly)
            .Where(call => call.Owner == typeof(WorkQueueCopySwitchTests).FullName);

        var queues = SwitchedQueues(calls, messages);

        Assert.Equal(["dispatch.work.probe.shared"], queues);
        Assert.Equal(queues, Missing(queues, "Creá `dispatch.work` y `dispatch.work.probe.shared-old`."));
        Assert.Empty(Missing(queues, "Creá `dispatch.work.probe.shared`."));
    }

    private static string[] SwitchedQueues(IEnumerable<CallSites.Call> calls, IReadOnlyCollection<QueuedMessageDefinition> messages)
    {
        var byType = messages.ToDictionary(message => message.MessageType.FullName!, StringComparer.Ordinal);
        return
        [
            .. calls.Where(call => call.Method == nameof(QueuesRegistration.AddQueuedMessageCopySwitch))
                .Select(call => call.GenericArguments is [var type] && byType.TryGetValue(type.Replace('/', '+'), out var message)
                    ? message
                    : throw new InvalidOperationException($"{call.Owner} registers a copy switch for a message that is not in the catalog."))
                .Where(message => message.Queue == QueuesRegistration.WorkQueueName)
                .Select(message => WorkRoute + message.Identity)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }

    private static string[] Missing(IEnumerable<string> queues, string guide) =>
        [.. queues.Where(queue => !guide.Contains($"`{queue}`", StringComparison.Ordinal))];

    // Los registros de control: solo se leen del IL.
    private static void RegisterProbes(IServiceCollection services)
    {
        services.AddQueuedMessageCopySwitch<WorkProbe>(_ => true);
        services.AddQueuedMessageCopySwitch<DedicatedProbe>(_ => true);
    }

#pragma warning disable CA1812 // Casos de control que se leen por reflexión, nunca se instancian.
    private sealed record WorkProbe(Guid? TenantId) : IQueuedMessage;

    private sealed record DedicatedProbe(Guid? TenantId) : IQueuedMessage;
#pragma warning restore CA1812
}
