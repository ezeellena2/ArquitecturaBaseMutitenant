using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Support;

/// <summary>El trabajo de fondo, leído del catálogo y del IL: los mensajes, dónde arranca cada trabajo y qué corre el ejecutor común.</summary>
internal static class BackgroundWork
{
    /// <summary>El ejecutor común: entra a cada organización con su id. <c>QueuedMessageRunner</c> corre con él cada mensaje.</summary>
    public static readonly string Runner = typeof(TenantJobRunner).FullName!;

    public static QueuedMessageDefinition[] Catalog()
    {
        using var provider = QueuedMessageShapeTests.BuildApplicationAndModuleServices().BuildServiceProvider();
        return [.. new QueuedMessageCatalog(provider.GetServices<IQueuedMessageContributor>()).All];
    }

    /// <summary>
    /// <c>ConsumeAsync</c> y <c>GiveUpAsync</c> de cada clase que implementa el consumidor del mensaje: la que se registra por tipo y la
    /// que arma una fábrica, que resuelve otra interfaz que hereda del consumidor.
    /// </summary>
    public static MethodDefinition[] ConsumerMethods(Type messageType, ExternalWaitGraph graph)
    {
        var messageName = CecilName(messageType);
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

    /// <summary>
    /// Si alguien encola el mensaje sin organización (<c>new X(null)</c>): corre como Plataforma aunque no lo declare. El que la toma de su
    /// alcance no cuenta, porque sin ella atiende solo lo de Plataforma y RLS no le muestra otra cosa.
    /// </summary>
    public static bool IsSentWithoutTenant(Type messageType, ExternalWaitGraph graph) =>
        graph.Naming(nameof(IMessageQueue.SendAsync)).Any(method =>
        {
            var instructions = method.Body.Instructions;
            return Enumerable.Range(0, instructions.Count).Any(index => instructions[index].OpCode == OpCodes.Newobj
                && instructions[index].Operand is MethodReference created && created.DeclaringType.FullName == CecilName(messageType)
                && created.Resolve().Parameters.SingleOrDefault(parameter => parameter.Name == nameof(IQueuedMessage.TenantId)) is { } tenant
                && IsEmpty(instructions, index, created.Parameters.Count - 1 - tenant.Index));
        });

    /// <summary>
    /// Los delegados que el ejecutor corre con una organización, también si le llegan por un método intermedio. El que recibe alguna vez sin
    /// ninguna (<c>null</c>) corre como Plataforma y no está.
    /// </summary>
    public static HashSet<MethodDefinition> RunWithATenant(ExternalWaitGraph graph)
    {
        HashSet<MethodDefinition> withTenant = [], asPlatform = [];
        var names = typeof(TenantJobRunner).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Select(method => method.Name).Distinct(StringComparer.Ordinal);
        foreach (var method in names.SelectMany(graph.Naming).Distinct())
        {
            var instructions = method.Body.Instructions;
            for (var index = 0; index < instructions.Count; index++)
            {
                if (instructions[index].Operand is MethodReference called && called.DeclaringType.FullName == Runner)
                {
                    var last = called.Parameters.Count - 1;
                    (IsEmpty(instructions, index, last) ? asPlatform : withTenant).UnionWith(called.Parameters
                        .Where(parameter => parameter.ParameterType.Name.StartsWith("Func`", StringComparison.Ordinal))
                        .SelectMany(work => NoExternalCallInsideTransactionTests.WorkDelegates(graph, method, index, last - work.Index) ?? []));
                }
            }
        }

        withTenant.ExceptWith(asPlatform);
        return withTenant;
    }

    // Un Guid? sin valor se arma con initobj en una variable y se carga de ahí.
    private static bool IsEmpty(Mono.Collections.Generic.Collection<Instruction> instructions, int callIndex, int depth) =>
        NoExternalCallInsideTransactionTests.Producer(instructions, callIndex, depth) is { } producer && producer > 0
        && instructions[producer - 1].OpCode == OpCodes.Initobj;

    private static IEnumerable<TypeDefinition> SelfAndBases(TypeDefinition type, ExternalWaitGraph graph)
    {
        for (TypeDefinition? current = type; current is not null;
            current = current.BaseType is { } baseType ? graph.Types.FirstOrDefault(item => item.FullName == baseType.GetElementType().FullName) : null)
        {
            yield return current;
        }
    }

    private static string CecilName(Type type) => type.FullName!.Replace('+', '/');
}
