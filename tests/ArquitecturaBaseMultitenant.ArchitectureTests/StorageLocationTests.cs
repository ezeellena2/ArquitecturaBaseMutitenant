using System.Reflection;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// H01 de E10-H (ADR 0081): cada tabla dice en qué base va a vivir, la central o la operativa de cada organización, y una
/// dependencia nueva entre las dos hace fallar el control aunque hoy compartan base y todo funcione.
/// <para>
/// La ubicación de cada tabla está en el inventario (<c>docs/plans/almacenamiento/10-almacenamiento-hibrido/inventario.md</c>).
/// Lo que ya cruzaba al hacerlo está en <c>StorageCrossings.txt</c>, con el corte del inventario que lo va a separar, y solo
/// baja: una clave foránea, una consulta, una función de la base o una transacción nueva entre las dos se rediseña o se suma
/// con su corte.
/// </para>
/// </summary>
public sealed partial class StorageLocationTests
{
    private const string Central = "central";
    internal const string Operational = "operativa";
    internal const string WithTheCommit = "quien confirma";
    private const string Reference = "referencia";
    private const string CrossingsFile = "StorageCrossings.txt";
    private const string InventoryFile = "docs/plans/almacenamiento/10-almacenamiento-hibrido/inventario.md";

    private const string ForeignKey = "clave foránea";
    private const string Query = "consulta";
    private const string Function = "función";
    private const string Transaction = "transacción";
    private const string RowLock = "bloqueo";

    private static readonly string[] Locations = [Central, Operational, WithTheCommit, Reference];

    private static readonly Assembly[] Production =
        [typeof(Entity).Assembly, typeof(IUnitOfWork).Assembly, typeof(ApplicationDbContext).Assembly];

    [Fact]
    public void Every_table_has_one_location_in_the_inventory()
    {
        using var context = ArchitectureModel.CreateContext();
        var tables = context.Model.GetEntityTypes().Select(TableOf).ToHashSet(StringComparer.Ordinal);

        // El control ve el modelo entero: si perdiera los módulos o un esquema, pasaría en silencio.
        Assert.Contains("identity.AspNetUsers", tables);
        Assert.Contains("engagement.WhatsAppLinkedMessages", tables);
        Assert.Contains("tenant.FormRecords", tables);

        var issues = LocationIssues(tables, Located(File.ReadLines(InventoryPath)));
        Assert.True(issues.Count == 0, $"{InventoryFile}:{Environment.NewLine}{string.Join(Environment.NewLine, issues)}");
    }

    [Fact]
    public void Dependencies_between_the_two_databases_only_go_down()
    {
        using var context = ArchitectureModel.CreateContext();
        var located = Located(File.ReadLines(InventoryPath)).ToDictionary(row => row.Table, StringComparer.Ordinal);
        var foreignKeys = context.Model.GetEntityTypes().SelectMany(entity => entity.GetForeignKeys())
            .Select(key => (From: TableOf(key.DeclaringEntityType), To: TableOf(key.PrincipalEntityType)));
        using var graph = ProductionGraph();
        var functions = StorageGraph.Functions(StorageGraph.MigrationSql(typeof(ApplicationDbContext).Assembly));
        var transactions = graph.Transactions().ToArray();

        // Los lectores encuentran lo que hay: si dejaran de leer las consultas, las funciones o las transacciones, no habría cruces.
        Assert.True(transactions.Length > 300, $"Only {transactions.Length} transactions found.");
        Assert.True(functions.Count > 60, $"Only {functions.Count} database functions found.");

        Crossing[] known = [.. Crossings()];
        var found = ForeignKeyCrossings(foreignKeys, located)
            .Concat(QueryCrossings(graph.Queries(typeof(ApplicationDbContext).Assembly), located))
            .Concat(FunctionCrossings(functions, located))
            .Concat(TransactionCrossings(transactions, located, known))
            .ToHashSet();

        var issues = CrossingIssues(found, known);
        Assert.True(issues.Count == 0, string.Join(Environment.NewLine, issues));
    }

    [Fact]
    public void Every_known_crossing_names_a_cut_of_the_inventory()
    {
        var cuts = CutNames().Matches(File.ReadAllText(InventoryPath)).Select(match => match.Groups["cut"].Value)
            .ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(cuts);
        Assert.Empty(Crossings().Where(crossing => !cuts.Contains(crossing.Cut)).Select(crossing => $"{crossing.Dependency}: {crossing.Cut}"));
    }

    [Fact]
    public void The_control_rejects_a_table_without_a_location_and_accepts_it_once_located()
    {
        string[] tables = ["tenant.Pedidos", "platform.Precios"];
        string[] inventory =
        [
            "| Tabla | Ubicación | Motivo |",
            "|---|---|---|",
            "| `platform.Precios` | central | la fija Plataforma |",
        ];

        Assert.Equal(["tenant.Pedidos: falta su ubicación. Sumala con su motivo."], LocationIssues(tables, Located(inventory)));
        Assert.Empty(LocationIssues(tables, Located([.. inventory, "| `tenant.Pedidos` | operativa | nace del uso de la organización |"])));
    }

    [Theory]
    [InlineData("| `tenant.Pedidos` | por ahora acá | motivo |", "ubicación desconocida")]
    [InlineData("| `tenant.Pedidos` | operativa | |", "falta el motivo")]
    public void The_control_rejects_a_location_that_says_nothing(string row, string expected) =>
        Assert.Contains(LocationIssues(["tenant.Pedidos"], Located([row])), issue => issue.Contains(expected, StringComparison.Ordinal));

    [Fact]
    public void The_control_rejects_a_table_located_twice_and_one_that_no_longer_exists()
    {
        var issues = LocationIssues(["tenant.Pedidos"], Located(
        [
            "| `tenant.Pedidos`, `tenant.Vieja` | operativa | motivo |",
            "| `tenant.Pedidos` | central | motivo |",
        ]));

        Assert.Equal(["tenant.Pedidos: está dos veces.", "tenant.Vieja: ya no existe, sacala."], issues);
    }

    // Una clave foránea exige que la tabla apuntada esté en toda base donde está la que apunta, aunque hoy las dos coincidan.
    [Theory]
    [InlineData("tenant.Pedidos", "tenant.Clientes", false)]
    [InlineData("tenant.Pedidos", "platform.Monedas", false)]
    [InlineData("tenant.Pedidos", "platform.Cola", false)]
    [InlineData("platform.Precios", "platform.Monedas", false)]
    [InlineData("tenant.Pedidos", "platform.Precios", true)]
    [InlineData("platform.Precios", "tenant.Pedidos", true)]
    [InlineData("platform.Cola", "platform.Precios", true)]
    public void The_control_flags_a_foreign_key_that_would_leave_its_database(string from, string to, bool crosses) =>
        Assert.Equal(crosses ? [new Dependency(ForeignKey, $"{from} -> {to}")] : [], ForeignKeyCrossings([(from, to)], SampleLocations));

    [Fact]
    public void The_control_flags_queries_functions_and_transactions_that_use_both_databases()
    {
        var probes = typeof(StorageLocationTests).GetNestedTypes(BindingFlags.NonPublic);
        using var graph = new StorageGraph(probes, [typeof(StorageLocationTests).Assembly], new Dictionary<Type, string>
        {
            [typeof(ProbeOrder)] = "tenant.Pedidos",
            [typeof(ProbeCustomer)] = "tenant.Clientes",
            [typeof(ProbePrice)] = "platform.Precios",
            [typeof(ProbeQueued)] = "platform.Cola",
            [typeof(ProbePlatformOrder)] = "platform.PlatformPedidos",
        });

        // La cola está en las dos bases: unida a los precios, que son centrales, no se ve lo que encoló la operativa.
        Assert.Equal(
            [
                new Dependency(Query, "ProbePriceReader -> platform.Cola"),
                new Dependency(Query, "ProbeReader -> platform.Precios"),
                new Dependency(Query, "ProbeSqlReader -> platform.Precios"),
            ],
            QueryCrossings(graph.Queries(typeof(StorageLocationTests).Assembly), SampleLocations).Distinct().OrderBy(item => item.Name, StringComparer.Ordinal));
        Assert.Equal(
            [
                new Dependency(RowLock, "ProbeService.LockPriceAsync -> platform.Precios"),
                new Dependency(Transaction, "ProbeService.WriteBothAsync -> platform.Precios"),
            ],
            TransactionCrossings(graph.Transactions(), SampleLocations, []).OrderBy(item => item.Name, StringComparer.Ordinal));

        var functions = StorageGraph.Functions(
        [
            """CREATE FUNCTION tenant.junta() RETURNS int LANGUAGE sql AS $$ SELECT 1 FROM tenant."Pedidos" p JOIN platform."Precios" t ON true $$;""",
            """CREATE FUNCTION tenant.sola() RETURNS int LANGUAGE sql AS $f$ SELECT 1 FROM tenant."Pedidos" $f$; GRANT SELECT ON platform."Precios" TO x;""",
            """CREATE FUNCTION tenant.vieja() RETURNS int LANGUAGE sql AS $$ SELECT 1 FROM tenant."Pedidos", platform."Precios" $$;""",
            """DROP FUNCTION IF EXISTS tenant.vieja();""",
            """CREATE FUNCTION tenant.de_paso() RETURNS int LANGUAGE sql AS $$ SELECT 1 FROM tenant."Pedidos", platform."Precios" $$; DROP FUNCTION tenant.de_paso();""",
            """CREATE FUNCTION platform.sube_precio() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN UPDATE platform."Precios" SET "Amount" = 1; END $$;""",
            """CREATE FUNCTION platform.no_se_borra() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'no'; END $$;""",
            """CREATE TRIGGER al_pedir AFTER INSERT ON tenant."Pedidos" FOR EACH ROW EXECUTE FUNCTION platform.sube_precio();""",
            """CREATE TRIGGER fijo BEFORE DELETE ON tenant."Pedidos" FOR EACH ROW EXECUTE FUNCTION platform.no_se_borra();""",
            """CREATE TRIGGER fijo BEFORE DELETE ON platform."Precios" FOR EACH ROW EXECUTE FUNCTION platform.no_se_borra();""",
            """CREATE FUNCTION platform.purga() RETURNS int LANGUAGE sql AS $$ DELETE FROM platform."Cola" WHERE NOT EXISTS (SELECT 1 FROM platform."Precios") $$;""",
            """CREATE FUNCTION tenant.en_uso() RETURNS int LANGUAGE sql AS $$ SELECT 1 FROM tenant."Pedidos" UNION SELECT 1 FROM platform."PlatformPedidos" $$;""",
        ]);
        Assert.Equal(
            [
                new Dependency(Function, "platform.purga -> platform.Cola"),
                new Dependency(Function, "platform.sube_precio -> platform.Precios"),
                new Dependency(Function, "tenant.en_uso -> platform.PlatformPedidos"),
                new Dependency(Function, "tenant.junta -> platform.Precios"),
            ],
            FunctionCrossings(functions, SampleLocations).OrderBy(item => item.Name, StringComparer.Ordinal));
    }

    [Fact]
    public void The_control_only_lets_the_known_crossings_go_down()
    {
        Dependency[] found =
            [new(ForeignKey, "tenant.A -> platform.Tenants"), new(ForeignKey, "tenant.B -> platform.Tenants"), new(Transaction, "Nuevo.Metodo -> tenant.A")];
        Crossing[] known = [new(ForeignKey, "* -> platform.Tenants", "ancla"), new(Query, "Viejo -> platform.X", "otro")];

        var issues = CrossingIssues([.. found], known);

        Assert.Equal(2, issues.Count);
        Assert.Contains(issues, issue => issue.StartsWith("transacción | Nuevo.Metodo -> tenant.A: dependencia nueva", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.StartsWith("consulta | Viejo -> platform.X: ya no cruza", StringComparison.Ordinal));
        Assert.Empty(CrossingIssues([.. found], [known[0], new(Transaction, "Nuevo.Metodo -> tenant.A", "corte")]));
    }

    // Anotar una operación mixta no la exime: cada tabla del lado que no manda va en su línea.
    [Fact]
    public void The_control_flags_another_table_in_a_transaction_that_was_already_known()
    {
        (string, IReadOnlySet<string>, IReadOnlySet<string>) operation =
            ("Accesos.QuitarAsync", new HashSet<string> { "platform.Precios", "platform.PlatformPedidos", "tenant.Clientes" }, new HashSet<string>());
        Crossing[] known = [new(Transaction, "Accesos.QuitarAsync -> platform.Precios", "corte")];

        var issue = Assert.Single(CrossingIssues([.. TransactionCrossings([operation], SampleLocations, known)], known));

        Assert.StartsWith("transacción | Accesos.QuitarAsync -> platform.PlatformPedidos: dependencia nueva", issue, StringComparison.Ordinal);
        Assert.Equal([new Dependency(Transaction, "Accesos.QuitarAsync -> tenant.Clientes")], TransactionCrossings([operation], SampleLocations, []));
    }

    /// <summary>El código de producción con la tabla de cada entidad del modelo. <paramref name="others"/> suma ensamblados.</summary>
    internal static StorageGraph ProductionGraph(params Assembly[] others)
    {
        using var context = ArchitectureModel.CreateContext();
        Assembly[] assemblies = [.. Production, .. others];
        return new StorageGraph([.. assemblies.SelectMany(assembly => assembly.GetTypes()).Where(type => !IsMigration(type))], assemblies,
            context.Model.GetEntityTypes().Where(entity => !entity.IsOwned()).ToDictionary(entity => entity.ClrType, TableOf));
    }

    /// <summary>Las tablas que el inventario ubica en alguna de <paramref name="locations"/>.</summary>
    internal static IEnumerable<string> TablesIn(params string[] locations) =>
        Located(File.ReadLines(InventoryPath)).Where(row => locations.Contains(row.Where, StringComparer.Ordinal)).Select(row => row.Table);

    private static string InventoryPath => Path.Combine(SolutionRoot.FullPath, InventoryFile);

    private static string TableOf(Microsoft.EntityFrameworkCore.Metadata.IReadOnlyEntityType entity) =>
        $"{entity.GetSchema()}.{entity.GetTableName()}";

    private static bool IsMigration(Type type) =>
        type.Namespace?.StartsWith("ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations", StringComparison.Ordinal) == true;

    // Una fila del inventario ubica una o varias tablas: | `esquema.Tabla`, `esquema.Otra` | ubicación | motivo | datos personales | familia |.
    private static Location[] Located(IEnumerable<string> lines) =>
    [
        .. lines.Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .Where(cells => cells.Length > 3 && cells[0].Length == 0 && LocatedTables().IsMatch(cells[1]))
            .SelectMany(cells => TableName().Matches(cells[1]).Select(match => new Location(
                match.Groups["table"].Value, cells[2], cells[3], cells.Length == 7 ? cells[5] : ""))),
    ];

    private static List<string> LocationIssues(IReadOnlyCollection<string> tables, IReadOnlyCollection<Location> located)
    {
        var issues = new List<string>();
        issues.AddRange(located.GroupBy(row => row.Table, StringComparer.Ordinal).Where(rows => rows.Count() > 1)
            .Select(rows => $"{rows.Key}: está dos veces."));
        issues.AddRange(tables.Except(located.Select(row => row.Table), StringComparer.Ordinal)
            .Select(table => $"{table}: falta su ubicación. Sumala con su motivo."));
        issues.AddRange(located.Where(row => !tables.Contains(row.Table)).Select(row => $"{row.Table}: ya no existe, sacala."));
        issues.AddRange(located.Where(row => !Locations.Contains(row.Where, StringComparer.Ordinal))
            .Select(row => $"{row.Table}: ubicación desconocida «{row.Where}». Valen: {string.Join(", ", Locations)}."));
        issues.AddRange(located.Where(row => row.Why.Length == 0).Select(row => $"{row.Table}: falta el motivo."));
        return [.. issues.Order(StringComparer.Ordinal)];
    }

    private static IEnumerable<Dependency> ForeignKeyCrossings(IEnumerable<(string From, string To)> keys, Dictionary<string, Location> located) =>
        keys.Where(key => located.ContainsKey(key.From) && located.ContainsKey(key.To)
                && ((InCentral(located[key.From]) && !InCentral(located[key.To]))
                    || (InOperational(located[key.From]) && !InOperational(located[key.To]))))
            .Select(key => new Dependency(ForeignKey, $"{key.From} -> {key.To}"))
            .Distinct();

    private static IEnumerable<Dependency> QueryCrossings(IEnumerable<(string Type, IReadOnlySet<string> Tables)> queries,
        Dictionary<string, Location> located) =>
        queries.SelectMany(query => OtherSide(query.Tables, located)
            .Select(table => new Dependency(Query, $"{query.Type} -> {table}")));

    private static IEnumerable<Dependency> FunctionCrossings(IReadOnlyDictionary<string, IReadOnlySet<string>> functions,
        Dictionary<string, Location> located) =>
        functions.SelectMany(function => OtherSide(function.Value, located, oneTwin: false)
            .Select(table => new Dependency(Function, $"{function.Key} -> {table}")));

    // Escribir en las dos es una operación mixta. Escribir en una apoyándose en una fila bloqueada de la otra también depende de
    // que compartan la transacción, pero se corta distinto: la fila bloqueada se nombra.
    private static IEnumerable<Dependency> TransactionCrossings(
        IEnumerable<(string Name, IReadOnlySet<string> Written, IReadOnlySet<string> Locked)> transactions, Dictionary<string, Location> located,
        IReadOnlyCollection<Crossing> known)
    {
        foreach (var (name, written, locked) in transactions)
        {
            var (central, operational) = Sides(written, located);
            foreach (var table in central.Length > 0 && operational.Length > 0 ? Followed(name, central, operational, known) : [])
            {
                yield return new Dependency(Transaction, $"{name} -> {table}");
            }

            var (lockedCentral, lockedOperational) = Sides([.. written, .. locked], located);
            foreach (var table in operational.Length > 0 ? lockedCentral.Except(central, StringComparer.Ordinal)
                : central.Length > 0 ? lockedOperational : [])
            {
                yield return new Dependency(RowLock, $"{name} -> {table}");
            }
        }
    }

    // De una operación mixta se anotan las tablas del lado que no manda. Cuál es lo dice la lista; de una que no está, el que tiene
    // menos tablas.
    private static string[] Followed(string name, string[] central, string[] operational, IReadOnlyCollection<Crossing> known)
    {
        bool Listed(string[] side) => side.Any(table => known.Any(crossing => crossing.Kind == Transaction && crossing.Dependency == $"{name} -> {table}"));

        return Listed(central) ? central : Listed(operational) || operational.Length < central.Length ? operational : central;
    }

    // Lo que a una consulta le queda en otra base: las tablas centrales, si también usa operativas; si no, las que están en las
    // dos bases, porque unidas a una central solo se ven sus filas de la central. Vacío si no cruza.
    private static string[] OtherSide(IReadOnlySet<string> tables, Dictionary<string, Location> located, bool oneTwin = true)
    {
        var (central, operational) = Sides(tables, located, oneTwin);
        return operational.Length > 0 ? central
            : central.Length > 0 ? [.. tables.Where(table => located.GetValueOrDefault(table)?.Where == WithTheCommit).Order(StringComparer.Ordinal)]
            : [];
    }

    // platform.PlatformX y tenant.X son gemelas: la misma clase atiende a Plataforma o a una organización y elige una, nunca las dos. Una función
    // de la base sí puede mirarlas juntas, así que ahí cuentan.
    private static (string[] Central, string[] Operational) Sides(IEnumerable<string> tables, Dictionary<string, Location> located, bool oneTwin = true)
    {
        const string platformTwin = "platform.Platform";
        var used = tables.Where(located.ContainsKey).ToHashSet(StringComparer.Ordinal);
        return (
            [
                .. used.Where(table => located[table].Where == Central
                        && !(oneTwin && table.StartsWith(platformTwin, StringComparison.Ordinal) && used.Contains($"tenant.{table[platformTwin.Length..]}")))
                    .Order(StringComparer.Ordinal),
            ],
            [.. used.Where(table => located[table].Where == Operational).Order(StringComparer.Ordinal)]);
    }

    private static bool InCentral(Location row) => row.Where != Operational;

    private static bool InOperational(Location row) => row.Where != Central;

    private static List<string> CrossingIssues(HashSet<Dependency> found, IReadOnlyCollection<Crossing> known)
    {
        // «*» es una dependencia uniforme, que se corta una sola vez para todas las que la usan.
        bool Covers(Crossing crossing, Dependency item) => crossing.Kind == item.Kind
            && (crossing.Dependency == item.Name || (crossing.Dependency.StartsWith("* ", StringComparison.Ordinal)
                && item.Name.EndsWith(crossing.Dependency[1..], StringComparison.Ordinal)));

        return
        [
            .. found.Where(item => !known.Any(crossing => Covers(crossing, item)))
                .Select(item => $"{item.Kind} | {item.Name}: dependencia nueva entre la base central y la operativa (ADR 0081). "
                    + $"Dejá junto lo que se confirma junto; si tiene que cruzar, sumala a {CrossingsFile} con su corte de {InventoryFile}.")
                .Order(StringComparer.Ordinal),
            .. known.Where(crossing => !found.Any(item => Covers(crossing, item)))
                .Select(crossing => $"{crossing.Kind} | {crossing.Dependency}: ya no cruza, sacala de {CrossingsFile}.")
                .Order(StringComparer.Ordinal),
        ];
    }

    private static IEnumerable<Crossing> Crossings() =>
        File.ReadLines(Path.Combine(SolutionRoot.FullPath, "tests", "ArquitecturaBaseMultitenant.ArchitectureTests", CrossingsFile))
            .Where(line => line.Length > 0 && line[0] != '#')
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries) is [var kind, var dependency, var cut]
                ? new Crossing(kind, dependency, cut)
                : throw new FormatException($"{CrossingsFile}: «{line}» no dice tipo | dependencia | corte."));

    private static readonly Dictionary<string, Location> SampleLocations = new[]
    {
        new Location("tenant.Pedidos", Operational, "muestra"),
        new Location("tenant.Clientes", Operational, "muestra"),
        new Location("platform.PlatformPedidos", Central, "muestra"),
        new Location("platform.Precios", Central, "muestra"),
        new Location("platform.Monedas", Reference, "muestra"),
        new Location("platform.Cola", WithTheCommit, "muestra"),
    }.ToDictionary(row => row.Table, StringComparer.Ordinal);

    /// <param name="Table">La tabla, <c>esquema.Tabla</c>.</param>
    /// <param name="Where">Su ubicación.</param>
    /// <param name="Why">El motivo.</param>
    /// <param name="Family">Familia del ciclo de vida en E10-R.</param>
    private sealed record Location(string Table, string Where, string Why, string Family = "");

    private sealed record Dependency(string Kind, string Name);

    private sealed record Crossing(string Kind, string Dependency, string Cut);

    [GeneratedRegex(@"^`[a-z_]+\.\w+`(?:\s*,\s*`[a-z_]+\.\w+`)*$")]
    private static partial Regex LocatedTables();

    [GeneratedRegex(@"`(?<table>[a-z_]+\.\w+)`")]
    private static partial Regex TableName();

    // Los cortes y las operaciones mixtas del inventario llevan su clave al principio de la fila: | **clave** | …
    [GeneratedRegex(@"^\| \*\*(?<cut>[a-z0-9-]+)\*\* \|", RegexOptions.Multiline)]
    private static partial Regex CutNames();

#pragma warning disable CA1812, CA1852 // Casos de control que se leen del IL, nunca se instancian.
    private sealed class ProbeOrder
    {
        public string State { get; private set; } = "";

        public void Close() => State = "cerrado";
    }

    private sealed class ProbePlatformOrder
    {
        public string State { get; private set; } = "";

        public void Close() => State = "cerrado";
    }

    private sealed class ProbeCustomer;

    private sealed class ProbePrice
    {
        public decimal Amount { get; private set; }

        public void Raise() => Amount++;
    }

    private sealed class ProbeQueued;

    private sealed class ProbeDbContext(DbContextOptions options) : DbContext(options)
    {
        public DbSet<ProbeOrder> Orders => Set<ProbeOrder>();

        public DbSet<ProbePlatformOrder> PlatformOrders => Set<ProbePlatformOrder>();

        public DbSet<ProbeCustomer> Customers => Set<ProbeCustomer>();

        public DbSet<ProbePrice> Prices => Set<ProbePrice>();

        public DbSet<ProbeQueued> Queue => Set<ProbeQueued>();
    }

    // Une las dos bases a través de otro método que devuelve la consulta.
    private sealed class ProbeReader(ProbeDbContext context)
    {
        public Task<int> CountAsync() => context.Orders.CountAsync(order => Prices().Any(price => price.Amount > 0));

        public Task<int> CountOwnAsync() => context.Orders.CountAsync(order => context.Customers.Any());

        private IQueryable<ProbePrice> Prices() => context.Prices.AsNoTracking();
    }

    private sealed class ProbePriceReader(ProbeDbContext context)
    {
        public Task<int> CountQueuedAsync() => context.Prices.CountAsync(price => context.Queue.Any());
    }

    private sealed class ProbeSqlReader(ProbeDbContext context)
    {
        public Task<int> CountAsync() => context.Database
            .SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM tenant."Pedidos" p JOIN platform."Precios" t ON true""").SingleAsync();
    }

    private interface IProbeRepository
    {
        Task<ProbeOrder> GetOrderAsync();

        Task<ProbePlatformOrder> GetPlatformOrderAsync();

        Task<ProbePrice> GetPriceAsync();

        Task<int> LockPriceAsync();

        void Add(ProbeOrder order);

        void Add(ProbePrice price);
    }

    private sealed class ProbeRepository(ProbeDbContext context) : IProbeRepository
    {
        public Task<ProbeOrder> GetOrderAsync() => context.Orders.SingleAsync();

        public Task<ProbePlatformOrder> GetPlatformOrderAsync() => context.PlatformOrders.SingleAsync();

        public Task<ProbePrice> GetPriceAsync() => context.Prices.SingleAsync();

        public Task<int> LockPriceAsync() => context.Database.ExecuteSqlAsync($"""SELECT 1 FROM platform."Precios" FOR SHARE""");

        public void Add(ProbeOrder order) => context.Orders.Add(order);

        public void Add(ProbePrice price) => context.Prices.Add(price);
    }

    private sealed class ProbeService(IUnitOfWork unitOfWork, IProbeRepository repository)
    {
        public Task<Result> WriteBothAsync(CancellationToken ct) =>
            unitOfWork.ExecuteInTransactionAsync(async _ =>
            {
                (await repository.GetOrderAsync()).Close();
                (await repository.GetPriceAsync()).Raise();
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);

        // Lee el precio sin cambiarlo: no es una operación mixta.
        public Task<Result> WriteOneAsync(CancellationToken ct) =>
            unitOfWork.ExecuteInTransactionAsync(async _ =>
            {
                (await repository.GetOrderAsync()).Close();
                return (await repository.GetPriceAsync()).Amount > 0 ? Result.Success() : Result.Success();
            }, CommitPolicy.OnSuccess, ct);

        // Atiende a la organización o a Plataforma: elige una de las dos gemelas.
        public Task<Result> CloseEitherAsync(bool platform, CancellationToken ct) =>
            unitOfWork.ExecuteInTransactionAsync(async _ =>
            {
                if (platform)
                {
                    (await repository.GetPlatformOrderAsync()).Close();
                }
                else
                {
                    (await repository.GetOrderAsync()).Close();
                }

                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);

        // Agrega un pedido con el precio bloqueado: la otra sobrecarga de Add no cuenta.
        public Task<Result> LockPriceAsync(CancellationToken ct) =>
            unitOfWork.ExecuteInTransactionAsync(async _ =>
            {
                await repository.LockPriceAsync();
                repository.Add(new ProbeOrder());
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
    }
#pragma warning restore CA1812, CA1852
}
