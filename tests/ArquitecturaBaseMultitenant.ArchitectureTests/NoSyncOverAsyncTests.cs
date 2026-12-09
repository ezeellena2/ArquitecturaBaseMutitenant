using System.CodeDom.Compiler;
using System.Reflection;
using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using Mono.Cecil;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0077 §5 y <c>docs/rules/rendimiento.md</c> (KAN-459): prohíbe bloqueo síncrono sobre código asíncrono
/// (<c>.Result</c>, <c>.Wait()</c>, <c>Task.WaitAll</c>/<c>WaitAny</c> y <c>.GetAwaiter().GetResult()</c>) en <c>src/</c>,
/// con <c>WhatsAppPlatformChannelState</c> como única excepción congelada (<c>&lt;= 1</c>) hasta su retiro en la Parte 3.
/// </summary>
public sealed class NoSyncOverAsyncTests
{
    private const int FrozenSyncOverAsyncCeiling = 1;
    private const string FrozenCeilingOwner =
        "ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppPlatformChannelState";

    private static readonly Assembly[] ProductionAssemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Domain"),
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    // Overrides síncronos impuestos por contratos BCL/EF Core/Hangfire (que tienen su par asíncrono o drenan una tarea ya
    // cancelada al cerrar un IDisposable síncrono). Cualquier otro método síncrono o asíncrono en src/ está prohibido.
    private static readonly HashSet<(string Owner, string Method)> SynchronousFrameworkOverrides =
    [
        ("ArquitecturaBaseMultitenant.Infrastructure.Caching.RedisConnection", "Dispose"),
        ("ArquitecturaBaseMultitenant.Infrastructure.Caching.CacheGenerationInterceptor", "TransactionCommitted"),
        ("ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors.AfterCommitInterceptor", "TransactionCommitted"),
        ("ArquitecturaBaseMultitenant.Infrastructure.Scheduling.ScheduledJobLocks", "Dispose"),
    ];

    [Fact]
    public void Production_code_does_not_block_synchronously_on_tasks_beyond_the_single_frozen_exception()
    {
        var violations = ProductionAssemblies
            .SelectMany(FindSyncOverAsyncViolations)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            violations.Length <= FrozenSyncOverAsyncCeiling,
            $"Se encontraron {violations.Length} bloqueos sync-over-async (techo congelado <= {FrozenSyncOverAsyncCeiling}):"
            + Environment.NewLine + string.Join(Environment.NewLine, violations));
        Assert.All(
            violations,
            violation => Assert.StartsWith(FrozenCeilingOwner + ".", violation, StringComparison.Ordinal));
    }

    [Fact]
    public void Detector_catches_Wait_Result_and_GetAwaiter_GetResult_in_sync_and_async_methods_while_allowing_genuine_await()
    {
        var assembly = typeof(NoSyncOverAsyncTests).Assembly;

        Assert.NotEmpty(FindViolationsForOwner(assembly, typeof(SyncWaitFixture)));
        Assert.NotEmpty(FindViolationsForOwner(assembly, typeof(SyncTaskResultFixture)));
        Assert.NotEmpty(FindViolationsForOwner(assembly, typeof(SyncValueTaskResultFixture)));
        Assert.NotEmpty(FindViolationsForOwner(assembly, typeof(SyncGetAwaiterGetResultFixture)));
        Assert.NotEmpty(FindViolationsForOwner(assembly, typeof(AsyncHiddenGetAwaiterGetResultFixture)));
        Assert.Empty(FindViolationsForOwner(assembly, typeof(GenuineAsyncAwaitFixture)));
    }

    private static List<string> FindSyncOverAsyncViolations(Assembly assembly) =>
        ScanAssembly(assembly, filterOwner: null, applyFrameworkExclusions: true);

    private static List<string> FindViolationsForOwner(Assembly assembly, Type fixtureType)
    {
        var expectedCecilName = fixtureType.FullName!.Replace('+', '/');
        return ScanAssembly(assembly, expectedCecilName, applyFrameworkExclusions: false);
    }

    private static List<string> ScanAssembly(
        Assembly assembly,
        string? filterOwner,
        bool applyFrameworkExclusions)
    {
        using var resolver = CallSites.CreateResolver(assembly);
        using var module = ModuleDefinition.ReadModule(assembly.Location, new ReaderParameters { AssemblyResolver = resolver });

        var violations = new List<string>();
        foreach (var type in EnumerateAllTypes(module.Types))
        {
            var outermost = Outermost(type);
            if (IsEmittedByGenerator(outermost))
            {
                continue;
            }

            var targetOwner = filterOwner is null ? outermost.FullName : FindMatchingEnclosingName(type, filterOwner);
            if (targetOwner is null)
            {
                continue;
            }

            var isAsyncStateMachine = ImplementsAsyncStateMachine(type);
            foreach (var method in type.Methods.Where(candidate => candidate.HasBody))
            {
                // El wrapper síncrono <Main>(string[]) que sintetiza Roslyn para top-level statements no es código propio.
                if (method == module.EntryPoint)
                {
                    continue;
                }

                if (applyFrameworkExclusions && SynchronousFrameworkOverrides.Contains((targetOwner, method.Name)))
                {
                    continue;
                }

                var awaitOnCompletedCount = 0;
                var awaiterGetResultCalls = new List<string>();
                foreach (var instruction in method.Body.Instructions)
                {
                    if (instruction.Operand is not MethodReference called)
                    {
                        continue;
                    }

                    var declaringFullName = called.DeclaringType.GetElementType().FullName;
                    if (IsDirectTaskBlockingCall(declaringFullName, called.Name))
                    {
                        violations.Add($"{targetOwner}.{method.Name} -> {declaringFullName}.{called.Name}");
                    }
                    else if (isAsyncStateMachine && called.Name is "AwaitUnsafeOnCompleted" or "AwaitOnCompleted")
                    {
                        awaitOnCompletedCount++;
                    }
                    else if (IsAwaiterGetResultCall(declaringFullName, called))
                    {
                        awaiterGetResultCalls.Add($"{targetOwner}.{method.Name} -> {declaringFullName}.{called.Name}");
                    }
                }

                if (!isAsyncStateMachine)
                {
                    violations.AddRange(awaiterGetResultCalls);
                }
                else if (awaiterGetResultCalls.Count > awaitOnCompletedCount)
                {
                    violations.Add($"{targetOwner}.{method.Name} -> sync GetAwaiter().GetResult() inside async state machine");
                }
            }
        }

        return violations;
    }

    private static IEnumerable<TypeDefinition> EnumerateAllTypes(IEnumerable<TypeDefinition> types)
    {
        foreach (var type in types)
        {
            yield return type;
            if (type.HasNestedTypes)
            {
                foreach (var nested in EnumerateAllTypes(type.NestedTypes))
                {
                    yield return nested;
                }
            }
        }
    }

    private static string? FindMatchingEnclosingName(TypeDefinition type, string expectedFullName)
    {
        for (TypeDefinition? current = type; current is not null; current = current.DeclaringType)
        {
            if (current.FullName == expectedFullName)
            {
                return expectedFullName;
            }
        }

        return null;
    }

    private static bool ImplementsAsyncStateMachine(TypeDefinition type) =>
        type.Interfaces.Any(iface =>
            iface.InterfaceType.FullName == typeof(IAsyncStateMachine).FullName);

    private static bool IsDirectTaskBlockingCall(string declaringTypeFullName, string methodName) =>
        (declaringTypeFullName == "System.Threading.Tasks.Task"
            && methodName is "Wait" or "WaitAll" or "WaitAny")
        || (declaringTypeFullName is "System.Threading.Tasks.Task`1" or "System.Threading.Tasks.ValueTask`1"
            && methodName == "get_Result");

    private static bool IsAwaiterGetResultCall(string declaringTypeFullName, MethodReference called) =>
        called.Name == "GetResult"
        && called.Parameters.Count == 0
        && declaringTypeFullName.StartsWith("System.Runtime.CompilerServices.", StringComparison.Ordinal)
        && declaringTypeFullName.Contains("Awaiter", StringComparison.Ordinal);

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        return type;
    }

    private static bool IsEmittedByGenerator(TypeDefinition type) =>
        type.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName == typeof(GeneratedCodeAttribute).FullName);

    private static class SyncWaitFixture
    {
        public static void Block(Task task) => task.Wait();
    }

    private static class SyncTaskResultFixture
    {
        public static int Block(Task<int> task) => task.Result;
    }

    private static class SyncValueTaskResultFixture
    {
        public static int Block(ValueTask<int> task) => task.Result;
    }

    private static class SyncGetAwaiterGetResultFixture
    {
        public static void Block(Task task) => task.GetAwaiter().GetResult();
    }

    private static class AsyncHiddenGetAwaiterGetResultFixture
    {
        public static async Task BlockAsync(Task task)
        {
            await Task.Yield();
            task.GetAwaiter().GetResult();
        }
    }

    private static class GenuineAsyncAwaitFixture
    {
        public static async Task<int> RunAsync(Task<int> task, ValueTask<int> valueTask)
        {
            await Task.Yield();
            var first = await task.ConfigureAwait(false);
            var second = await valueTask.ConfigureAwait(false);
            return first + second;
        }
    }
}
