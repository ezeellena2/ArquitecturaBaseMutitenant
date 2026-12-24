using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Support;

/// <summary>
/// Qué código puede quedarse esperando a un tercero (Meta, correo, IA, transcripción, DNS, el almacén de archivos), leído
/// por reflexión y del IL, sin una lista de clientes escrita a mano (<c>docs/rules/rendimiento.md</c>, «Las preguntas de
/// escala»).
/// <para>
/// <b>Puertos.</b> Una clase es un cliente externo si su constructor o uno de sus campos tiene un <see cref="HttpClient"/>,
/// un <see cref="IHttpClientFactory"/>, un cliente SMTP de MailKit o un cliente de Azure Storage. Los puertos son esas
/// clases, las interfaces que implementan (salvo las de <c>System</c>; entra, por ejemplo, el <c>IChatClient</c> de la IA) y
/// el almacén de archivos (<c>IFileStore</c>), que en producción guarda en un servicio remoto. Esperar a un puerto es
/// llamar a un método suyo que devuelve una tarea (<c>Task</c>, <c>ValueTask</c> o <c>IAsyncEnumerable</c>): leer una
/// propiedad o una clave no espera a nadie. También cuenta una llamada así a un tipo de cliente del framework.
/// </para>
/// <para>
/// <b>Alcance.</b> Desde un método se recorre su cuerpo (el <c>MoveNext</c> si es async o iterador) y, de forma transitiva:
/// cada método de alcance al que llama; por una interfaz o un método virtual, cada implementación o redefinición en las
/// clases de alcance (también la que el contenedor arma por fábrica o resuelve con <c>GetRequiredService&lt;T&gt;</c>, porque
/// la llamada va a la interfaz); y cada lambda, función local o método que se pasa como delegado (<c>ldftn</c>), como si
/// corriera ahí. Sobreaproxima: toda implementación cuenta, aunque el contenedor registre otra, y toda lambda creada cuenta
/// como ejecutada, salvo las que se pasan a una llamada que las difiere (<c>IAfterCommit.Add</c> en el test de transacciones).
/// </para>
/// </summary>
internal sealed class ExternalWaitGraph : IDisposable
{
    private static readonly string[] FileStorePorts =
    [
        "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files.IFileStore",
        "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files.IFileStoreMaintenance",
    ];

    private readonly HashSet<string> _portNames;
    private readonly Dictionary<string, TypeDefinition> _types = new(StringComparer.Ordinal);
    private readonly List<TypeDefinition> _classes = [];
    private readonly Func<MethodReference, bool> _defers;
    private readonly Dictionary<MethodDefinition, IReadOnlyList<string>?> _memo = [];
    private readonly HashSet<MethodDefinition> _active = [];
    private readonly Dictionary<string, MethodDefinition[]> _targets = new(StringComparer.Ordinal);
    private readonly Lazy<ILookup<string, MethodDefinition>> _users;
    private readonly List<IDisposable> _owned = [];

    /// <param name="universe">Los tipos de alcance (reflexión): de ellos salen los puertos y se recorren sus métodos.</param>
    /// <param name="assemblies">Los ensamblados de esos tipos, que se leen con Cecil mientras viva el grafo.</param>
    /// <param name="defers">Una llamada que recibe un delegado para correrlo más tarde: su lambda no se recorre.</param>
    public ExternalWaitGraph(
        IReadOnlyCollection<Type> universe,
        IEnumerable<Assembly> assemblies,
        Func<MethodReference, bool>? defers = null)
    {
        ArgumentNullException.ThrowIfNull(universe);
        ArgumentNullException.ThrowIfNull(assemblies);

        var scope = universe.Select(type => type.FullName).OfType<string>().ToHashSet(StringComparer.Ordinal);
        ExternalClients = universe.Where(type => type is { IsClass: true, IsAbstract: false } && IsExternalClient(type)).ToHashSet();
        Ports = ExternalClients
            .SelectMany(type => type.GetInterfaces())
            .Where(type => type.Namespace?.StartsWith("System", StringComparison.Ordinal) != true)
            .Select(type => type.IsGenericType ? type.GetGenericTypeDefinition() : type)
            .Concat(ExternalClients)
            .Concat(universe.Where(type => FileStorePorts.Contains(type.FullName, StringComparer.Ordinal)))
            .ToHashSet();
        _portNames = Ports.Select(type => CecilName(type.FullName!)).ToHashSet(StringComparer.Ordinal);
        _defers = defers ?? (_ => false);
        _users = new Lazy<ILookup<string, MethodDefinition>>(() => Types
            .SelectMany(CallSites.MethodsWithBody)
            .SelectMany(method => method.Body.Instructions
                .Select(instruction => instruction.Operand).OfType<MemberReference>()
                .Select(member => member.Name).Distinct(StringComparer.Ordinal)
                .Select(name => (Name: name, Method: method)))
            .ToLookup(use => use.Name, use => use.Method, StringComparer.Ordinal));

        foreach (var assembly in assemblies)
        {
            var resolver = CallSites.CreateResolver(assembly);
            _owned.Add(resolver);
            var module = CallSites.OpenModule(assembly, resolver);
            _owned.Add(module);
            Modules.Add(module);
        }

        foreach (var type in Modules.SelectMany(module => module.GetTypes()))
        {
            // Un tipo anidado de uno de alcance (la clase de cierre de una lambda, la máquina de un async) también es de alcance.
            if (!InScope(type, scope))
            {
                continue;
            }

            _types[type.FullName] = type;
            if (type is { IsClass: true, IsAbstract: false, IsInterface: false })
            {
                _classes.Add(type);
            }
        }
    }

    private static bool InScope(TypeDefinition type, HashSet<string> scope)
    {
        for (TypeDefinition? current = type; current is not null; current = current.DeclaringType)
        {
            if (scope.Contains(current.FullName.Replace('/', '+')))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Los tipos de alcance, con los anidados que genera el compilador.</summary>
    public IEnumerable<TypeDefinition> Types => _types.Values;

    /// <summary>
    /// Los métodos de alcance cuyo IL nombra un método o un campo que se llama así, en el orden de <see cref="Types"/>. Se
    /// anotan todos en una sola pasada, soltando cada cuerpo: buscar un llamador o quién guarda un campo no obliga a
    /// recorrer otra vez los ensamblados ni a retenerlos enteros.
    /// </summary>
    public IEnumerable<MethodDefinition> Naming(string member) => _users.Value[member];

    /// <summary>Los módulos de Cecil leídos.</summary>
    public List<ModuleDefinition> Modules { get; } = [];

    /// <summary>Las clases que esperan a un tercero.</summary>
    public IReadOnlySet<Type> ExternalClients { get; }

    /// <summary>Las clases y las interfaces cuya llamada async espera a un tercero.</summary>
    public IReadOnlySet<Type> Ports { get; }

    /// <summary>La definición de Cecil de un tipo de alcance.</summary>
    public TypeDefinition Definition(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return _types.TryGetValue(CecilName(type.FullName!), out var definition)
            ? definition
            : throw new InvalidOperationException($"{type.FullName} is not in scope.");
    }

    /// <summary>
    /// Un camino desde <paramref name="method"/> hasta una llamada que espera a un tercero (cada paso
    /// <c>Tipo.Método</c>, el último el puerto), o <see langword="null"/> si no llega.
    /// </summary>
    public IReadOnlyList<string>? PathToPort(MethodDefinition method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return Visit(method).Path;
    }

    public static string Describe(IEnumerable<string> path) => string.Join(" -> ", path);

    public void Dispose()
    {
        foreach (var owned in _owned)
        {
            owned.Dispose();
        }
    }

    /// <summary>Si la llamada espera a un tercero: un método async de un puerto o de un cliente del framework.</summary>
    public bool IsPortCall(MethodReference called)
    {
        ArgumentNullException.ThrowIfNull(called);

        var declaring = ElementName(called.DeclaringType);
        return called.Name != ".ctor"
            && IsAwaitable(called.ReturnType)
            && (_portNames.Contains(declaring) || IsThirdPartyClientName(declaring.Replace('/', '+')));
    }

    // Path: el camino si llega a un puerto. Open: si el resultado dependió de un método que todavía se estaba recorriendo
    // (una recursión); entonces un «no llega» no se memoriza, porque ese método puede llegar por otra rama.
    private (IReadOnlyList<string>? Path, bool Open) Visit(MethodDefinition method)
    {
        var body = CallSites.StateMachineMoveNext(method) ?? method;
        if (_memo.TryGetValue(body, out var cached))
        {
            return (cached, false);
        }

        if (!_active.Add(body))
        {
            return (null, true);
        }

        try
        {
            var open = false;
            var step = Step(method);
            foreach (var (instruction, index) in body.HasBody ? body.Body.Instructions.Select((item, at) => (item, at)) : [])
            {
                if (instruction.Operand is not MethodReference called)
                {
                    continue;
                }

                if (instruction.OpCode == OpCodes.Ldftn || instruction.OpCode == OpCodes.Ldvirtftn)
                {
                    if (DeferredDelegate(body.Body.Instructions, index))
                    {
                        continue;
                    }
                }
                else if (IsPortCall(called))
                {
                    var found = (IReadOnlyList<string>)[step, $"{Short(ElementName(called.DeclaringType))}.{called.Name}"];
                    _memo[body] = found;
                    return (found, false);
                }

                foreach (var target in Targets(called))
                {
                    var (path, targetOpen) = Visit(target);
                    open |= targetOpen;
                    if (path is not null)
                    {
                        // El método de arranque de un async y su MoveNext son el mismo paso.
                        var found = (IReadOnlyList<string>)(path[0] == step ? path : [step, .. path]);
                        _memo[body] = found;
                        return (found, false);
                    }
                }
            }

            if (!open)
            {
                _memo[body] = null;
            }

            return (null, open);
        }
        finally
        {
            _active.Remove(body);
        }
    }

    // Los cuerpos de alcance a los que puede llegar una llamada: el método mismo si tiene cuerpo y, si es de una interfaz o
    // virtual, sus implementaciones y redefiniciones en las clases de alcance.
    private MethodDefinition[] Targets(MethodReference called)
    {
        if (!_targets.TryGetValue(called.FullName, out var targets))
        {
            targets = [.. FindTargets(called)];
            _targets[called.FullName] = targets;
        }

        return targets;
    }

    private IEnumerable<MethodDefinition> FindTargets(MethodReference called)
    {
        var declaringName = ElementName(called.DeclaringType);
        if (!_types.TryGetValue(declaringName, out var declaring))
        {
            yield break;
        }

        var method = declaring.Methods.FirstOrDefault(candidate => candidate.Name == called.Name
            && candidate.Parameters.Count == called.Parameters.Count
            && candidate.GenericParameters.Count == called.GenericParameters.Count
            && SameParameters(candidate, called));
        method ??= declaring.Methods.FirstOrDefault(candidate => candidate.Name == called.Name
            && candidate.Parameters.Count == called.Parameters.Count);
        if (method is null)
        {
            yield break;
        }

        if (method.HasBody)
        {
            yield return method;
        }

        if (!declaring.IsInterface && !method.IsVirtual)
        {
            yield break;
        }

        var closedInterface = called.DeclaringType is GenericInstanceType { HasGenericArguments: true } generic
            && !generic.GenericArguments.Any(argument => argument.ContainsGenericParameter)
                ? generic.FullName
                : null;
        foreach (var candidate in _classes.Where(type => type != declaring && Implements(type, declaring, closedInterface)))
        {
            foreach (var implementation in candidate.Methods.Where(item => item.HasBody
                && item.Parameters.Count == method.Parameters.Count
                && (item.Name == method.Name || item.Name.EndsWith("." + method.Name, StringComparison.Ordinal))
                && (closedInterface is null || SameParameters(item, called))))
            {
                yield return implementation;
            }
        }
    }

    private bool Implements(TypeDefinition candidate, TypeDefinition contract, string? closedInterface)
    {
        if (contract.IsInterface)
        {
            return candidate.Interfaces.Any(item => closedInterface is null
                ? ElementName(item.InterfaceType) == contract.FullName
                : item.InterfaceType.FullName == closedInterface || ElementName(item.InterfaceType) == contract.FullName
                    && item.InterfaceType.ContainsGenericParameter);
        }

        for (var type = candidate.BaseType; type is not null;)
        {
            var name = ElementName(type);
            if (name == contract.FullName)
            {
                return true;
            }

            type = _types.TryGetValue(name, out var definition) ? definition.BaseType : null;
        }

        return false;
    }

    // Compara los tipos de los parámetros cuando son concretos: separa los ConsumeAsync de una clase que consume dos
    // mensajes. Un parámetro genérico deja pasar cualquiera.
    private static bool SameParameters(MethodDefinition candidate, MethodReference called) =>
        candidate.Parameters.Zip(called.Parameters).All(pair =>
            pair.First.ParameterType.ContainsGenericParameter
            || pair.Second.ParameterType.ContainsGenericParameter
            || pair.First.ParameterType.FullName == pair.Second.ParameterType.FullName);

    // El delegado que arma ldftn va a la próxima llamada que no es su constructor: si esa llamada lo difiere, no corre ahí.
    private bool DeferredDelegate(Mono.Collections.Generic.Collection<Instruction> instructions, int index)
    {
        for (var next = index + 1; next < instructions.Count; next++)
        {
            if (instructions[next].Operand is MethodReference consumer
                && (instructions[next].OpCode == OpCodes.Call || instructions[next].OpCode == OpCodes.Callvirt))
            {
                return _defers(consumer);
            }
        }

        return false;
    }

    private static string Step(MethodDefinition method) => $"{Short(SourceType(method.DeclaringType).FullName)}.{SourceName(method)}";

    // El tipo del código fuente: el que contiene a la clase de cierre o a la máquina de estados que genera el compilador.
    public static TypeDefinition SourceType(TypeDefinition type)
    {
        ArgumentNullException.ThrowIfNull(type);
        while (type.DeclaringType is not null && type.Name.StartsWith('<'))
        {
            type = type.DeclaringType;
        }

        return type;
    }

    /// <summary>
    /// El nombre del método del código fuente: el de una lambda (<c>&lt;UpdateAsync&gt;b__0</c>), una función local o una
    /// máquina de estados (<c>&lt;UpdateAsync&gt;d__5</c>) es el del método que la escribe.
    /// </summary>
    public static string SourceName(MethodDefinition method)
    {
        ArgumentNullException.ThrowIfNull(method);

        if (Between(method.Name) is { } fromMethod)
        {
            return fromMethod;
        }

        for (var type = method.DeclaringType; type.DeclaringType is not null; type = type.DeclaringType)
        {
            if (Between(type.Name) is { } fromType)
            {
                return fromType;
            }
        }

        return method.Name;
    }

    // <UpdateAsync>b__0 es UpdateAsync; <<UpdateAsync>b__0>d, la máquina de una lambda async, también.
    private static string? Between(string name)
    {
        var start = 0;
        while (start < name.Length && name[start] == '<')
        {
            start++;
        }

        var end = name.IndexOf('>', start);
        return start > 0 && end > start ? name[start..end] : null;
    }

    private static string Short(string fullName)
    {
        var name = fullName.Split('<')[0];
        return name[(name.LastIndexOfAny(['.', '/', '+']) + 1)..];
    }

    private static string ElementName(TypeReference type) => type.GetElementType().FullName;

    private static string CecilName(string reflectionName) => reflectionName.Replace('+', '/');

    private static bool IsAwaitable(TypeReference type) =>
        type.GetElementType().FullName is "System.Threading.Tasks.Task" or "System.Threading.Tasks.Task`1"
            or "System.Threading.Tasks.ValueTask" or "System.Threading.Tasks.ValueTask`1"
            or "System.Collections.Generic.IAsyncEnumerable`1";

    private static bool IsExternalClient(Type type)
    {
        var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        return type.GetConstructors(flags).SelectMany(constructor => constructor.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .Concat(type.GetFields(flags).Select(field => field.FieldType))
            .Any(IsThirdPartyClient);
    }

    private static bool IsThirdPartyClient(Type type)
    {
        for (Type? current = type; current is not null; current = current.BaseType)
        {
            if (IsThirdPartyClientName(current.FullName))
            {
                return true;
            }
        }

        return false;
    }

    // Un tipo del framework que habla con un tercero: HTTP, SMTP de MailKit o un cliente de Azure Storage.
    private static bool IsThirdPartyClientName(string? fullName) =>
        fullName is "System.Net.Http.HttpClient" or "System.Net.Http.HttpMessageInvoker" or "System.Net.Http.IHttpClientFactory"
            or "System.Net.Mail.SmtpClient"
        || fullName?.StartsWith("MailKit.Net.", StringComparison.Ordinal) == true
        || fullName?.StartsWith("Azure.Storage.", StringComparison.Ordinal) == true;
}
