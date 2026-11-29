using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Support;

/// <summary>
/// Las llamadas, los tipos nombrados y los literales de texto de un ensamblado, leídos del IL con Mono.Cecil y agrupados
/// por el tipo de nivel superior que los hace. NetArchTest mira dependencias de tipos, no llamadas, y un escaneo de
/// fuentes se confunde con los comentarios. El IL tampoco está libre de ellos: un generador de código fuente puede
/// embeber la documentación XML como literales (el de OpenAPI copia la de los tipos públicos de Api, Application e
/// Infrastructure), y un <c>///</c> que nombrara un lock contaría como un lock. Por eso se saltean los tipos que emite un
/// generador.
/// </summary>
internal static class CallSites
{
    private static readonly HashSet<string> StateMachineAttributes = new(StringComparer.Ordinal)
    {
        typeof(AsyncStateMachineAttribute).FullName!,
        typeof(AsyncIteratorStateMachineAttribute).FullName!,
        typeof(IteratorStateMachineAttribute).FullName!,
    };

    // Un módulo de Cecil por ensamblado para leer las fábricas de registro: el contenedor tiene decenas y leer el
    // ensamblado entero por cada una multiplicaba el costo. Se lee en memoria (no deja el archivo tomado) y se usa de a
    // un hilo, porque Cecil completa lo que lee recién cuando se lo pide.
    private static readonly ConcurrentDictionary<Assembly, Lazy<ModuleDefinition>> FactoryModules = new();

    public sealed record Call(
        string Owner,
        string DeclaringType,
        string Method,
        int ParameterCount = 0,
        string OwnerMethod = "",
        IReadOnlyList<string>? GenericArguments = null,
        IReadOnlyList<string>? ConstantStringListArgument = null);

    public sealed record Literal(string Owner, string Value);

    /// <summary>Un tipo que nombra una instrucción de <paramref name="Owner"/>.</summary>
    public sealed record TypeUse(string Owner, string Type);

    public static IReadOnlyList<Call> Calls(Assembly assembly) =>
        ReadMethods(assembly, (owner, method) =>
        {
            var instructions = method.Body.Instructions;
            var results = new List<Call>();
            HashSet<Instruction>? jumpTargets = null;
            for (var index = 0; index < instructions.Count; index++)
            {
                if (instructions[index].Operand is not MethodReference called)
                {
                    continue;
                }

                results.Add(new Call(
                    owner,
                    called.DeclaringType.FullName,
                    called.Name,
                    called.Parameters.Count,
                    method.Name,
                    called is GenericInstanceMethod generic
                        ? [.. generic.GenericArguments.Select(argument => argument.FullName)]
                        : [],
                    called.Parameters.Count >= 1
                        ? TryReadLastConstantStringCollection(instructions, index, jumpTargets ??= JumpTargets(method.Body))
                        : null));
            }

            return results;
        });

    /// <summary>
    /// El cuerpo que corre de verdad un método con máquina de estados (async, iterador o iterador async): el
    /// <c>MoveNext</c> del tipo que genera el compilador. El método que se llama solo la arranca.
    /// </summary>
    internal static MethodDefinition? StateMachineMoveNext(MethodDefinition method)
    {
        ArgumentNullException.ThrowIfNull(method);

        var attribute = method.CustomAttributes.FirstOrDefault(candidate =>
            candidate.AttributeType.FullName is { } name && StateMachineAttributes.Contains(name));
        if (attribute?.ConstructorArguments is not [{ Value: TypeReference stateMachineRef }])
        {
            return null;
        }

        return stateMachineRef.Resolve()?.Methods
            .FirstOrDefault(candidate => candidate.Name == "MoveNext" && candidate.Parameters.Count == 0);
    }

    public static IReadOnlyList<Literal> Literals(Assembly assembly) =>
        Read<Literal>(assembly, (owner, instruction) => instruction.Operand is string value ? [new Literal(owner, value)] : []);

    /// <summary>
    /// Cada tipo que nombra una instrucción: el que declara el método o el campo que usa, los de su firma, los argumentos
    /// genéricos de la llamada y del tipo, y el operando de un typeof, un cast o un new[]. Así aparece quien construye,
    /// resuelve o llama a una clase aunque la nombre solo como argumento genérico (<c>AddScoped&lt;IX, X&gt;()</c>).
    /// </summary>
    public static IReadOnlyList<TypeUse> TypeUses(Assembly assembly) =>
        Read<TypeUse>(assembly, (owner, instruction) => NamedBy(instruction.Operand)
            .Distinct(StringComparer.Ordinal)
            .Select(type => new TypeUse(owner, type)));

    /// <summary>
    /// Las llamadas a <paramref name="methods"/> que pueden terminar en un tipo que hereda de <paramref name="baseType"/>:
    /// las que Cecil resuelve a un método que declara <paramref name="baseType"/> o un tipo que hereda de él, y las que
    /// resuelve a un método de una interfaz. El nombre del tipo que figura en la llamada no alcanza: un contexto propio
    /// puede llamarse de cualquier forma y esconder o redefinir el método. Si Cecil no puede resolver una llamada
    /// candidata, lanza: la regla no puede decidir y no tiene que pasar callada.
    /// </summary>
    public static IReadOnlyList<Call> CallsThatCanReach(Assembly assembly, Type baseType, IReadOnlyCollection<string> methods)
    {
        ArgumentNullException.ThrowIfNull(baseType);
        ArgumentNullException.ThrowIfNull(methods);

        return ReadMethods(assembly, (owner, method) => method.Body.Instructions
            .Where(instruction => instruction.Operand is MethodReference)
            .Select(instruction => (MethodReference)instruction.Operand)
            .Where(called => methods.Contains(called.Name, StringComparer.Ordinal) && CanReach(called, baseType.FullName!))
            .Select(called => new Call(owner, called.DeclaringType.FullName, called.Name, called.Parameters.Count, method.Name)));
    }

    /// <summary>
    /// Los tipos concretos que construye, resuelve o devuelve una lambda de registro (<c>ImplementationFactory</c>),
    /// leídos de su firma y de su IL: los de un <c>new</c>, lo que devuelve cada llamada, sus argumentos genéricos y el
    /// operando de un <c>typeof</c>. Permite controlar también los helpers registrados con delegado. Un delegado sin IL
    /// que leer (un método dinámico, como el de una expresión compilada) lanza: la regla no puede decidir qué arma.
    /// </summary>
    public static IReadOnlyList<Type> FactoryTargetTypes(MethodInfo factoryMethod, params Assembly[] lookupAssemblies)
    {
        ArgumentNullException.ThrowIfNull(factoryMethod);

        var names = new HashSet<string>(StringComparer.Ordinal);
        if (factoryMethod.ReturnType.FullName is { } returnName)
        {
            names.Add(returnName);
        }

        var assembly = factoryMethod.Module.Assembly;
        var definition = ReadableFactory(factoryMethod, assembly);
        lock (definition.Module)
        {
            foreach (var instruction in definition.Body.Instructions)
            {
                foreach (var name in FactoryTypeNames(instruction))
                {
                    names.Add(name);
                }
            }
        }

        Assembly[] assemblies = [assembly, .. lookupAssemblies];
        return
        [
            .. names
                .SelectMany(name => assemblies.Select(candidate => candidate.GetType(NormalizeReflectionName(name))))
                .OfType<Type>()
                .Where(type => type is { IsClass: true, IsAbstract: false } && type != typeof(object))
                .Distinct(),
        ];
    }

    private static MethodDefinition ReadableFactory(MethodInfo factoryMethod, Assembly assembly)
    {
        var describe = $"{factoryMethod.DeclaringType?.FullName ?? "(dynamic)"}.{factoryMethod.Name}";
        if (factoryMethod is System.Reflection.Emit.DynamicMethod || assembly.IsDynamic || string.IsNullOrEmpty(assembly.Location))
        {
            throw new InvalidOperationException(
                $"The registration factory {describe} has no readable IL (a dynamic method or an in-memory assembly): "
                + "register the helper by its type, or with a lambda written in code.");
        }

        var module = FactoryModules.GetOrAdd(assembly, static key => new Lazy<ModuleDefinition>(() =>
            ModuleDefinition.ReadModule(key.Location, new ReaderParameters
            {
                AssemblyResolver = CreateResolver(key),
                InMemory = true,
            }))).Value;

        lock (module)
        {
            return module.LookupToken(factoryMethod.MetadataToken) is MethodDefinition { HasBody: true } definition
                ? definition
                : throw new InvalidOperationException(
                    $"The registration factory {describe} has no IL body in {assembly.GetName().Name}: "
                    + "register the helper by its type, or with a lambda written in code.");
        }
    }

    private static IEnumerable<string> FactoryTypeNames(Instruction instruction) => instruction switch
    {
        { Operand: MethodReference ctor } when instruction.OpCode == OpCodes.Newobj => Expand(ctor.DeclaringType),
        { Operand: MethodReference called } =>
        [
            .. Expand(called.ReturnType),
            .. called is GenericInstanceMethod generic ? generic.GenericArguments.SelectMany(Expand) : [],
        ],
        { Operand: TypeReference token } when instruction.OpCode == OpCodes.Ldtoken => Expand(token),
        _ => [],
    };

    internal static DefaultAssemblyResolver CreateResolver(Assembly assembly)
    {
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(assembly.Location));
        return resolver;
    }

    private static string NormalizeReflectionName(string cecilFullName) =>
        cecilFullName.Replace('/', '+');

    // Se pasa todo a texto antes de soltar el módulo: Cecil lee algunas cosas recién cuando se las pide, y resuelve las
    // referencias con el resolver, que busca las dependencias (EF Core, Identity) al lado del ensamblado.
    private static List<T> Read<T>(Assembly assembly, Func<string, Instruction, IEnumerable<T>> select) =>
        ReadMethods(assembly, (owner, method) => method.Body.Instructions
            .SelectMany(instruction => select(owner, instruction)));

    private static List<T> ReadMethods<T>(Assembly assembly, Func<string, MethodDefinition, IEnumerable<T>> select)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        using var resolver = CreateResolver(assembly);
        using var module = ModuleDefinition.ReadModule(assembly.Location, new ReaderParameters { AssemblyResolver = resolver });

        return
        [
            .. module.GetTypes()
                .Where(type => !IsEmittedByGenerator(Outermost(type)))
                .SelectMany(type => type.Methods
                    .Where(method => method.HasBody)
                    .SelectMany(method => select(Outermost(type).FullName, method))),
        ];
    }

    /// <summary>
    /// Extrae la lista constante de textos pasada como último argumento de la llamada en <paramref name="callIndex"/>
    /// (<c>["SoftDelete"]</c>, <c>new[] { "SoftDelete" }</c>). Si el argumento viene de una variable, un campo, una
    /// llamada o mezcla elementos no constantes, devuelve <see langword="null"/>. También si a la llamada o a una
    /// instrucción del medio llega un salto: con un ternario (<c>c ? ["SoftDelete"] : ["Tenant"]</c>) lo que se lee hacia
    /// atrás es solo la rama pegada a la llamada.
    /// </summary>
    private static string[]? TryReadLastConstantStringCollection(
        Mono.Collections.Generic.Collection<Instruction> instructions,
        int callIndex,
        HashSet<Instruction> jumpTargets)
    {
        var read = ReadConstantStringCollectionBefore(instructions, callIndex);
        if (read is not ({ } values, var firstIndex))
        {
            return null;
        }

        // A la primera instrucción del argumento sí puede llegar un salto: todo camino arma la misma lista desde ahí.
        for (var index = firstIndex + 1; index <= callIndex; index++)
        {
            if (jumpTargets.Contains(instructions[index]))
            {
                return null;
            }
        }

        return values;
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

    // La lista y la posición de su primera instrucción, leídas hacia atrás desde la llamada sin mirar los saltos.
    private static (string[] Values, int FirstIndex)? ReadConstantStringCollectionBefore(
        Mono.Collections.Generic.Collection<Instruction> instructions,
        int callIndex)
    {
        var current = PreviousMeaningful(instructions, callIndex - 1);
        if (current < 0)
        {
            return null;
        }

        // Colección constante de un elemento: Roslyn emite ldstr + newobj <>z__ReadOnlySingleElementList<string>(!0).
        if (instructions[current].OpCode == OpCodes.Newobj
            && instructions[current].Operand is MethodReference singleCtor
            && singleCtor.Parameters.Count == 1
            && singleCtor.DeclaringType.Name.Contains("ReadOnlySingleElementList", StringComparison.Ordinal))
        {
            var valueIndex = PreviousMeaningful(instructions, current - 1);
            return valueIndex >= 0
                && instructions[valueIndex].OpCode == OpCodes.Ldstr
                && instructions[valueIndex].Operand is string singleValue
                    ? ([singleValue], valueIndex)
                    : null;
        }

        // Envoltura opcional sobre string[] (por ejemplo <>z__ReadOnlyArray<string> o ReadOnlyCollection<string>).
        if (instructions[current].OpCode == OpCodes.Newobj
            && instructions[current].Operand is MethodReference wrapperCtor
            && wrapperCtor.Parameters.Count == 1
            && wrapperCtor.Parameters[0].ParameterType is ArrayType { ElementType.FullName: "System.String" })
        {
            current = PreviousMeaningful(instructions, current - 1);
            if (current < 0)
            {
                return null;
            }
        }

        if (instructions[current].OpCode == OpCodes.Call
            && instructions[current].Operand is GenericInstanceMethod { Name: "Empty", DeclaringType.FullName: "System.Array" } emptyArray
            && emptyArray.GenericArguments is [{ FullName: "System.String" }])
        {
            return ([], current);
        }

        var elements = new List<string>();
        while (current >= 0 && instructions[current].OpCode == OpCodes.Stelem_Ref)
        {
            var valueIndex = PreviousMeaningful(instructions, current - 1);
            if (valueIndex < 0
                || instructions[valueIndex].OpCode != OpCodes.Ldstr
                || instructions[valueIndex].Operand is not string element)
            {
                return null;
            }

            var positionIndex = PreviousMeaningful(instructions, valueIndex - 1);
            if (positionIndex < 0 || !TryGetInt32Constant(instructions[positionIndex], out _))
            {
                return null;
            }

            var dupIndex = PreviousMeaningful(instructions, positionIndex - 1);
            if (dupIndex < 0 || instructions[dupIndex].OpCode != OpCodes.Dup)
            {
                return null;
            }

            elements.Add(element);
            current = PreviousMeaningful(instructions, dupIndex - 1);
        }

        if (current < 0
            || instructions[current].OpCode != OpCodes.Newarr
            || instructions[current].Operand is not TypeReference { FullName: "System.String" })
        {
            return null;
        }

        var lengthIndex = PreviousMeaningful(instructions, current - 1);
        if (lengthIndex < 0
            || !TryGetInt32Constant(instructions[lengthIndex], out var length)
            || length != elements.Count)
        {
            return null;
        }

        elements.Reverse();
        return ([.. elements], lengthIndex);
    }

    private static int PreviousMeaningful(Mono.Collections.Generic.Collection<Instruction> instructions, int from)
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

    private static bool TryGetInt32Constant(Instruction instruction, out int value)
    {
        switch (instruction.OpCode.Code)
        {
            case Code.Ldc_I4_M1: value = -1; return true;
            case Code.Ldc_I4_0: value = 0; return true;
            case Code.Ldc_I4_1: value = 1; return true;
            case Code.Ldc_I4_2: value = 2; return true;
            case Code.Ldc_I4_3: value = 3; return true;
            case Code.Ldc_I4_4: value = 4; return true;
            case Code.Ldc_I4_5: value = 5; return true;
            case Code.Ldc_I4_6: value = 6; return true;
            case Code.Ldc_I4_7: value = 7; return true;
            case Code.Ldc_I4_8: value = 8; return true;
            case Code.Ldc_I4_S: value = (sbyte)instruction.Operand; return true;
            case Code.Ldc_I4: value = (int)instruction.Operand; return true;
            default: value = 0; return false;
        }
    }

    private static IEnumerable<string> NamedBy(object? operand) => operand switch
    {
        MethodReference method =>
        [
            .. Expand(method.DeclaringType),
            .. Expand(method.ReturnType),
            .. method.Parameters.SelectMany(parameter => Expand(parameter.ParameterType)),
            .. method is GenericInstanceMethod generic ? generic.GenericArguments.SelectMany(Expand) : [],
        ],
        FieldReference field => [.. Expand(field.DeclaringType), .. Expand(field.FieldType)],
        TypeReference type => Expand(type),
        _ => [],
    };

    // Un tipo y lo que lleva adentro: los argumentos de un genérico y el elemento de un arreglo o de una referencia. Un
    // parámetro genérico (T, !0) no nombra ningún tipo.
    private static IEnumerable<string> Expand(TypeReference type) => type switch
    {
        GenericInstanceType generic => [generic.ElementType.FullName, .. generic.GenericArguments.SelectMany(Expand)],
        TypeSpecification specification => Expand(specification.ElementType),
        GenericParameter => [],
        _ => [type.FullName],
    };

    // El método que de verdad se llama (si la llamada nombra un tipo derivado que no lo redefine, Cecil sube por la
    // herencia hasta encontrarlo) y la cadena de tipos base de quien lo declara. Un método de una interfaz cuenta siempre:
    // un tipo que hereda de baseType la puede implementar con el método heredado, sin que su IL tenga una llamada que ver,
    // y quien la implementa puede vivir en otro ensamblado o ser el propio EF (IStateManager.SaveChanges guarda sin pasar
    // por DbContext). La cadena de una interfaz no tiene tipos base que recorrer.
    private static bool CanReach(MethodReference called, string baseType)
    {
        var method = called.Resolve() ?? throw new InvalidOperationException($"Cecil could not resolve {called.FullName}.");

        if (method.DeclaringType.IsInterface)
        {
            return true;
        }

        for (var type = method.DeclaringType; type is not null; type = BaseOf(type))
        {
            if (type.FullName == baseType)
            {
                return true;
            }
        }

        return false;
    }

    // System.Object no se resuelve: es el final de toda cadena y vive en el runtime, fuera de la carpeta del ensamblado.
    private static TypeDefinition? BaseOf(TypeDefinition type) =>
        type.BaseType is not { } baseType || baseType.FullName == typeof(object).FullName
            ? null
            : baseType.Resolve() ?? throw new InvalidOperationException($"Cecil could not resolve {baseType.FullName}.");

    // El cuerpo de un método async o de una lambda vive en un tipo anidado que genera el compilador: cuenta como de su
    // dueño.
    private static TypeDefinition Outermost(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        return type;
    }

    // Un generador marca así los tipos propios que emite. Lo que agrega a un tipo parcial del proyecto ([LoggerMessage],
    // [GeneratedRegex]) lleva la marca en el miembro, no en el tipo, y se sigue leyendo como de ese tipo.
    private static bool IsEmittedByGenerator(TypeDefinition type) =>
        type.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName == typeof(GeneratedCodeAttribute).FullName);
}
