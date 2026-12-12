using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0066 (enmienda 2026-12-08, KAN-471): todo envío encolado en el outbox declara <see cref="OutboxEnqueueOptions.DiscardAfterUtc"/>
/// no nulo. Nadie fuera de <c>Infrastructure.Messaging.Outbox</c> llama directo a <see cref="OutboxMessage.Enqueue"/>, ninguna llamada
/// a <see cref="IOutbox.Enqueue"/> omite <c>options</c> ni pasa <see langword="null"/>, y ninguna construcción o copia de
/// <see cref="OutboxEnqueueOptions"/> deja <c>DiscardAfterUtc</c> en <see langword="null"/>.
/// </summary>
public sealed class OutboxValidityArchitectureTests
{
    private const string AllowedDomainCaller = "ArquitecturaBaseMultitenant.Infrastructure.Messaging.Outbox";
    private static readonly string OutboxMessageType = typeof(OutboxMessage).FullName!;
    private static readonly string OutboxInterfaceType = typeof(IOutbox).FullName!;
    private static readonly string OutboxOptionsType = typeof(OutboxEnqueueOptions).FullName!;
    private const string NullableDateTimeType = "System.Nullable`1<System.DateTime>";

    [Fact]
    public void Every_outbox_enqueue_in_production_specifies_non_null_discard_after_utc()
    {
        Assembly[] assemblies =
        [
            typeof(OutboxMessage).Assembly,
            typeof(IOutbox).Assembly,
            Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
            Assembly.Load("ArquitecturaBaseMultitenant.Api"),
        ];

        var violations = assemblies
            .SelectMany(assembly => CollectViolations(assembly, filterType: null))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void Detector_catches_omitted_or_null_discard_after_utc_and_accepts_explicit_deadlines()
    {
        var thisAssembly = typeof(OutboxValidityArchitectureTests).Assembly;

        Assert.NotEmpty(CollectViolations(thisAssembly, typeof(OmittedOptionsProbe).FullName!));
        Assert.NotEmpty(CollectViolations(thisAssembly, typeof(ExplicitNullOptionsProbe).FullName!));
        Assert.NotEmpty(CollectViolations(thisAssembly, typeof(OmittedDiscardAfterProbe).FullName!));
        Assert.NotEmpty(CollectViolations(thisAssembly, typeof(NullDiscardWithNotBeforeProbe).FullName!));
        Assert.NotEmpty(CollectViolations(thisAssembly, typeof(OmittedContinuationDeadlineProbe).FullName!));
        Assert.NotEmpty(CollectViolations(thisAssembly, typeof(ClearedDiscardWithRecordCopyProbe).FullName!));
        Assert.NotEmpty(CollectViolations(thisAssembly, typeof(DirectDomainEnqueueProbe).FullName!));

        Assert.Empty(CollectViolations(thisAssembly, typeof(ValidExplicitDiscardProbe).FullName!));
        Assert.Empty(CollectViolations(thisAssembly, typeof(ValidScheduledDiscardProbe).FullName!));
        Assert.Empty(CollectViolations(thisAssembly, typeof(ValidContinuationDeadlineProbe).FullName!));
    }

    private static List<string> CollectViolations(Assembly assembly, string? filterType)
    {
        using var resolver = CallSites.CreateResolver(assembly);
        using var module = ModuleDefinition.ReadModule(assembly.Location, new ReaderParameters { AssemblyResolver = resolver });

        var violations = new List<string>();
        foreach (var type in module.GetTypes())
        {
            var outermost = Outermost(type);
            if (filterType is not null)
            {
                if (!IsTypeOrNestedInside(type, filterType))
                {
                    continue;
                }
            }
            else if (IsGeneratedType(outermost))
            {
                continue;
            }

            var ownerLabel = filterType ?? outermost.FullName;
            foreach (var method in type.Methods.Where(candidate => candidate.HasBody))
            {
                InspectMethod(ownerLabel, method, violations);
            }
        }

        return violations;
    }

    private static bool IsTypeOrNestedInside(TypeDefinition type, string reflectionFullName)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            if (current.FullName.Replace('/', '+') == reflectionFullName)
            {
                return true;
            }
        }

        return false;
    }

    private static void InspectMethod(string ownerName, MethodDefinition method, List<string> violations)
    {
        var instructions = method.Body.Instructions;
        HashSet<Instruction>? jumpTargets = null;

        for (var index = 0; index < instructions.Count; index++)
        {
            var instruction = instructions[index];
            if (instruction.Operand is not MethodReference called)
            {
                continue;
            }

            var declaringType = called.DeclaringType.FullName;

            if (declaringType == OutboxMessageType && called.Name == nameof(OutboxMessage.Enqueue))
            {
                if (ownerName != AllowedDomainCaller &&
                    !(method.DeclaringType.FullName == OutboxMessageType && method.Name == nameof(OutboxMessage.ContinueWith)))
                {
                    violations.Add($"{ownerName}.{method.Name}: llama directo a OutboxMessage.Enqueue fuera de Outbox.");
                }

                // Firma: (channel, encryptedPayload, nowUtc, userId, orderingKey, priority, discardAfterUtc, tenantId, notBeforeUtc)
                if (IsNullOrAmbiguousNullableDateTime(method.Body, index, totalPoppedArgs: 9, targetArgOneBased: 7, ref jumpTargets))
                {
                    violations.Add($"{ownerName}.{method.Name}: OutboxMessage.Enqueue sin DiscardAfterUtc garantizado.");
                }
            }
            else if ((declaringType == OutboxInterfaceType || declaringType == AllowedDomainCaller)
                && called.Name == nameof(IOutbox.Enqueue))
            {
                // Firma de instancia: (this, channel, payload, userId, options)
                if (IsNullOrAmbiguousReferenceArg(method.Body, index, totalPoppedArgs: 5, targetArgOneBased: 5, ref jumpTargets))
                {
                    violations.Add($"{ownerName}.{method.Name}: IOutbox.Enqueue sin OutboxEnqueueOptions.");
                }
            }
            else if (instruction.OpCode == OpCodes.Newobj && declaringType == OutboxOptionsType && called.Parameters.Count > 1)
            {
                var deadline = called.Resolve().Parameters.Single(parameter => parameter.Name == nameof(OutboxEnqueueOptions.DiscardAfterUtc));
                if (IsNullOrAmbiguousNullableDateTime(method.Body, index, called.Parameters.Count, deadline.Index + 1, ref jumpTargets))
                {
                    violations.Add($"{ownerName}.{method.Name}: new OutboxEnqueueOptions sin DiscardAfterUtc.");
                }
            }
            else if (declaringType == OutboxOptionsType && called.Name == "set_DiscardAfterUtc")
            {
                // Firma de instancia: (this, value)
                if (IsNullOrAmbiguousNullableDateTime(method.Body, index, totalPoppedArgs: 2, targetArgOneBased: 2, ref jumpTargets))
                {
                    violations.Add($"{ownerName}.{method.Name}: OutboxEnqueueOptions.DiscardAfterUtc asignado a null.");
                }
            }
        }
    }

    private static bool IsNullOrAmbiguousReferenceArg(
        Mono.Cecil.Cil.MethodBody body,
        int callIndex,
        int totalPoppedArgs,
        int targetArgOneBased,
        ref HashSet<Instruction>? jumpTargets)
    {
        jumpTargets ??= JumpTargets(body);
        if (TryFindArgumentRoot(body.Instructions, callIndex, totalPoppedArgs, targetArgOneBased, jumpTargets) is not { } argIndex)
        {
            return true;
        }

        var root = body.Instructions[argIndex];
        if (root.OpCode == OpCodes.Ldnull)
        {
            return true;
        }

        if (TryGetLoadedLocalIndex(root, body, out var localIndex))
        {
            return IsLocalInitializedToNullBefore(body, argIndex, localIndex);
        }

        return false;
    }

    private static bool IsNullOrAmbiguousNullableDateTime(
        Mono.Cecil.Cil.MethodBody body,
        int callIndex,
        int totalPoppedArgs,
        int targetArgOneBased,
        ref HashSet<Instruction>? jumpTargets)
    {
        jumpTargets ??= JumpTargets(body);
        if (TryFindArgumentRoot(body.Instructions, callIndex, totalPoppedArgs, targetArgOneBased, jumpTargets) is not { } argIndex)
        {
            return true;
        }

        var root = body.Instructions[argIndex];
        if (TryGetLoadedLocalIndex(root, body, out var localIndex))
        {
            return IsLocalDefaultNullableDateTimeBefore(body, argIndex, localIndex);
        }

        return false;
    }

    private static int? TryFindArgumentRoot(
        Mono.Collections.Generic.Collection<Instruction> instructions,
        int callIndex,
        int totalPoppedArgs,
        int targetArgOneBased,
        HashSet<Instruction> jumpTargets)
    {
        var pending = totalPoppedArgs - targetArgOneBased + 1;
        for (var index = callIndex - 1; index >= 0; index--)
        {
            if (jumpTargets.Contains(instructions[index + 1]))
            {
                return null;
            }

            var instruction = instructions[index];
            if (instruction.OpCode == OpCodes.Nop)
            {
                continue;
            }

            if (!TryGetStackDelta(instruction, out var pops, out var pushes))
            {
                return null;
            }

            if (pushes > 0 && pending <= pushes)
            {
                return index;
            }

            pending = pending - pushes + pops;
        }

        return null;
    }

    private static bool IsLocalInitializedToNullBefore(Mono.Cecil.Cil.MethodBody body, int loadIndex, int localIndex)
    {
        for (var index = loadIndex - 1; index >= 0; index--)
        {
            var instruction = body.Instructions[index];
            if (TryGetStoredLocalIndex(instruction, body, out var stored) && stored == localIndex)
            {
                var prev = PreviousNonNop(body.Instructions, index - 1);
                return prev >= 0 && body.Instructions[prev].OpCode == OpCodes.Ldnull;
            }
        }

        return false;
    }

    private static bool IsLocalDefaultNullableDateTimeBefore(Mono.Cecil.Cil.MethodBody body, int loadIndex, int localIndex)
    {
        for (var index = loadIndex - 1; index >= 0; index--)
        {
            var instruction = body.Instructions[index];
            if (TryGetStoredLocalIndex(instruction, body, out var stored) && stored == localIndex)
            {
                return false;
            }

            if (instruction.OpCode == OpCodes.Initobj
                && instruction.Operand is TypeReference initType
                && initType.FullName == NullableDateTimeType)
            {
                var prev = PreviousNonNop(body.Instructions, index - 1);
                if (prev >= 0 && TryGetLoadedLocalAddressIndex(body.Instructions[prev], body, out var addrLocal) && addrLocal == localIndex)
                {
                    return true;
                }
            }

            if (instruction.Operand is MethodReference { Name: ".ctor" } ctor
                && ctor.DeclaringType.FullName == NullableDateTimeType)
            {
                var prev = PreviousNonNop(body.Instructions, index - 1);
                while (prev >= 0)
                {
                    if (TryGetLoadedLocalAddressIndex(body.Instructions[prev], body, out var addrLocal) && addrLocal == localIndex)
                    {
                        return false;
                    }

                    if (body.Instructions[prev].OpCode.FlowControl != FlowControl.Next)
                    {
                        break;
                    }

                    prev--;
                }
            }
        }

        return false;
    }

    private static int PreviousNonNop(Mono.Collections.Generic.Collection<Instruction> instructions, int from)
    {
        for (var index = from; index >= 0; index--)
        {
            if (instructions[index].OpCode != OpCodes.Nop)
            {
                return index;
            }
        }

        return -1;
    }

    private static bool TryGetLoadedLocalIndex(Instruction instruction, Mono.Cecil.Cil.MethodBody body, out int localIndex)
    {
        switch (instruction.OpCode.Code)
        {
            case Code.Ldloc_0: localIndex = 0; return true;
            case Code.Ldloc_1: localIndex = 1; return true;
            case Code.Ldloc_2: localIndex = 2; return true;
            case Code.Ldloc_3: localIndex = 3; return true;
            case Code.Ldloc_S:
            case Code.Ldloc:
                localIndex = ((VariableDefinition)instruction.Operand).Index;
                return true;
            default:
                _ = body;
                localIndex = -1;
                return false;
        }
    }

    private static bool TryGetLoadedLocalAddressIndex(Instruction instruction, Mono.Cecil.Cil.MethodBody body, out int localIndex)
    {
        if (instruction.OpCode.Code is Code.Ldloca_S or Code.Ldloca)
        {
            localIndex = ((VariableDefinition)instruction.Operand).Index;
            return true;
        }

        _ = body;
        localIndex = -1;
        return false;
    }

    private static bool TryGetStoredLocalIndex(Instruction instruction, Mono.Cecil.Cil.MethodBody body, out int localIndex)
    {
        switch (instruction.OpCode.Code)
        {
            case Code.Stloc_0: localIndex = 0; return true;
            case Code.Stloc_1: localIndex = 1; return true;
            case Code.Stloc_2: localIndex = 2; return true;
            case Code.Stloc_3: localIndex = 3; return true;
            case Code.Stloc_S:
            case Code.Stloc:
                localIndex = ((VariableDefinition)instruction.Operand).Index;
                return true;
            default:
                _ = body;
                localIndex = -1;
                return false;
        }
    }

    private static bool TryGetStackDelta(Instruction instruction, out int pops, out int pushes)
    {
        if (instruction.OpCode.Code == Code.Newobj && instruction.Operand is MethodReference ctor)
        {
            pops = ctor.Parameters.Count;
            pushes = 1;
            return true;
        }

        if (instruction.OpCode.Code is Code.Call or Code.Callvirt && instruction.Operand is MethodReference called)
        {
            pops = called.Parameters.Count + (called.HasThis ? 1 : 0);
            pushes = called.ReturnType.FullName == "System.Void" ? 0 : 1;
            return true;
        }

        pops = instruction.OpCode.StackBehaviourPop switch
        {
            StackBehaviour.Pop0 => 0,
            StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref => 1,
            StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi
                or StackBehaviour.Popi_popi8 or StackBehaviour.Popi_popr4 or StackBehaviour.Popi_popr8
                or StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi => 2,
            StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi
                or StackBehaviour.Popref_popi_popi8 or StackBehaviour.Popref_popi_popr4
                or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref => 3,
            _ => -1,
        };

        pushes = instruction.OpCode.StackBehaviourPush switch
        {
            StackBehaviour.Push0 => 0,
            StackBehaviour.Push1 or StackBehaviour.Pushi or StackBehaviour.Pushi8
                or StackBehaviour.Pushr4 or StackBehaviour.Pushr8 or StackBehaviour.Pushref => 1,
            StackBehaviour.Push1_push1 => 2,
            _ => -1,
        };

        return pops >= 0 && pushes >= 0;
    }

    private static HashSet<Instruction> JumpTargets(Mono.Cecil.Cil.MethodBody body)
    {
        var targets = new HashSet<Instruction>();
        foreach (var instruction in body.Instructions)
        {
            if (instruction.Operand is Instruction target)
            {
                targets.Add(target);
            }
            else if (instruction.Operand is Instruction[] switchTargets)
            {
                targets.UnionWith(switchTargets);
            }
        }

        foreach (var handler in body.ExceptionHandlers)
        {
            targets.Add(handler.HandlerStart);
            if (handler.FilterStart is { } filterStart)
            {
                targets.Add(filterStart);
            }
        }

        return targets;
    }

    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        return type;
    }

    private static bool IsGeneratedType(TypeDefinition type) =>
        type.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName == typeof(System.CodeDom.Compiler.GeneratedCodeAttribute).FullName);

#pragma warning disable CA1812 // Sondas de IL para el control negativo y positivo del detector.
    private static class OmittedOptionsProbe
    {
        internal static Guid Send(IOutbox outbox) => outbox.Enqueue("email", "payload");
    }

    private static class ExplicitNullOptionsProbe
    {
        internal static Guid Send(IOutbox outbox, Guid userId) => outbox.Enqueue("email", "payload", userId, null);
    }

    private static class OmittedDiscardAfterProbe
    {
        internal static Guid Send(IOutbox outbox) =>
            outbox.Enqueue("email", "payload", options: new OutboxEnqueueOptions(Priority: OutboxPriority.Reply));
    }

    private static class NullDiscardWithNotBeforeProbe
    {
        internal static Guid Send(IOutbox outbox, DateTime futureUtc) =>
            outbox.Enqueue("whatsapp", "payload", options: new OutboxEnqueueOptions(DiscardAfterUtc: null, NotBeforeUtc: futureUtc));
    }

    private static class OmittedContinuationDeadlineProbe
    {
        internal static Guid Send(IOutbox outbox, Guid previous) =>
            outbox.Enqueue("whatsapp", "payload", options: new OutboxEnqueueOptions(ContinuationOf: previous));
    }

    private static class ClearedDiscardWithRecordCopyProbe
    {
        internal static OutboxEnqueueOptions Clear(DateTime deadlineUtc) =>
            new OutboxEnqueueOptions(DiscardAfterUtc: deadlineUtc) with { DiscardAfterUtc = null };
    }

    private static class DirectDomainEnqueueProbe
    {
        internal static OutboxMessage Create(DateTime nowUtc) =>
            OutboxMessage.Enqueue("email", "encrypted", nowUtc);
    }

    private static class ValidExplicitDiscardProbe
    {
        internal static Guid Send(IOutbox outbox, DateTime deadlineUtc) =>
            outbox.Enqueue("email", "payload", options: new OutboxEnqueueOptions(DiscardAfterUtc: deadlineUtc));
    }

    private static class ValidScheduledDiscardProbe
    {
        internal static Guid Send(IOutbox outbox, DateTime deadlineUtc, DateTime notBeforeUtc) =>
            outbox.Enqueue("whatsapp", "payload", options: new OutboxEnqueueOptions(
                Destination: "num|+54911",
                Priority: OutboxPriority.Notice,
                DiscardAfterUtc: deadlineUtc,
                NotBeforeUtc: notBeforeUtc));
    }

    private static class ValidContinuationDeadlineProbe
    {
        internal static Guid Send(IOutbox outbox, Guid previous, DateTime deadlineUtc) =>
            outbox.Enqueue("whatsapp", "payload", options: new OutboxEnqueueOptions(DiscardAfterUtc: deadlineUtc, ContinuationOf: previous));
    }
#pragma warning restore CA1812
}
