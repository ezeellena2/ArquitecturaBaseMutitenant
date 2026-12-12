using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Mono.Cecil;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Lo que espera a un proveedor no va en la cola <c>work</c> (<c>docs/rules/rendimiento.md</c>, «Las preguntas de
/// escala», caso KAN-469): <c>work</c> atiende pocos mensajes a la vez para todas las organizaciones, y un consumidor que
/// espera a Meta, al correo, a la IA o al almacén de archivos la deja quieta para las demás. Desde el consumidor de cada
/// mensaje se recorre el grafo de <see cref="ExternalWaitGraph"/>; si llega a un puerto externo, el mensaje declara su
/// cola dedicada. Los que ya estaban al nacer el test están en <see cref="Baseline"/>, que solo baja: mover una cola
/// cambia el despliegue (ADR 0060) y se hace en su propio cambio.
/// </summary>
public sealed class ExternalWaitQueueTests
{
    private static readonly Assembly[] Production =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Domain"),
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    /// <summary>
    /// Los mensajes en <c>work</c> que ya esperaban a un proveedor el 2026-12-12, con su motivo. Solo baja: un mensaje
    /// que se muda a su cola sale de acá en el mismo commit. Uno de un módulo retirado deja de contar.
    /// </summary>
    private static readonly Dictionary<string, string> Baseline = new(StringComparer.Ordinal)
    {
        ["messaging.drain-outbox"] =
            "Drenaje del outbox (correo y WhatsApp) con DrainGate, que corta a los 30 s y reencola otra señal; pendiente de mover a cola propia.",
        ["files.delete-stored-files"] =
            "Borra del almacén los archivos liberados de una página antes de borrar sus filas; pendiente de mover a cola propia.",
        ["whatsapp.drain-inbound"] =
            "Drenaje de la entrada con DrainGate (corte a los 30 s); una respuesta de Flow con archivos los baja de Meta y los "
            + "guarda en el almacén dentro del drenaje; pendiente de mover a la cola whatsapp.",
        ["whatsapp.trigger-broadcast"] =
            "Hasta 20 tandas por vuelta; cada una puede consultar a Meta el tope de mensajes de la cuenta "
            + "(WhatsAppBroadcastBudgetResolver); pendiente de mover a la cola whatsapp.",
        ["whatsapp.check-flow-deprecation"] =
            "Hasta 20 llamadas a Meta para deprecar Flows, con un presupuesto de 1 min y ExecutionTimeout de 2 min; pendiente de "
            + "mover a la cola whatsapp.",
    };

    [Fact]
    public void Messages_whose_consumer_waits_for_a_provider_do_not_run_in_the_shared_work_queue()
    {
        using var graph = new ExternalWaitGraph([.. Production.SelectMany(assembly => assembly.GetTypes())], Production);
        var definitions = Catalog();

        // Que el detector vea a los proveedores de hoy: si deja de verlos, el test pasaría callado.
        Assert.Contains(graph.ExternalClients, type => type.Name == "SmtpEmailTransport");
        Assert.Contains(graph.ExternalClients, type => type.Name == "CloudflareDnsTxtLookup");
        if (InstalledModules.Names.Contains("WhatsApp"))
        {
            Assert.Contains(graph.ExternalClients, type => type.Name == "WhatsAppCloudClient");
        }

        if (InstalledModules.Names.Contains("Assistant"))
        {
            Assert.Contains(graph.ExternalClients, type => type.Name == "AssistantChatClient");
            Assert.Contains(graph.ExternalClients, type => type.Name == "OpenAiSpeechClient");
            Assert.Contains(graph.Ports, type => type.Name == "IChatClient");
        }

        var violations = Violations(definitions, graph);
        var known = definitions.Select(definition => definition.Identity).ToHashSet(StringComparer.Ordinal);

        var failures = new List<string>();
        failures.AddRange(violations
            .Where(violation => !Baseline.ContainsKey(violation.Key))
            .Select(violation => $"{violation.Key} corre en «{QueuedMessageDefinition.DefaultQueue}» y espera a un proveedor: "
                + $"{violation.Value}. Declará su cola dedicada (queue:) con su ExecutionTimeout."));
        failures.AddRange(Baseline.Keys
            .Where(identity => known.Contains(identity) && !violations.ContainsKey(identity))
            .Select(identity => $"{identity} ya no espera a un proveedor en «work»: sacalo de la línea base."));

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.All(Baseline, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Value), entry.Key));
    }

    [Fact]
    public void Detector_flags_a_work_consumer_that_reaches_a_provider_through_a_helper_or_a_factory_and_accepts_a_dedicated_queue()
    {
        var probes = typeof(ExternalWaitQueueTests).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public);
        using var graph = new ExternalWaitGraph(probes, [typeof(ExternalWaitQueueTests).Assembly]);

        Assert.Equal([typeof(ProbeHttpPort)], graph.ExternalClients);
        Assert.Contains(typeof(IProbePort), graph.Ports);

        var inWork = QueuedMessageDefinition.For<ProbeMessage>("probe.wait-in-work", []);
        var violation = Assert.Single(Violations([inWork], graph));
        Assert.Equal("probe.wait-in-work", violation.Key);
        Assert.Contains(nameof(ProbeHelper), violation.Value, StringComparison.Ordinal);
        Assert.EndsWith($"{nameof(IProbePort)}.{nameof(IProbePort.SendAsync)}", violation.Value, StringComparison.Ordinal);

        // Por el localizador de servicios: el consumidor no recibe el puerto por constructor.
        var located = QueuedMessageDefinition.For<LocatedProbeMessage>("probe.located-in-work", []);
        Assert.Contains(nameof(IProbePort), Assert.Single(Violations([located], graph)).Value, StringComparison.Ordinal);

        Assert.Empty(Violations(
            [QueuedMessageDefinition.For<ProbeMessage>("probe.wait-dedicated", [], queue: "probe")],
            graph));
        Assert.Empty(Violations([QueuedMessageDefinition.For<InternalProbeMessage>("probe.internal", [])], graph));
    }

    private static Dictionary<string, string> Violations(IEnumerable<QueuedMessageDefinition> definitions, ExternalWaitGraph graph)
    {
        var violations = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var definition in definitions.Where(definition => definition.Queue == QueuedMessageDefinition.DefaultQueue))
        {
            var path = ConsumerMethods(definition.MessageType, graph)
                .Select(graph.PathToPort)
                .FirstOrDefault(found => found is not null);
            if (path is not null)
            {
                violations[definition.Identity] = ExternalWaitGraph.Describe(path);
            }
        }

        return violations;
    }

    // ConsumeAsync y GiveUpAsync de cada clase que implementa el consumidor del mensaje: la que se registra por tipo y la
    // que arma una fábrica, que resuelve otra interfaz que hereda del consumidor.
    private static MethodDefinition[] ConsumerMethods(Type messageType, ExternalWaitGraph graph)
    {
        var messageName = messageType.FullName!.Replace('+', '/');
        var consumers = graph.Modules.SelectMany(module => module.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false }
                && type.Interfaces.Any(item => item.InterfaceType is GenericInstanceType generic
                    && generic.ElementType.FullName == typeof(IQueuedMessageConsumer<>).FullName
                    && generic.GenericArguments[0].FullName == messageName))
            .ToArray();
        Assert.True(consumers.Length > 0, $"No consumer class for {messageType.Name}: the detector cannot decide.");

        // Un ConsumeAsync heredado de una clase base también cuenta: se sube por la herencia.
        var methods = consumers
            .SelectMany(type => SelfAndBases(type, graph))
            .SelectMany(type => type.Methods.Where(method => method.HasBody
                && (method.Name.EndsWith("ConsumeAsync", StringComparison.Ordinal) || method.Name.EndsWith("GiveUpAsync", StringComparison.Ordinal))
                && method.Parameters.Count == 2
                && method.Parameters[0].ParameterType.FullName == messageName))
            .ToArray();
        Assert.True(methods.Length > 0, $"No ConsumeAsync for {messageType.Name}: the detector cannot decide.");
        return methods;
    }

    private static IEnumerable<TypeDefinition> SelfAndBases(TypeDefinition type, ExternalWaitGraph graph)
    {
        for (TypeDefinition? current = type; current is not null;
            current = current.BaseType is { } baseType ? graph.Types.FirstOrDefault(item => item.FullName == baseType.GetElementType().FullName) : null)
        {
            yield return current;
        }
    }

    private static QueuedMessageDefinition[] Catalog()
    {
        using var provider = QueuedMessageShapeTests.BuildApplicationAndModuleServices().BuildServiceProvider();
        return [.. new QueuedMessageCatalog(provider.GetServices<IQueuedMessageContributor>()).All];
    }

#pragma warning disable CA1812 // Casos de control que se leen por reflexión, nunca se instancian.
    private sealed record ProbeMessage(Guid? TenantId) : IQueuedMessage;

    private sealed record LocatedProbeMessage(Guid? TenantId) : IQueuedMessage;

    private sealed record InternalProbeMessage(Guid? TenantId) : IQueuedMessage;

    private interface IProbePort
    {
        Task SendAsync(CancellationToken ct);
    }

    private sealed class ProbeHttpPort(HttpClient http) : IProbePort
    {
        public Task SendAsync(CancellationToken ct) => http.GetAsync(new Uri("https://example.invalid"), ct);
    }

    private sealed class ProbeHelper(IProbePort port)
    {
        public Task SendAsync(CancellationToken ct) => port.SendAsync(ct);
    }

    private interface IProbeService : IQueuedMessageConsumer<ProbeMessage>;

    private sealed class ProbeService(ProbeHelper helper) : IProbeService
    {
        public async Task<Result> ConsumeAsync(ProbeMessage message, CancellationToken ct)
        {
            await helper.SendAsync(ct);
            return Result.Success();
        }
    }

    private sealed class LocatedProbeService(IServiceProvider services) : IQueuedMessageConsumer<LocatedProbeMessage>
    {
        public async Task<Result> ConsumeAsync(LocatedProbeMessage message, CancellationToken ct)
        {
            await services.GetRequiredService<IProbePort>().SendAsync(ct);
            return Result.Success();
        }
    }

    private sealed class InternalProbeService(TimeProvider clock) : IQueuedMessageConsumer<InternalProbeMessage>
    {
        public Task<Result> ConsumeAsync(InternalProbeMessage message, CancellationToken ct)
        {
            _ = clock.GetUtcNow();
            return Task.FromResult(Result.Success());
        }
    }
#pragma warning restore CA1812
}
