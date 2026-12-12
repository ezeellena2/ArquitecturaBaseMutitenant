using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Results;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Nada que espere a un tercero dentro de <see cref="IUnitOfWork.ExecuteInTransactionAsync{TResult}"/>
/// (<c>docs/rules/rendimiento.md</c>, «Las preguntas de escala», y <c>docs/rules/guardado.md</c>): la transacción retiene
/// la conexión y los bloqueos mientras el proveedor responde. Se guarda la intención y el efecto sale después del commit,
/// por <see cref="IMessageQueue"/> o el outbox, que sí van adentro.
/// <para>
/// Del IL se toma el trabajo que recibe cada llamada (la lambda, la función local o el método que arma el <c>ldftn</c> que
/// la precede) y se recorre con <see cref="ExternalWaitGraph"/>: sus llamadas, los helpers y servicios inyectados que
/// llama, sus implementaciones y sus lambdas, en forma transitiva. Lo que se deja para después del commit
/// (<see cref="IAfterCommit.Add(Action)"/>) no cuenta. Las que ya estaban al nacer el test están en <see cref="Baseline"/>,
/// que solo baja.
/// </para>
/// </summary>
public sealed class NoExternalCallInsideTransactionTests
{
    private static readonly Assembly[] Production =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Domain"),
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    /// <summary>
    /// Los métodos (<c>Tipo.Método</c>) cuya transacción espera a un proveedor, con su motivo. Nació vacía el 2026-12-12 y
    /// no sube: una entrada nueva es un diseño que se cambia, no una excepción. Una de un módulo retirado deja de contar.
    /// </summary>
    private static readonly Dictionary<string, string> Baseline = new(StringComparer.Ordinal)
    {
    };

    [Fact]
    public void No_transaction_work_waits_for_an_external_provider()
    {
        using var graph = new ExternalWaitGraph([.. Production.SelectMany(assembly => assembly.GetTypes())], Production, DefersToCommit);
        var (violations, transactions, unreadable) = Scan(graph);

        Assert.True(transactions.Count > 100, $"Only {transactions.Count} transactions found: the detector stopped reading them.");
        Assert.True(unreadable.Count == 0, "Cannot read the work of: " + string.Join(", ", unreadable));

        var failures = new List<string>();
        failures.AddRange(violations
            .Where(violation => !Baseline.ContainsKey(violation.Key))
            .Select(violation => $"{violation.Key} espera a un proveedor dentro de ExecuteInTransactionAsync: {violation.Value}. "
                + "Guardá la intención y mandá el efecto después del commit, por IMessageQueue o el outbox."));
        failures.AddRange(Baseline.Keys
            .Where(key => transactions.Contains(key) && !violations.ContainsKey(key))
            .Select(key => $"{key} ya no espera a un proveedor en su transacción: sacalo de la línea base."));

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.All(Baseline, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Value), entry.Key));
    }

    [Fact]
    public void Detector_flags_direct_helper_and_lambda_calls_and_accepts_the_queue_and_the_after_commit()
    {
        var probes = typeof(NoExternalCallInsideTransactionTests).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public);
        using var graph = new ExternalWaitGraph(probes, [typeof(NoExternalCallInsideTransactionTests).Assembly], DefersToCommit);
        var (violations, transactions, unreadable) = Scan(graph);

        Assert.Empty(unreadable);
        Assert.Equal(
            [
                "ProbeService.AfterCommitAsync", "ProbeService.DirectAsync", "ProbeService.MethodGroupAsync",
                "ProbeService.QueueAsync", "ProbeService.ThroughHelperAsync", "ProbeService.ThroughServiceAsync",
            ],
            transactions.Order(StringComparer.Ordinal));
        Assert.Equal(
            ["ProbeService.DirectAsync", "ProbeService.MethodGroupAsync", "ProbeService.ThroughHelperAsync", "ProbeService.ThroughServiceAsync"],
            violations.Keys.Order(StringComparer.Ordinal));
        Assert.EndsWith($"{nameof(IProbePort)}.{nameof(IProbePort.SendAsync)}", violations["ProbeService.ThroughServiceAsync"], StringComparison.Ordinal);
        Assert.Contains(nameof(ProbeHelper), violations["ProbeService.ThroughHelperAsync"], StringComparison.Ordinal);
    }

    private static bool DefersToCommit(MethodReference called) =>
        called.Name == nameof(IAfterCommit.Add) && called.DeclaringType.FullName == typeof(IAfterCommit).FullName;

    private static (Dictionary<string, string> Violations, HashSet<string> Transactions, List<string> Unreadable) Scan(ExternalWaitGraph graph)
    {
        var violations = new Dictionary<string, string>(StringComparer.Ordinal);
        var transactions = new HashSet<string>(StringComparer.Ordinal);
        var unreadable = new List<string>();
        foreach (var method in graph.Types.SelectMany(type => type.Methods).Where(item => item.HasBody))
        {
            var instructions = method.Body.Instructions;
            for (var index = 0; index < instructions.Count; index++)
            {
                if (instructions[index].Operand is not MethodReference { Name: nameof(IUnitOfWork.ExecuteInTransactionAsync) } called
                    || !IsUnitOfWork(called.DeclaringType))
                {
                    continue;
                }

                var key = $"{ExternalWaitGraph.SourceType(method.DeclaringType).Name}.{ExternalWaitGraph.SourceName(method)}";
                transactions.Add(key);
                if (WorkDelegates(graph, method, index) is not { } work)
                {
                    unreadable.Add(key);
                    continue;
                }

                if (!violations.ContainsKey(key) && work.Select(graph.PathToPort).FirstOrDefault(path => path is not null) is { } path)
                {
                    violations[key] = ExternalWaitGraph.Describe(path);
                }
            }
        }

        return (violations, transactions, unreadable);
    }

    private static bool IsUnitOfWork(TypeReference type) =>
        type.FullName is "ArquitecturaBaseMultitenant.Application.Interfaces.Persistence.IUnitOfWork"
            or "ArquitecturaBaseMultitenant.Infrastructure.Persistence.UnitOfWork";

    // El trabajo es el primer argumento: se busca, contando la pila hacia atrás, la instrucción que lo carga. Un delegado
    // armado ahí (ldftn + newobj, quizás cacheado con dup) es su método; uno guardado en una variable local o en un campo
    // (el de una máquina de estados o una clase de cierre) son los métodos que se guardan ahí en el ensamblado. Lo que llega
    // por parámetro, o lo que no se puede leer así, deja la llamada sin leer, y eso hace fallar el test.
    private static MethodDefinition[]? WorkDelegates(ExternalWaitGraph graph, MethodDefinition method, int callIndex) =>
        Producer(method.Body.Instructions, callIndex, depth: 2) is { } producer
            ? Delegates(graph, method, producer)
            : null;

    private static MethodDefinition[]? Delegates(ExternalWaitGraph graph, MethodDefinition method, int producer)
    {
        var instructions = method.Body.Instructions;
        var load = instructions[producer];
        if (load.OpCode == OpCodes.Dup && producer > 0)
        {
            return Delegates(graph, method, producer - 1);
        }

        if (load.OpCode == OpCodes.Newobj && producer > 0
            && instructions[producer - 1] is { Operand: MethodReference target } ldftn
            && (ldftn.OpCode == OpCodes.Ldftn || ldftn.OpCode == OpCodes.Ldvirtftn))
        {
            return target.Resolve() is { } resolved ? [resolved] : null;
        }

        if (LocalIndex(method, load) is { } local)
        {
            return Stored(graph, [method], (candidate, instruction) =>
                candidate == method && StoredLocalIndex(candidate, instruction) == local);
        }

        if (ParameterOf(method, load) is { } parameter)
        {
            return Passed(graph, method, parameter);
        }

        if (load.OpCode == OpCodes.Ldfld || load.OpCode == OpCodes.Ldsfld)
        {
            var field = ((FieldReference)load.Operand).FullName;
            return Stored(graph, graph.Types.SelectMany(type => type.Methods), (_, instruction) =>
                (instruction.OpCode == OpCodes.Stfld || instruction.OpCode == OpCodes.Stsfld)
                && ((FieldReference)instruction.Operand).FullName == field);
        }

        return null;
    }

    // Un delegado que llega por parámetro (un helper privado que recibe el trabajo): los que le pasa cada llamador del
    // ensamblado. Un método sin llamadores que leer (uno público, que llama otra capa) queda sin leer.
    private static MethodDefinition[]? Passed(ExternalWaitGraph graph, MethodDefinition method, ParameterDefinition parameter)
    {
        var found = new List<MethodDefinition>();
        foreach (var caller in graph.Types.SelectMany(type => type.Methods).Where(item => item.HasBody))
        {
            var instructions = caller.Body.Instructions;
            for (var index = 0; index < instructions.Count; index++)
            {
                if (instructions[index].Operand is not MethodReference called
                    || called.Name != method.Name
                    || called.Parameters.Count != method.Parameters.Count
                    || called.Resolve() != method)
                {
                    continue;
                }

                if (Producer(instructions, index, depth: method.Parameters.Count - 1 - parameter.Index) is not { } producer
                    || Delegates(graph, caller, producer) is not { } delegates)
                {
                    return null;
                }

                found.AddRange(delegates);
            }
        }

        return found.Count > 0 ? [.. found] : null;
    }

    private static ParameterDefinition? ParameterOf(MethodDefinition method, Instruction instruction)
    {
        var position = instruction.OpCode.Code switch
        {
            Code.Ldarg_0 => 0,
            Code.Ldarg_1 => 1,
            Code.Ldarg_2 => 2,
            Code.Ldarg_3 => 3,
            Code.Ldarg or Code.Ldarg_S => ((ParameterDefinition)instruction.Operand).Sequence,
            _ => -1,
        };
        var index = position - (method.HasThis ? 1 : 0);
        return index >= 0 && index < method.Parameters.Count ? method.Parameters[index] : null;
    }

    // Los delegados que se guardan donde dice store: todos tienen que ser legibles.
    private static MethodDefinition[]? Stored(ExternalWaitGraph graph, IEnumerable<MethodDefinition> methods,
        Func<MethodDefinition, Instruction, bool> store)
    {
        var found = new List<MethodDefinition>();
        foreach (var method in methods.Where(item => item.HasBody))
        {
            var instructions = method.Body.Instructions;
            for (var index = 0; index < instructions.Count; index++)
            {
                if (!store(method, instructions[index]))
                {
                    continue;
                }

                if (Producer(instructions, index, depth: 0) is not { } producer
                    || Delegates(graph, method, producer) is not { } delegates)
                {
                    return null;
                }

                found.AddRange(delegates);
            }
        }

        return found.Count > 0 ? [.. found] : null;
    }

    // La instrucción que dejó en la pila el valor que está depth lugares debajo del tope antes de instructions[index], leída
    // en orden lineal. Un salto en el medio (el caché de una lambda estática) no cambia la cuenta, porque cada camino deja
    // lo mismo.
    private static int? Producer(Mono.Collections.Generic.Collection<Instruction> instructions, int index, int depth)
    {
        for (var at = index - 1; at >= 0; at--)
        {
            var (pops, pushes) = StackEffect(instructions[at]);
            if (pushes is null)
            {
                return null;
            }

            depth -= pushes.Value;
            if (depth < 0)
            {
                return at;
            }

            depth += pops;
        }

        return null;
    }

    private static (int Pops, int? Pushes) StackEffect(Instruction instruction)
    {
        var opCode = instruction.OpCode;
        if (instruction.Operand is MethodReference called
            && (opCode == OpCodes.Call || opCode == OpCodes.Callvirt || opCode == OpCodes.Newobj))
        {
            var pops = called.Parameters.Count + (called.HasThis && opCode != OpCodes.Newobj ? 1 : 0);
            var pushes = opCode == OpCodes.Newobj || called.ReturnType.FullName != "System.Void" ? 1 : 0;
            return (pops, pushes);
        }

        if (opCode.StackBehaviourPop is StackBehaviour.PopAll or StackBehaviour.Varpop
            || opCode.StackBehaviourPush is StackBehaviour.Varpush)
        {
            return (0, null);
        }

        return (Count(opCode.StackBehaviourPop.ToString(), "Pop0"), Count(opCode.StackBehaviourPush.ToString(), "Push0"));
    }

    // Pop1_pop1 son dos; Popref_popi_popi, tres; Push1_push1, dos.
    private static int Count(string behaviour, string none) =>
        behaviour == none ? 0 : behaviour.Split('_').Length;

    private static int? LocalIndex(MethodDefinition method, Instruction instruction) => instruction.OpCode.Code switch
    {
        Code.Ldloc_0 => 0,
        Code.Ldloc_1 => 1,
        Code.Ldloc_2 => 2,
        Code.Ldloc_3 => 3,
        Code.Ldloc or Code.Ldloc_S => ((VariableDefinition)instruction.Operand).Index,
        _ => null,
    };

    private static int? StoredLocalIndex(MethodDefinition method, Instruction instruction) => instruction.OpCode.Code switch
    {
        Code.Stloc_0 => 0,
        Code.Stloc_1 => 1,
        Code.Stloc_2 => 2,
        Code.Stloc_3 => 3,
        Code.Stloc or Code.Stloc_S => ((VariableDefinition)instruction.Operand).Index,
        _ => null,
    };

#pragma warning disable CA1812 // Casos de control que se leen del IL, nunca se instancian.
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
        public Task NotifyAsync(CancellationToken ct) => port.SendAsync(ct);
    }

    private interface IProbeOtherService
    {
        Task NotifyAsync(CancellationToken ct);
    }

    private sealed class ProbeOtherService(ProbeHelper helper) : IProbeOtherService
    {
        public Task NotifyAsync(CancellationToken ct) => helper.NotifyAsync(ct);
    }

    private sealed class ProbeService(IUnitOfWork unitOfWork, IProbePort port, ProbeHelper helper, IProbeOtherService other,
        IMessageQueue queue, IAfterCommit afterCommit)
    {
        public Task<Result> DirectAsync(CancellationToken ct) =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await port.SendAsync(token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);

        public Task<Result> ThroughHelperAsync(CancellationToken ct) =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await helper.NotifyAsync(token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);

        public Task<Result> ThroughServiceAsync(CancellationToken ct) =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await other.NotifyAsync(token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);

        public Task<Result> MethodGroupAsync(CancellationToken ct) =>
            unitOfWork.ExecuteInTransactionAsync(WorkAsync, CommitPolicy.OnSuccess, ct);

        public Task<Result> QueueAsync(CancellationToken ct) =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await queue.SendAsync(new ProbeMessage(null), token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);

        public async Task<Result> AfterCommitAsync(CancellationToken ct)
        {
            var result = await unitOfWork.ExecuteInTransactionAsync(token =>
            {
                afterCommit.Add(cancellation => port.SendAsync(cancellation));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
            await port.SendAsync(ct);
            return result;
        }

        private async Task<Result> WorkAsync(CancellationToken ct)
        {
            await port.SendAsync(ct);
            return Result.Success();
        }
    }

    private sealed record ProbeMessage(Guid? TenantId) : IQueuedMessage;
#pragma warning restore CA1812
}
