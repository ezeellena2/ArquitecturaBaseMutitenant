using System.Reflection;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Support;

/// <summary>
/// Qué tablas usa junto el código, leído del IL: las de cada consulta de Infrastructure, las que escribe cada transacción y
/// las de cada función que las migraciones dejan en la base. Lo usa <c>StorageLocationTests</c> para encontrar lo que hoy
/// depende de que todo viva en una sola base (ADR 0081), y <c>BackgroundAvailabilityTests</c>, para lo que alcanza cada trabajo de fondo.
/// <para>
/// <b>Consulta.</b> Las tablas que nombra un método (un <c>DbSet</c>, <c>Set&lt;T&gt;()</c> o SQL) más las de los métodos que
/// le devuelven un <c>IQueryable</c>, porque EF las une en una sola sentencia.
/// </para>
/// <para>
/// <b>Transacción.</b> Desde el trabajo que recibe <see cref="IUnitOfWork.ExecuteInTransactionAsync{TResult}"/> se recorre lo
/// que llama, con las implementaciones de cada interfaz (<see cref="ExternalWaitGraph"/>). Una tabla cuenta como escrita si se
/// agrega o se quita una fila, si el SQL la escribe o si se llama a un método de su entidad que le cambia un campo y la
/// transacción además la carga; y como bloqueada, si el SQL toma sus filas con <c>FOR UPDATE</c> o <c>FOR SHARE</c>. Leerla
/// sola no cuenta, y lo que se deja para después del commit tampoco. Sobreaproxima: toda implementación cuenta.
/// </para>
/// </summary>
internal sealed partial class StorageGraph : IDisposable
{
    private static readonly HashSet<string> RowWrites = new(StringComparer.Ordinal)
    {
        "Add", "AddAsync", "AddRange", "AddRangeAsync", "Remove", "RemoveRange", "Update", "UpdateRange",
    };

    private static readonly HashSet<string> BulkWrites = new(StringComparer.Ordinal)
    {
        "ExecuteUpdate", "ExecuteUpdateAsync", "ExecuteDelete", "ExecuteDeleteAsync",
    };

    private readonly ExternalWaitGraph _graph;
    private readonly Dictionary<string, string[]> _owners;
    private readonly HashSet<string> _mutators;
    private readonly Dictionary<MethodDefinition, IReadOnlyList<TableUse>> _uses = [];

    /// <param name="universe">Los tipos que se recorren, sin las migraciones: su modelo entero no aporta y pesa.</param>
    /// <param name="assemblies">Los ensamblados de esos tipos.</param>
    /// <param name="tables">La tabla (<c>esquema.Tabla</c>) de cada entidad.</param>
    public StorageGraph(IReadOnlyCollection<Type> universe, IEnumerable<Assembly> assemblies, IReadOnlyDictionary<Type, string> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);

        _graph = new ExternalWaitGraph(universe, assemblies, RunsOutside);
        _owners = Owners(tables);
        _mutators = Mutators();
    }

    private enum UseKind
    {
        Read,
        Lock,
        Write,
        Mutation,
    }

    private readonly record struct TableUse(string Table, UseKind Kind);

    /// <summary>El código que se recorre.</summary>
    public ExternalWaitGraph Code => _graph;

    public void Dispose() => _graph.Dispose();

    /// <summary>Las tablas que una consulta de <paramref name="assembly"/> usa juntas, con el tipo que la arma.</summary>
    public IEnumerable<(string Type, IReadOnlySet<string> Tables)> Queries(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return _graph.Types
            .Where(type => type.Module.Assembly.Name.Name == assembly.GetName().Name)
            .SelectMany(CallSites.MethodsWithBody)
            .Select(method => (Type: ExternalWaitGraph.SourceType(method.DeclaringType).Name, Tables: (IReadOnlySet<string>)Composed(method)))
            .Where(query => query.Tables.Count > 1);
    }

    /// <summary>
    /// Las tablas que escribe cada transacción y las que solo bloquea, por <c>Servicio.Método</c>. Lanza si no puede leer su
    /// trabajo.
    /// </summary>
    public IEnumerable<(string Name, IReadOnlySet<string> Written, IReadOnlySet<string> Locked)> Transactions()
    {
        foreach (var method in _graph.Naming(nameof(IUnitOfWork.ExecuteInTransactionAsync)))
        {
            var instructions = method.Body.Instructions;
            for (var index = 0; index < instructions.Count; index++)
            {
                if (instructions[index].Operand is not MethodReference called || !OpensTransaction(called))
                {
                    continue;
                }

                var name = NameOf(method);
                var work = NoExternalCallInsideTransactionTests.WorkDelegates(_graph, method, index)
                    ?? throw new InvalidOperationException($"Cannot read the work of {name}.");
                var (written, locked) = Effects(work);
                yield return (name, written, locked);
            }
        }
    }

    /// <summary>
    /// Cada tabla que usan <paramref name="entries"/> y todo lo que llaman, con el primer método que la nombra, y si algo de eso llama a
    /// <paramref name="port"/>. Lo que dice <paramref name="skips"/> no se sigue: una llamada, o el delegado que arma un <c>ldftn</c>.
    /// </summary>
    public (Dictionary<string, string> Tables, bool CallsPort) Reach(IEnumerable<MethodDefinition> entries, Func<Instruction, bool> skips, Type port)
    {
        // Cambiar una entidad no suma: para cambiarla hubo que leerla, y una clase base compartida nombra las tablas de todas.
        var reached = Reached(entries, (body, index) => skips(body.Body.Instructions[index]));
        return (
            reached.SelectMany(body => UsesOf(body).Where(use => use.Kind != UseKind.Mutation).Select(use => (use.Table, Where: NameOf(body))))
                .DistinctBy(use => use.Table, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal),
            reached.Any(body => body.HasBody && body.Body.Instructions.Any(item =>
                item.Operand is MethodReference called && called.DeclaringType.FullName == port.FullName)));
    }

    /// <summary>
    /// Las tablas que usa cada función de la base, según la última migración que la define: las que nombra y, si la llama un
    /// trigger, la tabla que lo dispara. Una que se borra deja de contar. Solo se lee <c>Up</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> Functions(IReadOnlyCollection<string> migrationSql)
    {
        ArgumentNullException.ThrowIfNull(migrationSql);

        // En el orden del texto: una migración puede crear una función de paso y borrarla al final.
        var functions = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var change in migrationSql.SelectMany(sql =>
            CreatedFunction().Matches(sql).Concat(DroppedFunction().Matches(sql)).OrderBy(match => match.Index)))
        {
            if (change.Groups["body"].Success)
            {
                functions[FunctionName(change)] = TablesIn(change.Groups["body"].Value).Select(use => use.Table)
                    .ToHashSet(StringComparer.Ordinal);
            }
            else
            {
                functions.Remove(FunctionName(change));
            }
        }

        // Una función sin tablas propias (la que impide borrar o cambiar de organización) sirve a cualquier tabla y no une ninguna.
        foreach (var trigger in migrationSql.SelectMany(sql => CreatedTrigger().Matches(sql)))
        {
            if (functions.TryGetValue(FunctionName(trigger), out var tables) && tables.Count > 0)
            {
                tables.Add($"{trigger.Groups["on"].Value}.{trigger.Groups["table"].Value}");
            }
        }

        return functions.ToDictionary(entry => entry.Key, entry => (IReadOnlySet<string>)entry.Value, StringComparer.Ordinal);
    }

    /// <summary>Los textos SQL del <c>Up</c> de cada migración de <paramref name="assembly"/>, en el orden en que corren.</summary>
    public static IReadOnlyList<string> MigrationSql(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        using var resolver = CallSites.CreateResolver(assembly);
        using var module = CallSites.OpenModule(assembly, resolver);
        return
        [
            .. module.Types
                .Select(type => (Type: type, Id: MigrationId(type)))
                .Where(migration => migration.Id is not null)
                .OrderBy(migration => migration.Id, StringComparer.Ordinal)
                .SelectMany(migration => CallSites.MethodsWithBody(migration.Type).Where(method => method.Name == "Up"))
                .SelectMany(method => method.Body.Instructions)
                .Select(instruction => instruction.Operand)
                .OfType<string>(),
        ];
    }

    private static string? MigrationId(TypeDefinition type) => type.CustomAttributes
        .FirstOrDefault(attribute => attribute.AttributeType.Name == "MigrationAttribute")?.ConstructorArguments[0].Value as string;

    private static string NameOf(MethodDefinition method) =>
        $"{ExternalWaitGraph.SourceType(method.DeclaringType).Name}.{ExternalWaitGraph.SourceName(method)}";

    private static string FunctionName(Match match) => $"{match.Groups["schema"].Value}.{match.Groups["name"].Value}";

    private (HashSet<string> Written, HashSet<string> Locked) Effects(IEnumerable<MethodDefinition> work)
    {
        var uses = Reached(work, LeavesTransaction).SelectMany(body => UsesOf(body)).ToHashSet();
        var written = uses.Where(use => use.Kind == UseKind.Write
                || (use.Kind == UseKind.Mutation && uses.Contains(use with { Kind = UseKind.Read })))
            .Select(use => use.Table)
            .ToHashSet(StringComparer.Ordinal);
        var locked = uses.Where(use => use.Kind == UseKind.Lock && !written.Contains(use.Table))
            .Select(use => use.Table)
            .ToHashSet(StringComparer.Ordinal);
        return (written, locked);
    }

    private HashSet<MethodDefinition> Reached(IEnumerable<MethodDefinition> work, Func<MethodDefinition, int, bool> skips)
    {
        var reached = work.Select(Body).ToHashSet();
        var pending = new Queue<MethodDefinition>(reached);
        while (pending.TryDequeue(out var body))
        {
            foreach (var target in Called(body, skips).Select(Body).Where(reached.Add))
            {
                pending.Enqueue(target);
            }
        }

        return reached;
    }

    private IEnumerable<MethodDefinition> Called(MethodDefinition body, Func<MethodDefinition, int, bool> skips)
    {
        if (!body.HasBody)
        {
            yield break;
        }

        var instructions = body.Body.Instructions;
        for (var index = 0; index < instructions.Count; index++)
        {
            if (instructions[index].Operand is not MethodReference called || skips(body, index))
            {
                continue;
            }

            foreach (var target in Targets(called))
            {
                yield return target;
            }
        }
    }

    // El grafo no distingue sobrecargas: un repositorio con Add(Precio) y Add(Pedido) contaría las dos en cada llamada. Con un
    // genérico los tipos no se pueden comparar y quedan todas.
    private MethodDefinition[] Targets(MethodReference called)
    {
        var targets = _graph.Targets(called);
        var overload = targets.Where(target => target.Parameters.Zip(called.Parameters)
            .All(pair => pair.First.ParameterType.FullName == pair.Second.ParameterType.FullName)).ToArray();
        return overload.Length > 0 ? overload : targets;
    }

    // Al recorrer una transacción no se sigue ni la llamada que abre otra ni el delegado de lo que corre afuera de esta.
    private bool LeavesTransaction(MethodDefinition body, int index)
    {
        var instructions = body.Body.Instructions;
        var opCode = instructions[index].OpCode;
        return OpensTransaction((MethodReference)instructions[index].Operand)
            || ((opCode == OpCodes.Ldftn || opCode == OpCodes.Ldvirtftn) && _graph.DeferredDelegate(instructions, index));
    }

    // Lo que corre afuera de esta transacción: lo que espera al commit y el trabajo de otra, que nunca es la misma porque
    // UnitOfWork no anida.
    private static bool RunsOutside(MethodReference called) =>
        OpensTransaction(called)
        || (called.Name == nameof(IAfterCommit.Add) && called.DeclaringType.FullName == typeof(IAfterCommit).FullName);

    private static bool OpensTransaction(MethodReference called) =>
        called.Name == nameof(IUnitOfWork.ExecuteInTransactionAsync)
        && called.DeclaringType.Name is nameof(IUnitOfWork) or "UnitOfWork";

    private HashSet<string> Composed(MethodDefinition method)
    {
        var tables = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<MethodDefinition>();
        var pending = new Stack<MethodDefinition>([Body(method)]);
        while (pending.TryPop(out var body))
        {
            if (!seen.Add(body))
            {
                continue;
            }

            tables.UnionWith(UsesOf(body).Where(use => use.Kind == UseKind.Read).Select(use => use.Table));

            // Solo el cuerpo que se nombra: un método abstracto que cada dataset redefine no une las tablas de todos.
            foreach (var called in body.HasBody ? body.Body.Instructions.Select(item => item.Operand).OfType<MethodReference>() : [])
            {
                if (called.ReturnType.GetElementType().FullName is "System.Linq.IQueryable`1" or "System.Linq.IOrderedQueryable`1")
                {
                    foreach (var target in Targets(called)
                        .Where(target => target.DeclaringType.FullName == called.DeclaringType.GetElementType().FullName))
                    {
                        pending.Push(Body(target));
                    }
                }
            }
        }

        return tables;
    }

    private static MethodDefinition Body(MethodDefinition method) => CallSites.StateMachineMoveNext(method) ?? method;

    private IReadOnlyList<TableUse> UsesOf(MethodDefinition body)
    {
        if (!_uses.TryGetValue(body, out var uses))
        {
            uses = body.HasBody ? [.. body.Body.Instructions.SelectMany(item => Uses(body, item.Operand)).Distinct()] : [];
            _uses[body] = uses;
        }

        return uses;
    }

    private IEnumerable<TableUse> Uses(MethodDefinition body, object? operand)
    {
        if (operand is string sql)
        {
            return TablesIn(sql);
        }

        if (operand is not MethodReference called)
        {
            return [];
        }

        // Un método de la entidad que cambia otro campo suyo no es quien decide el cambio: cuenta quien lo llama.
        if (_mutators.Contains(called.FullName) && !_owners.ContainsKey(body.DeclaringType.FullName))
        {
            return TablesOf(called.DeclaringType).Select(table => new TableUse(table, UseKind.Mutation));
        }

        return EntityOf(called) is { } entity
            ? TablesOf(entity.Type).Select(table => new TableUse(table, entity.Writes ? UseKind.Write : UseKind.Read))
            : [];
    }

    // El tipo de la entidad que lee o escribe una llamada de EF: DbSet<T>.Add, context.Add(entidad), Set<T>(), la propiedad
    // DbSet<T> del contexto o una escritura en bloque sobre IQueryable<T>.
    private static (TypeReference Type, bool Writes)? EntityOf(MethodReference called)
    {
        if (called.DeclaringType is GenericInstanceType { Name: "DbSet`1" } set && RowWrites.Contains(called.Name))
        {
            return (set.GenericArguments[0], true);
        }

        if (called is GenericInstanceMethod { GenericArguments: [var argument] })
        {
            var onContext = called.DeclaringType.Name.EndsWith("DbContext", StringComparison.Ordinal);
            if ((onContext && RowWrites.Contains(called.Name)) || BulkWrites.Contains(called.Name))
            {
                return (argument, true);
            }

            if (onContext && called.Name == "Set")
            {
                return (argument, false);
            }
        }

        return called.Name.StartsWith("get_", StringComparison.Ordinal) && called.ReturnType is GenericInstanceType { Name: "DbSet`1" } property
            ? (property.GenericArguments[0], false)
            : null;
    }

    private string[] TablesOf(TypeReference type) =>
        _owners.GetValueOrDefault(type.FullName) ?? _owners.GetValueOrDefault(type.GetElementType().FullName) ?? [];

    private static IEnumerable<TableUse> TablesIn(string sql)
    {
        // «FOR UPDATE OF o» bloquea solo esa tabla; sin OF, todas las de la sentencia.
        var locks = RowLock().Matches(sql);
        var aliases = locks.SelectMany(match => match.Groups["alias"].Captures).Select(capture => capture.Value).ToHashSet(StringComparer.Ordinal);
        foreach (Match match in SqlTable().Matches(sql))
        {
            var use = new TableUse($"{match.Groups["schema"].Value}.{match.Groups["table"].Value}", UseKind.Read);
            yield return use;
            if (match.Groups["write"].Success)
            {
                yield return use with { Kind = UseKind.Write };
            }
            else if (locks.Count > 0 && (aliases.Count == 0 || aliases.Contains(match.Groups["alias"].Value)))
            {
                yield return use with { Kind = UseKind.Lock };
            }
        }
    }

    // La tabla de cada entidad y, para una clase base compartida (la de un chat de organización y la de uno de Plataforma), la
    // de cada una que hereda de ella. Entity no cuenta: es de todas.
    private static Dictionary<string, string[]> Owners(IReadOnlyDictionary<Type, string> tables)
    {
        var owners = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (entity, table) in tables)
        {
            for (var type = entity; type is not null && type != typeof(object) && type != typeof(Domain.Common.Entity); type = type.BaseType)
            {
                var name = CecilName(type);
                if (!owners.TryGetValue(name, out var list))
                {
                    owners[name] = list = [];
                }

                list.Add(table);
            }
        }

        return owners.ToDictionary(entry => entry.Key, entry => entry.Value.ToArray(), StringComparer.Ordinal);
    }

    private static string CecilName(Type type) => type.IsGenericType
        ? $"{type.GetGenericTypeDefinition().FullName!.Replace('+', '/')}<{string.Join(",", type.GetGenericArguments().Select(CecilName))}>"
        : type.FullName!.Replace('+', '/');

    // Los métodos de una entidad que le cambian un campo, directo o a través de otro suyo. Las entidades no exponen setters
    // públicos (docs/rules/persistencia-ef.md): llamar a uno de estos es cambiarla.
    private HashSet<string> Mutators()
    {
        var methods = _graph.Types.Where(type => _owners.ContainsKey(type.FullName))
            .SelectMany(type => type.Methods)
            .Where(method => method is { HasBody: true, IsConstructor: false, IsStatic: false })
            .ToArray();
        var mutators = methods
            .Where(method => method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Stfld
                && instruction.Operand is FieldReference field && _owners.ContainsKey(field.DeclaringType.GetElementType().FullName)))
            .Select(method => method.FullName)
            .ToHashSet(StringComparer.Ordinal);
        int before;
        do
        {
            before = mutators.Count;
            mutators.UnionWith(methods
                .Where(method => method.Body.Instructions.Any(instruction =>
                    instruction.Operand is MethodReference called && mutators.Contains(called.FullName)))
                .Select(method => method.FullName));
        }
        while (mutators.Count > before);

        return mutators;
    }

    [GeneratedRegex("""(?<write>(?:INSERT\s+INTO|UPDATE|DELETE\s+FROM)\s+)?"?(?<schema>platform|identity|tenant|public_site|engagement)"?\."(?<table>\w+)"(?:\s+(?:AS\s+)?(?<alias>[a-z_]+)\b)?""")]
    private static partial Regex SqlTable();

    [GeneratedRegex("""\bFOR\s+(?:NO\s+KEY\s+)?(?:UPDATE|SHARE|KEY\s+SHARE)\b(?:\s+OF\s+(?<alias>[a-z_]+)(?:\s*,\s*(?<alias>[a-z_]+))*)?""")]
    private static partial Regex RowLock();

    [GeneratedRegex("""CREATE\s+(?:OR\s+REPLACE\s+)?FUNCTION\s+"?(?<schema>\w+)"?\."?(?<name>\w+)"?\s*\(.*?\bAS\s+(?<quote>\$\w*\$)(?<body>.*?)\k<quote>""",
        RegexOptions.Singleline)]
    private static partial Regex CreatedFunction();

    [GeneratedRegex("""CREATE\s+(?:OR\s+REPLACE\s+)?(?:CONSTRAINT\s+)?TRIGGER\s+"?\w+"?.*?\bON\s+"?(?<on>\w+)"?\."?(?<table>\w+)"?.*?EXECUTE\s+(?:FUNCTION|PROCEDURE)\s+"?(?<schema>\w+)"?\."?(?<name>\w+)"?""",
        RegexOptions.Singleline)]
    private static partial Regex CreatedTrigger();

    [GeneratedRegex("""DROP\s+FUNCTION\s+(?:IF\s+EXISTS\s+)?"?(?<schema>\w+)"?\."?(?<name>\w+)"?""")]
    private static partial Regex DroppedFunction();
}
