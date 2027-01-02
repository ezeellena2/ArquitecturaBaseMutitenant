using System.Reflection;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// Cada columna que busca un reader con <c>ApplySearch</c> tiene su índice GIN trigram sobre
/// <c>f_unaccent(lower(columna))</c>, la misma expresión de la búsqueda (paginado-y-busqueda.md). Las columnas salen
/// del código de los readers; las que se buscan dentro de una subconsulta van en <see cref="Indirect"/>, y las que se
/// buscan con SQL, en <see cref="SqlSearches"/>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class SearchIndexTests(ApiFactory factory)
{
    private const string ApplySearchCall = "ApplySearch(";

    // PlatformReader busca la organización sobre una consulta armada antes, y al Dueño con subconsultas.
    private static readonly SearchedColumn[] Indirect =
    [
        new("platform", "Tenants", "Name"),
        new("platform", "Tenants", "Slug"),
        new("identity", "AspNetUsers", "DisplayName"),
        new("identity", "AspNetUsers", "Email"),
        new("platform", "PendingTenantOwners", "Address"),
        // RoleReader reutiliza la consulta base al contar los filtros de C3.
        new("tenant", "Roles", "Name"),
        new("tenant", "Roles", "Description"),
        // NoticeHistoryReader filtra antes por el período y por lo que cada área deja ver.
        new("tenant", "NoticeEntries", "Label"),
        new("tenant", "NoticeEntries", "SubjectLabel"),
    ];

    // OrganizationAuditReader busca con SQL en el texto de los cambios: "Changes" es jsonb y ApplySearch no lo pasa a
    // texto. Usa la misma expresión de ApplySearch, sobre "Changes"::text, y cada columna tiene su índice trigram.
    // FormCatalogReader busca de una vez los parecidos de varias opciones que nombra el asistente (unnest y LATERAL), con la
    // misma expresión sobre el texto y el código.
    private static readonly SqlSearch[] SqlSearches =
    [
        new("OrganizationAuditReader.cs", new("tenant", "AuditEntries", "EntityType"),
            "public.f_unaccent(lower(\"EntityType\")) LIKE public.f_unaccent(lower({pattern}))"),
        new("OrganizationAuditReader.cs", new("tenant", "AuditEntries", "Changes"),
            "public.f_unaccent(lower(\"Changes\"::text)) LIKE public.f_unaccent(lower({pattern}))"),
        new("OrganizationAuditReader.cs", new("identity", "AspNetUsers", "DisplayName"),
            "public.f_unaccent(lower(actor.\"DisplayName\")) LIKE public.f_unaccent(lower({pattern}))"),
        new("FormCatalogReader.cs", new("tenant", "FormCatalogItems", "Text"),
            "public.f_unaccent(lower(item.\"Text\")) LIKE public.f_unaccent(lower(wanted.\"Pattern\"))", Module: "Forms"),
        new("FormCatalogReader.cs", new("tenant", "FormCatalogItems", "Code"),
            "public.f_unaccent(lower(item.\"Code\")) LIKE public.f_unaccent(lower(wanted.\"Pattern\"))", Module: "Forms"),
    ];

    // Los readers de un módulo leen con context.Set<T>(), que el detector de arriba no resuelve: cada módulo que entra declara
    // la carpeta de sus readers y las columnas que buscan, y el control pide que coincidan con sus ApplySearch y su índice. Las
    // búsquedas de un módulo (y las de SqlSearches que dicen su módulo) se esperan solo con el módulo instalado.
    private static readonly ModuleSearch[] ModuleSearches =
    [
        new("Forms", Path.Combine("Persistence", "Readers"),
        [
            new("platform", "FormTemplateCategories", "Name"),
            new("platform", "FormTemplateVersions", "Name"),
            new("platform", "FormTemplates", "Name"),
            new("tenant", "FormCatalogs", "Name"),
            new("tenant", "FormCatalogItems", "Text"),
            new("tenant", "FormCatalogItems", "Code"),
            new("tenant", "FormDefinitions", "Name"),
            // E15 (B4): la búsqueda de la planilla y la condición «contiene» miran los textos de las respuestas; el índice
            // trigram es parcial, de los textos largos, que es lo único que busca la planilla.
            new("tenant", "FormRecordValues", "TextValue"),
            // E16: el listado de los datos de las personas busca por el nombre o la clave, y los datos para un filtro, por el nombre.
            new("tenant", "FormPersonDataDefinitions", "Name"),
            new("tenant", "FormPersonDataDefinitions", "Key"),
            new("tenant", "FormDocuments", "SearchText"),
            // E26: las opciones de carpetas buscan por su nombre y por el de la que las contiene.
            new("tenant", "FormFolders", "Name"),
        ],
        // E15 (B6): las opciones de catálogo de «Filtros» se buscan por su última etiqueta sellada, una proyección agrupada por
        // opción sobre las filas de una sola pregunta, que ya acota (TenantId, FieldId, ChoiceId). Un índice trigram sobre
        // "ChoiceLabel" no se usaría y pesaría en cada respuesta que se guarda.
        Projections:
        [
            new("FormRecordReader.Facets.cs", "Label"),
            new("FormDocumentReader.cs", "Label"),
        ]),
        new("Helpdesk", Path.Combine("Persistence", "Readers"),
        [
            new("tenant", "HelpdeskRequests", "Title"),
            new("tenant", "HelpdeskRequests", "Description"),
            new("tenant", "HelpdeskRequests", "JiraKey"),
            new("platform", "HelpdeskTickets", "Title"),
            new("platform", "HelpdeskTickets", "JiraKey"),
        ],
        // Las fallas de Sistema llevan un título fijo y su referencia. Son pocas por organización y se acotan antes de buscar.
        Projections:
        [
            new("HelpdeskRequestReader.cs", "Number"),
        ]),
    ];

    private static readonly Regex SqlLike = new(@"\bI?LIKE\b", RegexOptions.CultureInvariant);

    private static readonly Regex Source = new(@"context\.(?<set>\w+)", RegexOptions.CultureInvariant);

    private static readonly Regex SimpleField = new(
        @"^(?<p>\w+)\s*=>\s*(?:\k<p>\.(?<property>\w+)|EF\.Property<string\??>\(\s*\k<p>\s*,\s*nameof\(\w+\.(?<property>\w+)\)\s*\))$",
        RegexOptions.CultureInvariant);

    [Fact]
    public async Task Every_column_a_reader_searches_has_a_trigram_index_with_the_search_expression()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = factory.Services.CreateAsyncScope();
        var model = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Model;
        var fields = ReaderSearchFields(ReadersDirectory()).ToArray();
        var resolved = fields.Where(field => field.Set is not null).Select(field => Column(model, field)).ToArray();

        // Sin la fuente en la misma sentencia, la columna tiene que estar en la lista de búsquedas indirectas.
        Assert.True(resolved.Length >= 10, "Los readers buscan al menos diez columnas con ApplySearch.");
        Assert.Empty(fields.Where(field => field.Set is null
                && !Indirect.Any(column => column.Column == field.Property))
            .Select(field => $"{field.File}: {field.Property}"));

        var indexes = await TrigramIndexesAsync(cancellationToken);
        Assert.Empty(resolved.Concat(Indirect).Distinct()
            .Where(column => !indexes.Any(index => index.Schema == column.Schema && index.Table == column.Table
                && index.Definition.Contains("f_unaccent(lower(", StringComparison.Ordinal)
                && index.Definition.Contains($"\"{column.Column}\"", StringComparison.Ordinal)))
            .Select(column => $"{column.Schema}.{column.Table}.{column.Column}"));
    }

    [Fact]
    public async Task A_search_written_in_sql_uses_the_search_expression_and_has_its_trigram_index()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        // Los readers del núcleo y los de cada módulo instalado declarado en ModuleSearches.
        var sqlSearches = ExpectedSqlSearches(InstalledModules.IsInstalled);
        var sources = ExpectedModuleSearches(InstalledModules.IsInstalled)
            .Select(module => Path.Combine(InfrastructureDirectory(), module.Directory)).Prepend(ReadersDirectory())
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            .ToDictionary(path => Path.GetFileName(path), File.ReadAllText, StringComparer.Ordinal);

        // Un reader que busca con LIKE en SQL (FromSql o Database.SqlQuery) está en la lista, con la expresión de ApplySearch y
        // no con ILIKE.
        Assert.Equal(sqlSearches.Select(search => search.File).Distinct().Order(StringComparer.Ordinal),
            sources.Where(source => (source.Value.Contains("FromSql", StringComparison.Ordinal)
                        || source.Value.Contains("SqlQuery", StringComparison.Ordinal))
                    && SqlLike.IsMatch(source.Value))
                .Select(source => source.Key).Order(StringComparer.Ordinal));
        Assert.Empty(sqlSearches.Where(search => !sources[search.File].Contains(search.Expression, StringComparison.Ordinal))
            .Select(search => $"{search.File}: {search.Expression}"));
        Assert.DoesNotContain(sqlSearches.Select(search => search.File).Distinct(),
            file => sources[file].Contains("ILIKE", StringComparison.OrdinalIgnoreCase));

        var indexes = await TrigramIndexesAsync(cancellationToken);
        Assert.Empty(sqlSearches.Select(search => search.Column)
            .Where(column => !indexes.Any(index => index.Schema == column.Schema && index.Table == column.Table
                && index.Definition.Contains("f_unaccent(lower(", StringComparison.Ordinal)
                && index.Definition.Contains($"\"{column.Column}\"", StringComparison.Ordinal)))
            .Select(column => $"{column.Schema}.{column.Table}.{column.Column}"));
    }

    [Fact]
    public async Task Every_column_a_module_reader_searches_is_declared_and_has_its_trigram_index()
    {
        var indexes = await TrigramIndexesAsync(TestContext.Current.CancellationToken);
        foreach (var module in ExpectedModuleSearches(InstalledModules.IsInstalled))
        {
            var fields = ReaderSearchFields(Path.Combine(InfrastructureDirectory(), module.Directory)).ToArray();
            Assert.NotEmpty(fields);
            // Cada excepción nombra su reader y su campo, y sigue en pie: otra búsqueda con el mismo nombre en otro reader
            // no entra por ella y pide su columna con índice.
            var projections = module.Projections ?? [];
            var projected = fields.Where(field => projections.Any(projection => projection.File == field.File
                && projection.Property == field.Property)).ToArray();
            Assert.Equal(projections.Select(projection => $"{projection.File}: {projection.Property}").Order(StringComparer.Ordinal),
                projected.Select(field => $"{field.File}: {field.Property}").Distinct().Order(StringComparer.Ordinal));
            var searched = fields.Except(projected).Select(field => field.Property).Distinct().Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(module.Columns.Select(column => column.Column).Distinct().Order(StringComparer.Ordinal), searched);
            Assert.Empty(module.Columns
                .Where(column => !indexes.Any(index => index.Schema == column.Schema && index.Table == column.Table
                    && index.Definition.Contains("f_unaccent(lower(", StringComparison.Ordinal)
                    && index.Definition.Contains($"\"{column.Column}\"", StringComparison.Ordinal)))
                .Select(column => $"{column.Schema}.{column.Table}.{column.Column}"));
        }
    }

    // Sin un módulo no están sus readers: no se esperan sus búsquedas en SQL ni su carpeta, y sí las del núcleo.
    [Fact]
    public void Without_a_module_its_searches_are_not_expected_and_the_core_ones_are()
    {
        foreach (var module in ModuleSearches.Select(search => search.Module).Concat(SqlSearches.Select(search => search.Module))
            .OfType<string>().Distinct(StringComparer.Ordinal))
        {
            Assert.DoesNotContain(ExpectedSqlSearches(installed => installed != module), search => search.Module == module);
            Assert.DoesNotContain(ExpectedModuleSearches(installed => installed != module), search => search.Module == module);
            Assert.Equal(SqlSearches.Where(search => search.Module is null),
                ExpectedSqlSearches(installed => installed != module).Where(search => search.Module is null));
        }
    }

    private static SqlSearch[] ExpectedSqlSearches(Func<string, bool> installed) =>
        [.. SqlSearches.Where(search => search.Module is null || installed(search.Module))];

    private static ModuleSearch[] ExpectedModuleSearches(Func<string, bool> installed) =>
        [.. ModuleSearches.Where(search => installed(search.Module))];

    private static string InfrastructureDirectory() => Path.Combine(FindRepositoryRoot(), "src", "ArquitecturaBaseMultitenant.Infrastructure");

    private static string ReadersDirectory() => Path.Combine(FindRepositoryRoot(), "src",
        "ArquitecturaBaseMultitenant.Infrastructure", "Persistence", "Readers");

    private static SearchedColumn Column(IModel model, SearchField field)
    {
        var set = typeof(ApplicationDbContext).GetProperty(field.Set!,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"{field.File}: context.{field.Set} is not a DbSet.");
        var entity = model.FindEntityType(set.PropertyType.GetGenericArguments()[0])!;
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        var property = entity.FindProperty(field.Property)
            ?? throw new InvalidOperationException($"{field.File}: {field.Set}.{field.Property} is not mapped.");
        return new SearchedColumn(entity.GetSchema()!, entity.GetTableName()!, property.GetColumnName(table)!);
    }

    // Cada campo simple de ApplySearch (x => x.Columna o EF.Property) con el DbSet de su sentencia, si lo hay.
    private static IEnumerable<SearchField> ReaderSearchFields(string directory)
    {
        foreach (var path in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(path);
            for (var call = source.IndexOf(ApplySearchCall, StringComparison.Ordinal); call >= 0;
                 call = source.IndexOf(ApplySearchCall, call + 1, StringComparison.Ordinal))
            {
                var statementStart = source.LastIndexOfAny([';', '{', '}'], call) + 1;
                var set = Source.Match(source[statementStart..call]);
                foreach (var argument in Arguments(source, call + ApplySearchCall.Length).Skip(1))
                {
                    var field = SimpleField.Match(argument);
                    if (field.Success)
                        yield return new SearchField(Path.GetFileName(path), set.Success ? set.Groups["set"].Value : null,
                            field.Groups["property"].Value);
                }
            }
        }
    }

    // Los argumentos de primer nivel de una llamada, desde después de su paréntesis de apertura.
    private static List<string> Arguments(string source, int start)
    {
        var arguments = new List<string>();
        var depth = 0;
        var from = start;
        for (var position = start; position < source.Length; position++)
        {
            switch (source[position])
            {
                case '(' or '[' or '{':
                    depth++;
                    break;
                case ')' or ']' or '}' when depth > 0:
                    depth--;
                    break;
                case ')':
                    arguments.Add(source[from..position].Trim());
                    return arguments;
                case ',' when depth == 0:
                    arguments.Add(source[from..position].Trim());
                    from = position + 1;
                    break;
            }
        }

        throw new InvalidOperationException("An ApplySearch call is not closed.");
    }

    private async Task<List<(string Schema, string Table, string Definition)>> TrigramIndexesAsync(
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT schemaname, tablename, indexdef FROM pg_indexes
            WHERE indexdef ILIKE '%USING gin%' AND indexdef LIKE '%gin_trgm_ops%'
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var indexes = new List<(string, string, string)>();
        while (await reader.ReadAsync(cancellationToken))
            indexes.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        return indexes;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArquitecturaBaseMultitenant.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("ArquitecturaBaseMultitenant.slnx was not found.");
    }

    private sealed record SearchField(string File, string? Set, string Property);

    private sealed record SearchedColumn(string Schema, string Table, string Column);

    // Module: el módulo quitable del reader, o null si es del núcleo.
    private sealed record SqlSearch(string File, SearchedColumn Column, string Expression, string? Module = null);

    // Projections: los campos de una proyección (reader y campo) que se buscan sin índice, porque la consulta ya está acotada a un padre con sus
    // pocas filas (como los órdenes sin índice de SortIndexTests). Cada uno lleva su motivo y su excepción en paginado-y-busqueda.md.
    private sealed record ModuleSearch(string Module, string Readers, SearchedColumn[] Columns, ProjectionSearch[]? Projections = null)
    {
        public string Directory => Path.Combine("Modules", Module, Readers);
    }

    private sealed record ProjectionSearch(string File, string Property);
}
