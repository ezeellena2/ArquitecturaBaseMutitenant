using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Support;

/// <summary>
/// Calcula cuántas llamadas a una operación objetivo pueden ejecutarse a lo largo de un mismo camino de un método,
/// recorriendo los métodos propios que invoca, sus funciones locales, sus lambdas y sus máquinas de estados (async,
/// iteradores e iteradores async). Topado en 2 («dos o más») para detectar secuencias, bucles, recursión (también la
/// async y la mutua) o reintentos en <c>catch</c>/<c>finally</c>, sin marcar ramas mutuamente excluyentes que retornan
/// tras una única llamada. Una lambda que se pasa a un operador que la invoca varias veces (LINQ, <c>Parallel</c>,
/// <c>List&lt;T&gt;.ForEach</c>, <c>Array.ForEach</c>) cuenta como un bucle.
/// <para>
/// Una vuelta a un método que todavía se está recorriendo (recursión) vale, en una segunda pasada, lo que ese método
/// dio en la primera: así una recursión que comparte camino con una llamada objetivo cuenta como «más de una», y una
/// que retorna antes de llegar a la única llamada no.
/// </para>
/// <para>
/// Límites conocidos: no sigue las llamadas por interfaz (otro servicio), por un método virtual a su redefinición, ni
/// la invocación de un delegado recibido o guardado (una lambda creada fuera de un bucle e invocada adentro cuenta
/// una vez). En un iterador, sync o async, cada <c>yield</c> corta el camino: cuenta lo que corre en cada
/// <c>MoveNext</c>, así que dos llamadas separadas por un <c>yield</c> cuentan una. Un <c>finally</c> sigue hacia
/// todas las salidas de su bloque sin recordar por cuál entró: un <c>return</c> dentro de un <c>using</c> seguido de
/// otra llamada después del bloque cuenta dos (falso rojo).
/// </para>
/// </summary>
internal static class MethodCallReachability
{
    private const int NoCycle = int.MaxValue;

    public static IReadOnlyDictionary<MethodInfo, int> MaxTargetCallsPerExecution(
        Assembly assembly,
        IEnumerable<MethodInfo> entryMethods,
        Func<string, string, bool> isTargetCall)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(entryMethods);
        ArgumentNullException.ThrowIfNull(isTargetCall);

        using var resolver = CallSites.CreateResolver(assembly);
        using var module = ModuleDefinition.ReadModule(assembly.Location, new ReaderParameters { AssemblyResolver = resolver });
        var scanner = new Scanner(module, isTargetCall);
        var results = new Dictionary<MethodInfo, int>();

        foreach (var entry in entryMethods)
        {
            if (module.LookupToken(entry.MetadataToken) is not MethodDefinition definition)
            {
                throw new InvalidOperationException($"Could not locate metadata token for {entry.DeclaringType?.FullName}.{entry.Name}.");
            }

            results[entry] = scanner.Compute(definition);
        }

        return results;
    }

    private sealed class Scanner(ModuleDefinition module, Func<string, string, bool> isTargetCall)
    {
        private readonly Dictionary<MethodDefinition, int> _memo = [];

        // Los cuerpos en curso (el MoveNext de una máquina de estados, no su método de arranque) y su profundidad.
        private readonly Dictionary<MethodDefinition, int> _activeDepth = [];
        private readonly List<bool> _reentered = [];

        // Lo que vale una vuelta a un cuerpo en curso: nada en la primera pasada, su primer resultado en la segunda.
        private readonly Dictionary<MethodDefinition, int> _provisional = [];

        public int Compute(MethodDefinition method) => Visit(method).Cost;

        // Low es la profundidad del cuerpo en curso más externo al que vuelve este recorrido: si es la de un llamador
        // que todavía no terminó, el resultado es provisorio y no se memoriza; ese llamador lo vuelve a calcular.
        private (int Cost, int Low) Visit(MethodDefinition method)
        {
            var body = CallSites.StateMachineMoveNext(method) ?? method;
            if (_memo.TryGetValue(body, out var cached))
            {
                return (cached, NoCycle);
            }

            if (_activeDepth.TryGetValue(body, out var activeDepth))
            {
                _reentered[activeDepth] = true;
                return (_provisional.GetValueOrDefault(body), activeDepth);
            }

            if (!body.HasBody || body.Body.Instructions.Count == 0)
            {
                _memo[body] = 0;
                return (0, NoCycle);
            }

            var depth = _activeDepth.Count;
            _activeDepth[body] = depth;
            _reentered.Add(false);
            try
            {
                var (cost, low) = AnalyzeBody(body);
                if (_reentered[depth] && cost > 0)
                {
                    _provisional[body] = cost;
                    (cost, low) = AnalyzeBody(body);
                    _provisional.Remove(body);
                }

                if (low < depth)
                {
                    return (cost, low);
                }

                _memo[body] = cost;
                return (cost, NoCycle);
            }
            finally
            {
                _activeDepth.Remove(body);
                _reentered.RemoveAt(depth);
            }
        }

        private (int Cost, int Low) AnalyzeBody(MethodDefinition method)
        {
            var low = NoCycle;
            var instructions = method.Body.Instructions;
            var count = instructions.Count;
            var indexOf = new Dictionary<Instruction, int>(count);
            for (var index = 0; index < count; index++)
            {
                indexOf[instructions[index]] = index;
            }

            var stepCost = new int[count];
            for (var index = 0; index < count; index++)
            {
                var instruction = instructions[index];
                if (instruction.Operand is not MethodReference reference)
                {
                    continue;
                }

                if (instruction.OpCode == OpCodes.Ldftn || instruction.OpCode == OpCodes.Ldvirtftn)
                {
                    if (reference.DeclaringType.Scope == module && reference.Resolve() is { } lambda)
                    {
                        var (lambdaCost, lambdaLow) = Visit(lambda);
                        low = Math.Min(low, lambdaLow);
                        stepCost[index] = lambdaCost >= 1 && IsPassedToMultiInvocationOperator(instructions, index)
                            ? 2
                            : lambdaCost;
                    }

                    continue;
                }

                if (instruction.OpCode.Code is not (Code.Call or Code.Callvirt or Code.Newobj))
                {
                    continue;
                }

                if (isTargetCall(reference.DeclaringType.FullName, reference.Name))
                {
                    stepCost[index] = 1;
                    continue;
                }

                if (reference.DeclaringType.Scope == module
                    && !IsCompilerStateMachineBuilder(reference.DeclaringType)
                    && reference.Resolve() is { } callee
                    && !callee.DeclaringType.IsInterface)
                {
                    var (calleeCost, calleeLow) = Visit(callee);
                    low = Math.Min(low, calleeLow);
                    stepCost[index] = calleeCost;
                }
            }

            var edges = BuildControlFlowEdges(method.Body, indexOf);
            return (MaxPathCost(stepCost, edges), low);
        }

        private static List<int>[] BuildControlFlowEdges(Mono.Cecil.Cil.MethodBody body, Dictionary<Instruction, int> indexOf)
        {
            var instructions = body.Instructions;
            var count = instructions.Count;
            var edges = new List<int>[count];
            for (var index = 0; index < count; index++)
            {
                edges[index] = [];
            }

            var finallyContinuations = new Dictionary<int, HashSet<int>>();
            foreach (var handler in body.ExceptionHandlers)
            {
                if (handler.HandlerType != ExceptionHandlerType.Finally)
                {
                    continue;
                }

                var tryStart = indexOf[handler.TryStart];
                var tryEnd = RangeEnd(handler.TryEnd, indexOf, count);
                var handlerStart = indexOf[handler.HandlerStart];
                for (var index = tryStart; index < tryEnd; index++)
                {
                    if (instructions[index].OpCode.Code is Code.Leave or Code.Leave_S
                        && instructions[index].Operand is Instruction leaveTarget)
                    {
                        var targetIndex = indexOf[leaveTarget];
                        if (targetIndex < tryStart || targetIndex >= tryEnd)
                        {
                            if (!finallyContinuations.TryGetValue(handlerStart, out var targets))
                            {
                                targets = [];
                                finallyContinuations[handlerStart] = targets;
                            }

                            targets.Add(targetIndex);
                        }
                    }
                }
            }

            for (var index = 0; index < count; index++)
            {
                var instruction = instructions[index];
                switch (instruction.OpCode.FlowControl)
                {
                    case FlowControl.Branch:
                        if (instruction.Operand is Instruction branchTarget)
                        {
                            var targetIndex = indexOf[branchTarget];
                            var enclosingFinally = EnclosingFinallyHandlerStart(body, indexOf, count, index, targetIndex);
                            AddEdge(edges[index], enclosingFinally ?? targetIndex);
                        }

                        break;

                    case FlowControl.Cond_Branch:
                        if (index + 1 < count)
                        {
                            AddEdge(edges[index], index + 1);
                        }

                        if (instruction.Operand is Instruction conditionalTarget)
                        {
                            AddEdge(edges[index], indexOf[conditionalTarget]);
                        }
                        else if (instruction.Operand is Instruction[] switchTargets)
                        {
                            foreach (var switchTarget in switchTargets)
                            {
                                AddEdge(edges[index], indexOf[switchTarget]);
                            }
                        }

                        break;

                    case FlowControl.Return:
                    case FlowControl.Throw:
                        if (instruction.OpCode == OpCodes.Endfinally)
                        {
                            foreach (var handler in body.ExceptionHandlers)
                            {
                                if (handler.HandlerType == ExceptionHandlerType.Finally
                                    && index >= indexOf[handler.HandlerStart]
                                    && index < RangeEnd(handler.HandlerEnd, indexOf, count)
                                    && finallyContinuations.TryGetValue(indexOf[handler.HandlerStart], out var continuations))
                                {
                                    foreach (var continuation in continuations)
                                    {
                                        AddEdge(edges[index], continuation);
                                    }
                                }
                            }
                        }

                        break;

                    default:
                        if (index + 1 < count)
                        {
                            AddEdge(edges[index], index + 1);
                        }

                        break;
                }

                if (instruction.OpCode.FlowControl is FlowControl.Call or FlowControl.Throw)
                {
                    foreach (var handler in body.ExceptionHandlers)
                    {
                        var tryStart = indexOf[handler.TryStart];
                        var tryEnd = RangeEnd(handler.TryEnd, indexOf, count);
                        if (index >= tryStart && index < tryEnd)
                        {
                            AddEdge(edges[index], indexOf[handler.FilterStart ?? handler.HandlerStart]);
                            AddEdge(edges[index], indexOf[handler.HandlerStart]);
                        }
                    }
                }
            }

            return edges;
        }

        private static int? EnclosingFinallyHandlerStart(
            Mono.Cecil.Cil.MethodBody body,
            Dictionary<Instruction, int> indexOf,
            int count,
            int instructionIndex,
            int leaveTargetIndex)
        {
            foreach (var handler in body.ExceptionHandlers)
            {
                if (handler.HandlerType != ExceptionHandlerType.Finally)
                {
                    continue;
                }

                var tryStart = indexOf[handler.TryStart];
                var tryEnd = RangeEnd(handler.TryEnd, indexOf, count);
                if (instructionIndex >= tryStart && instructionIndex < tryEnd
                    && (leaveTargetIndex < tryStart || leaveTargetIndex >= tryEnd))
                {
                    return indexOf[handler.HandlerStart];
                }
            }

            return null;
        }

        private static int RangeEnd(Instruction? boundary, Dictionary<Instruction, int> indexOf, int count) =>
            boundary is null ? count : indexOf[boundary];

        private static void AddEdge(List<int> list, int target)
        {
            if (!list.Contains(target))
            {
                list.Add(target);
            }
        }

        private static int MaxPathCost(int[] stepCost, List<int>[] edges)
        {
            var visited = new bool[stepCost.Length, 3];
            var queue = new Queue<(int Index, int Cost)>();
            var initial = Math.Min(2, stepCost[0]);
            visited[0, initial] = true;
            queue.Enqueue((0, initial));
            var max = initial;

            while (queue.Count > 0)
            {
                var (current, cost) = queue.Dequeue();
                if (cost >= 2)
                {
                    return 2;
                }

                foreach (var next in edges[current])
                {
                    var nextCost = Math.Min(2, cost + stepCost[next]);
                    if (nextCost > max)
                    {
                        max = nextCost;
                    }

                    if (nextCost >= 2)
                    {
                        return 2;
                    }

                    if (!visited[next, nextCost])
                    {
                        visited[next, nextCost] = true;
                        queue.Enqueue((next, nextCost));
                    }
                }
            }

            return max;
        }

        private static bool IsPassedToMultiInvocationOperator(
            Mono.Collections.Generic.Collection<Instruction> instructions,
            int ldftnIndex)
        {
            for (var lookahead = ldftnIndex + 1; lookahead < Math.Min(instructions.Count, ldftnIndex + 6); lookahead++)
            {
                if (instructions[lookahead].OpCode.Code is Code.Call or Code.Callvirt
                    && instructions[lookahead].Operand is MethodReference consumer
                    && IsMultiInvocationOperator(consumer))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMultiInvocationOperator(MethodReference consumer) =>
            consumer.DeclaringType.FullName is "System.Linq.Enumerable" or "System.Threading.Tasks.Parallel"
            || consumer.Name == "ForEach"
                && consumer.DeclaringType.GetElementType().FullName is "System.Collections.Generic.List`1" or "System.Array";

        private static bool IsCompilerStateMachineBuilder(TypeReference declaringType) =>
            declaringType.FullName.StartsWith("System.Runtime.CompilerServices.Async", StringComparison.Ordinal);
    }
}
