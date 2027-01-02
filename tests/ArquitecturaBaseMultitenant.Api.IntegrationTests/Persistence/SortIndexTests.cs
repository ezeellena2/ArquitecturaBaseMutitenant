using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Isolation;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// Comprueba índices por espacio, campo de orden e identificador para cada orden admitido. Protege el
/// soporte del paginado estable en base: el Widget de prueba y cada <see cref="SortMap{T}"/> de los lectores reales
/// (paginado-y-busqueda.md). En una tabla privada el índice es <c>(TenantId, campo, Id)</c>; en una global termina en
/// <c>(campo, Id)</c>, detrás de la columna por la que filtra el lector si la hay (TenantDomains, por organización).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class SortIndexTests(ApiFactory factory)
{
    // Los SortMap de una proyección no ordenan una tabla: cada campo dice la columna que ordena, o null cuando sale de la
    // cuenta global (nombre o correo) de una lista acotada a una organización o empresa, o de una cuenta en SQL (el estado
    // de una persona, por su circuito), que ningún índice de una tabla resuelve. Un SortMap de proyección nuevo entra acá.
    private static readonly ProjectedSortField[] Projected =
    [
        new("CompanyMembershipReader.Sort", "displayName", null),
        new("CompanyMembershipReader.Sort", "email", null),
        new("CompanyMembershipReader.Sort", "state", null),
        new("CompanyMembershipReader.Sort", "invitationDelivery", null),
        new("CompanyMembershipReader.Sort", "invitationExpiresAtUtc", null),
        new("CompanyMembershipReader.CandidateSort", "displayName", null),
        new("OrganizationUserReader.Sort", "displayName", null),
        new("OrganizationUserReader.Sort", "email", null),
        new("OrganizationUserReader.Sort", "state", null),
        new("OrganizationUserReader.Sort", "invitationDelivery", null),
        new("OrganizationUserReader.Sort", "invitationExpiresAtUtc", null),
        new("OrganizationUserReader.Sort", "createdAtUtc", new("tenant", "Members", "CreatedAtUtc")),
        new("PlatformAccountReader.Sort", "name", new("identity", "AspNetUsers", "DisplayName")),
        // Una cuenta muestra su teléfono principal o su correo, su último ingreso, su estado y la entrega de su invitación;
        // un pedido de recuperación, el nombre de su cuenta.
        new("PlatformAccountReader.Sort", "contact", null),
        new("PlatformAccountReader.Sort", "lastSignInAtUtc", null),
        new("PlatformAccountReader.Sort", "state", null),
        new("PlatformAccountReader.Sort", "invitationDelivery", null),
        // El nombre es de la organización, no se copia a cada pedido.
        new("PlatformModuleRequestReader.Sort", "organizationName", new("platform", "Tenants", "Name")),
        new("PlatformModuleRequestReader.Sort", "state", new("platform", "ModuleRequests", "State")),
        new("PlatformModuleRequestReader.Sort", "requestedAtUtc", new("platform", "ModuleRequests", "RequestedAtUtc")),
        new("AccountRecoveryReader.Sort", "accountName", null),
        new("AccountRecoveryReader.Sort", "createdAt", new("platform", "AccountRecoveryRequests", "CreatedAtUtc")),
        new("AccountRecoveryReader.Sort", "createdAtUtc", new("platform", "AccountRecoveryRequests", "CreatedAtUtc")),
        new("AccountRecoveryReader.Sort", "status", new("platform", "AccountRecoveryRequests", "Status")),
        // Un rol cuenta sus personas y los permisos de su alcance; una empresa, sus miembros activos; una organización toma
        // sus contadores y el Dueño que muestra su fila (el nombre o, sin nombre, el correo).
        new("RoleReader.Sort", "name", new("tenant", "Roles", "Name")),
        new("RoleReader.Sort", "type", new("tenant", "Roles", "IsSystemRole")),
        new("RoleReader.Sort", "scope", new("tenant", "Roles", "Scope")),
        new("RoleReader.Sort", "userCount", null),
        new("RoleReader.Sort", "permissions", null),
        new("RoleReader.Sort", "createdAtUtc", new("tenant", "Roles", "CreatedAtUtc")),
        new("CompanyReader.Sort", "name", new("tenant", "Companies", "Name")),
        new("CompanyReader.Sort", "taxId", new("tenant", "Companies", "TaxNumber")),
        new("CompanyReader.Sort", "timeZoneId", new("tenant", "Companies", "TimeZoneId")),
        new("CompanyReader.Sort", "memberCount", null),
        new("CompanyReader.Sort", "status", new("tenant", "Companies", "Status")),
        new("CompanyReader.Sort", "createdAtUtc", new("tenant", "Companies", "CreatedAtUtc")),
        new("PlatformReader.Sort", "name", new("platform", "Tenants", "Name")),
        new("PlatformReader.Sort", "createdAtUtc", new("platform", "Tenants", "CreatedAtUtc")),
        new("PlatformReader.Sort", "ownerName", null),
        new("PlatformReader.Sort", "companyCount", null),
        new("PlatformReader.Sort", "memberCount", null),
        new("PlatformReader.Sort", "status", new("platform", "Tenants", "Status")),
    ];

    // Los SortMap de proyección de cada módulo quitable: se esperan solo con el módulo instalado, así su retiro no toca esta lista.
    private static readonly Dictionary<string, ProjectedSortField[]> ModuleProjected = new(StringComparer.Ordinal)
    {
        ["Assistant"] =
        [
            // El orden inicial combina principal primero y nombre. Los campos independientes tienen su índice.
            new("AssistantAgentRepository.Sort", "default", null),
            new("AssistantAgentRepository.Sort", "name", new("tenant", "AssistantAgents", "Name")),
            new("AssistantAgentRepository.Sort", "isPrimary", new("tenant", "AssistantAgents", "IsPrimary")),
            new("AssistantAgentRepository.Sort", "status", new("tenant", "AssistantAgents", "IsActive")),
        ],
        ["Helpdesk"] =
        [
            // La lista reúne los pedidos con los incidentes de Sistema, siempre de una organización. El número ordena primero por
            // su largo, para que SOP-9 vaya antes que SOP-10.
            new("HelpdeskRequestReader.Sort", "createdAt", new("tenant", "HelpdeskRequests", "CreatedAtUtc")),
            new("HelpdeskRequestReader.Sort", "title", new("tenant", "HelpdeskRequests", "Title")),
            new("HelpdeskRequestReader.Sort", "type", new("tenant", "HelpdeskRequests", "Type")),
            new("HelpdeskRequestReader.Sort", "status", new("tenant", "HelpdeskRequests", "Status")),
            new("HelpdeskRequestReader.Sort", "number", null),
        ],
        ["WhatsApp"] =
        [
            // WhatsApp: un equipo cuenta sus integrantes; una plantilla resume su categoría, su estado y su fecha con lo que dijo Meta;
            // una difusión cuenta entregados y leídos de sus destinatarios, y su fecha elige entre tres. Los destinatarios son los de
            // una difusión, con su estado y su fecha calculados y el nombre del contacto.
            new("WhatsAppTeamReader.Sort", "name", new("tenant", "WhatsAppTeams", "Name")),
            new("WhatsAppTeamReader.Sort", "inbox", new("tenant", "WhatsAppTeams", "Inbox")),
            new("WhatsAppTeamReader.Sort", "memberCount", null),
            new("WhatsAppTeamReader.Sort", "notice", new("tenant", "WhatsAppTeams", "NotifyAfterMinutes")),
            new("WhatsAppTemplateReader.Sort", "name", new("tenant", "WhatsAppTemplates", "Name")),
            new("WhatsAppTemplateReader.Sort", "category", null),
            new("WhatsAppTemplateReader.Sort", "status", null),
            new("WhatsAppTemplateReader.Sort", "updatedAtUtc", null),
            new("WhatsAppBroadcastReader.Sort", "name", new("tenant", "WhatsAppBroadcasts", "Name")),
            new("WhatsAppBroadcastReader.Sort", "template", new("tenant", "WhatsAppBroadcasts", "TemplateName")),
            new("WhatsAppBroadcastReader.Sort", "recipients", new("tenant", "WhatsAppBroadcasts", "Recipients")),
            new("WhatsAppBroadcastReader.Sort", "status", new("tenant", "WhatsAppBroadcasts", "Status")),
            new("WhatsAppBroadcastReader.Sort", "delivered", null),
            new("WhatsAppBroadcastReader.Sort", "read", null),
            new("WhatsAppBroadcastReader.Sort", "date", null),
            new("WhatsAppBroadcastReader.RecipientSort", "contact", null),
            new("WhatsAppBroadcastReader.RecipientSort", "number", null),
            new("WhatsAppBroadcastReader.RecipientSort", "status", null),
            new("WhatsAppBroadcastReader.RecipientSort", "changedAtUtc", null),
            // Las tablas de la ficha de un contacto ordenan solo sus filas, que ya filtra el índice por contacto: (TenantId, CustomerId)
            // en las conversaciones y (TenantId, CustomerId, SentAtUtc) en los destinatarios.
            new("WhatsAppContactReader.ConversationSort", "startedAtUtc", null),
            new("WhatsAppContactReader.ConversationSort", "team", null),
            new("WhatsAppContactReader.ConversationSort", "messageCount", null),
            new("WhatsAppBroadcastReader.ContactBroadcastSort", "name", null),
            new("WhatsAppBroadcastReader.ContactBroadcastSort", "sentAtUtc", null),
            new("WhatsAppBroadcastReader.ContactBroadcastSort", "status", null),
        ],
        ["Forms"] =
        [
            // E22: la categoría y el uso agregado salen de relaciones de Plataforma.
            new("FormTemplateReader.Sort", "name", new("platform", "FormTemplates", "Name")),
            new("FormTemplateReader.Sort", "category", null),
            new("FormTemplateReader.Sort", "state", new("platform", "FormTemplates", "State")),
            new("FormTemplateReader.Sort", "usedByCount", null),
            new("FormTemplateReader.Sort", "lastPublishedAtUtc", new("platform", "FormTemplates", "LastPublishedAtUtc")),
            new("FormDocumentReader.Sort", "formName", new("tenant", "FormDefinitions", "Name")),
            // El nombre combina identidad y agenda; el número visible combina el prefijo y un correlativo de otro recurso.
            new("FormDocumentReader.Sort", "sender", null),
            new("FormDocumentReader.Sort", "senderKind", new("tenant", "FormDocuments", "Inbox")),
            new("FormDocumentReader.Sort", "receivedAtUtc", new("tenant", "FormDocuments", "ReceivedAtUtc")),
            new("FormDocumentReader.Sort", "state", new("tenant", "FormDocuments", "State")),
            new("FormDocumentReader.Sort", "company", new("tenant", "Companies", "Name")),
            new("FormDocumentReader.Sort", "record", null),
            new("FormDocumentReader.Sort", "deleteAtUtc", new("tenant", "FormDocuments", "DeleteAtUtc")),
            // Formularios (E12, §3): un catálogo cuenta sus opciones y resume su estado con ellas; el nombre, el origen y el tipo
            // son columnas de la tabla.
            new("FormCatalogReader.Sort", "name", new("tenant", "FormCatalogs", "Name")),
            new("FormCatalogReader.Sort", "source", new("tenant", "FormCatalogs", "Source")),
            new("FormCatalogReader.Sort", "valueType", new("tenant", "FormCatalogs", "ValueType")),
            new("FormCatalogReader.Sort", "optionsCount", null),
            new("FormCatalogReader.Sort", "usedByCount", null),
            new("FormCatalogReader.Sort", "status", null),
            // Formularios (E14, §3): un formulario proyecta la cantidad de preguntas del borrador, su estado y su último cambio.
            new("FormReader.Sort", "name", new("tenant", "FormDefinitions", "Name")),
            // Los conteos y últimas cargas de cada miembro son proyecciones acotadas por RespondentUserId.
            new("FormEntryReader.Sort", "name", null),
            new("FormEntryReader.Sort", "ownCount", null),
            new("FormEntryReader.Sort", "lastOwnNumber", null),
            new("FormEntryReader.Sort", "lastOwnAtUtc", null),
            new("FormReader.Sort", "questionCount", null),
            new("FormReader.Sort", "status", null),
            new("FormReader.Sort", "appOnly", null),
            new("FormReader.Sort", "pending", null),
            new("FormReader.Sort", "updatedAtUtc", new("tenant", "FormDefinitions", "ModifiedAtUtc")),
            // Respuestas en la lista (E15, B10, precisión 3): la cantidad y la última respuesta salen del estado y de FormRecords, y el
            // nombre de overview, de la versión activa; una organización tiene pocos formularios, y se ordenan sin índice.
            new("FormReader.Sort", "recordCount", null),
            new("FormReader.Sort", "lastRecordNumber", null),
            new("FormReader.Sort", "lastRecordAtUtc", null),
            new("FormReader.OverviewSort", "name", null),
            new("FormReader.OverviewSort", "appOnly", null),
            new("FormReader.OverviewSort", "pending", null),
            new("FormReader.OverviewSort", "recordCount", null),
            new("FormReader.OverviewSort", "lastRecordNumber", null),
            new("FormReader.OverviewSort", "lastRecordAtUtc", null),
            // Respuestas (E15, B4, precisión 2): la planilla ordena las respuestas de un formulario, y sus índices empiezan por
            // (TenantId, DefinitionId, …): el número y la fecha de envío son columnas de la respuesta, con su índice en ese alcance.
            // El tipo y el canal ordenan las del formulario, que ya acota ese prefijo, y el valor de una pregunta o de un dato
            // sellado sale de una unión con FormRecordValues. La B12 mide sus planes con EXPLAIN.
            new("FormRecordQueryFilters.Sort", "number", new("tenant", "FormRecords", "Number", Scope: "DefinitionId")),
            new("FormRecordQueryFilters.Sort", "submittedAtUtc", new("tenant", "FormRecords", "SubmittedAtUtc", Scope: "DefinitionId")),
            new("FormRecordQueryFilters.Sort", "respondentKind", null),
            new("FormRecordQueryFilters.Sort", "channel", null),
            new("FormRecordQueryFilters.Sort", "state", null),
            new("FormRecordQueryFilters.Sort", "corrected", null),
            new("FormRecordQueryFilters.Sort", "unresolvedActions", null),
            new("FormRecordQueryFilters.Sort", "answerText", null),
            new("FormRecordQueryFilters.Sort", "answerNumber", null),
            new("FormRecordQueryFilters.Sort", "answerDate", null),
            new("FormRecordQueryFilters.Sort", "answerBool", null),
            // Datos de las personas (E16): la posición, el nombre y el tipo son columnas de la definición, con su índice. La clave
            // es única en la organización, la fuente sale de su catálogo y el estado es el circuito de 264; una organización tiene a
            // lo sumo FormPersonDataDefinition.MaxActive datos activos, y se ordenan sin índice.
            new("FormPersonDataReader.Sort", "position", new("tenant", "FormPersonDataDefinitions", "Position")),
            new("FormPersonDataReader.Sort", "name", new("tenant", "FormPersonDataDefinitions", "Name")),
            new("FormPersonDataReader.Sort", "key", null),
            new("FormPersonDataReader.Sort", "type", new("tenant", "FormPersonDataDefinitions", "Type")),
            new("FormPersonDataReader.Sort", "catalogName", null),
            new("FormPersonDataReader.Sort", "status", null),
            // La tabla de valores (E16, B4) ordena a las personas que lista Usuarios: el nombre sale de la cuenta, como en Usuarios,
            // y el valor de un dato, del jsonb de su fila (264, lo vacío al final).
            new("FormPersonDataReader.PeopleSort", "name", null),
            new("FormPersonDataReader.PeopleSort", "attribute", null),
        ],
    };

    private static readonly Regex BtreeColumns = new(@"USING btree \((?<columns>[^)]*)\)", RegexOptions.CultureInvariant);

    [Fact]
    public async Task Every_widget_sort_field_has_tenant_first_index_with_id_tie_breaker()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await WidgetQueryFixture.CreateAsync(factory, Guid.NewGuid(), cancellationToken);
        var entity = fixture.Context.Model.FindEntityType(typeof(Widget));
        Assert.NotNull(entity);

        foreach (var sortField in WidgetQueryFixture.SortableFields)
        {
            var propertyName = MemberName(sortField.Value);
            Assert.Contains(entity.GetIndexes(), index =>
                index.Properties.Select(property => property.Name)
                    .SequenceEqual(["TenantId", propertyName, "Id"]));
        }

        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT indexdef FROM pg_indexes WHERE schemaname = 'tenant' AND tablename = 'Widgets'
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var definitions = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            definitions.Add(reader.GetString(0));
        }

        Assert.Contains(definitions, definition => definition.Contains("\"TenantId\", \"Name\", \"Id\"", StringComparison.Ordinal));
        Assert.Contains(definitions, definition => definition.Contains("\"TenantId\", \"CreatedAtUtc\", \"Id\"", StringComparison.Ordinal));
        Assert.Contains(definitions, definition => definition.Contains("USING gin", StringComparison.OrdinalIgnoreCase)
            && definition.Contains("f_unaccent", StringComparison.Ordinal)
            && definition.Contains("\"Name\"", StringComparison.Ordinal)
            && definition.Contains("gin_trgm_ops", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Every_sort_field_of_the_readers_has_its_index_with_id_tie_breaker()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = factory.Services.CreateAsyncScope();
        var model = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Model;
        var maps = ReaderSortMaps().ToArray();

        // Cada SortMap es un campo estático, que este test encuentra: ninguno se arma dentro de un método.
        Assert.True(maps.Length >= 10, "Los lectores declaran al menos diez SortMap.");
        Assert.Empty(Directory.EnumerateFiles(InfrastructureDirectory(), "*.cs", SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains("new SortMap<", StringComparison.Ordinal))
            .Select(path => Path.GetFileName(path)));

        var fields = maps.SelectMany(map => map.Fields.Select(field => (Map: map, Field: field.Key, Member: field.Value))).ToArray();
        var projected = ExpectedProjected(InstalledModules.IsInstalled).ToArray();
        Assert.Equal(projected.Select(field => $"{field.Map}.{field.Field}").Order(StringComparer.Ordinal),
            fields.Where(field => model.FindEntityType(field.Map.RowType) is null)
                .Select(field => $"{field.Map.Name}.{field.Field}").Order(StringComparer.Ordinal));

        var columns = fields.Where(field => model.FindEntityType(field.Map.RowType) is not null)
            .Select(field => Column(model, field.Map, field.Member))
            .Concat(projected.Select(field => field.Column).OfType<SortedColumn>())
            .Distinct().ToArray();
        var indexes = await BtreeIndexesAsync(cancellationToken);
        Assert.Empty(columns.Where(column => !indexes.Any(index => Supports(index, column)))
            .Select(column => $"{column.Schema}.{column.Table}.{column.Column}"));
    }

    // Sin un módulo no están sus lectores: la lista no espera sus proyecciones y sigue esperando las del núcleo y las de los otros.
    [Fact]
    public void Without_a_module_its_projections_are_not_expected_and_the_rest_are()
    {
        foreach (var (module, fields) in ModuleProjected)
        {
            var expected = ExpectedProjected(installed => installed != module).ToArray();
            Assert.Empty(expected.Intersect(fields));
            Assert.Equal(Projected.Concat(ModuleProjected.Where(other => other.Key != module).SelectMany(other => other.Value)), expected);
        }
    }

    // El orden de cada campo de una tabla llega a PostgreSQL en los dos sentidos: el «es nulo» de lo vacío y el CASE del
    // circuito de un estado guardado como texto (decisión 264) se traducen y corren.
    [Fact]
    public async Task Every_sort_field_of_a_table_reader_runs_in_both_directions()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var run = typeof(SortIndexTests).GetMethod(nameof(RunEverySortAsync), BindingFlags.Static | BindingFlags.NonPublic)!;
        var maps = (from type in typeof(ApplicationDbContext).Assembly.GetTypes()
                    where !type.ContainsGenericParameters
                    from field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    where field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(SortMap<>)
                    let rowType = field.FieldType.GetGenericArguments()[0]
                    where context.Model.FindEntityType(rowType) is not null
                    select (RowType: rowType, Map: field.GetValue(null)!)).ToArray();

        Assert.NotEmpty(maps);
        foreach (var (rowType, map) in maps)
        {
            await (Task)run.MakeGenericMethod(rowType).Invoke(null, [context, map, cancellationToken])!;
        }
    }

    private static async Task RunEverySortAsync<T>(ApplicationDbContext context, SortMap<T> map, CancellationToken cancellationToken)
        where T : class
    {
        foreach (var field in map.Keys)
        {
            foreach (var descending in new[] { false, true })
            {
                await context.Set<T>().AsNoTracking()
                    .ApplySort(new SortDescriptor(field, descending), map, new SortDescriptor(map.Keys.First(), false),
                        row => EF.Property<Guid>(row, "Id"))
                    .Take(1).ToListAsync(cancellationToken);
            }
        }
    }

    // Privada: (TenantId, campo, Id), o (TenantId, alcance, campo, Id) si el lector ordena dentro de un alcance (las respuestas
    // de un formulario); un índice único en ese alcance ya no necesita el Id. Global: termina en (campo, Id).
    private static bool Supports(BtreeIndex index, SortedColumn column)
    {
        if (index.Schema != column.Schema || index.Table != column.Table) return false;
        if (column.Schema != Schemas.Tenant)
            return index.Columns.Length >= 2 && index.Columns[^2] == column.Column && index.Columns[^1] == "Id";
        if (column.Scope is not { } scope) return index.Columns.SequenceEqual(["TenantId", column.Column, "Id"]);
        return index.Columns.SequenceEqual(["TenantId", scope, column.Column, "Id"])
            || (index.Unique && index.Columns.SequenceEqual(["TenantId", scope, column.Column]));
    }

    private static SortedColumn Column(IModel model, SortMapField map, LambdaExpression member)
    {
        var entity = model.FindEntityType(map.RowType)!;
        var property = entity.FindProperty(MemberName(member))
            ?? throw new InvalidOperationException($"{map.Name}: {MemberName(member)} is not a mapped column.");
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        return new SortedColumn(entity.GetSchema()!, entity.GetTableName()!, property.GetColumnName(table)!);
    }

    private static string MemberName(LambdaExpression expression)
    {
        var body = expression.Body is UnaryExpression unary ? unary.Operand : expression.Body;
        return Assert.IsAssignableFrom<MemberExpression>(body).Member.Name;
    }

    // Las proyecciones del núcleo y las de los módulos instalados.
    private static IEnumerable<ProjectedSortField> ExpectedProjected(Func<string, bool> installed) =>
        Projected.Concat(ModuleProjected.Where(module => installed(module.Key)).SelectMany(module => module.Value));

    // Los campos estáticos SortMap<T> de Infrastructure, con su lector y el tipo que ordenan.
    private static IEnumerable<SortMapField> ReaderSortMaps() =>
        from type in typeof(ApplicationDbContext).Assembly.GetTypes()
        where !type.ContainsGenericParameters
        from field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
        where field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(SortMap<>)
        let map = (IDictionary)field.GetValue(null)!
        select new SortMapField($"{type.Name}.{field.Name}", field.FieldType.GetGenericArguments()[0],
            map.Keys.Cast<string>().ToDictionary(key => key, key => (LambdaExpression)map[key]!, StringComparer.Ordinal));

    private async Task<List<BtreeIndex>> BtreeIndexesAsync(CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT schemaname, tablename, indexdef FROM pg_indexes
            WHERE schemaname IN ('tenant', 'platform', 'identity', 'public_site', 'engagement')
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var indexes = new List<BtreeIndex>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var definition = reader.GetString(2);
            if (BtreeColumns.Match(definition) is not { Success: true } match) continue;
            indexes.Add(new BtreeIndex(reader.GetString(0), reader.GetString(1), [.. match.Groups["columns"].Value
                .Split(',', StringSplitOptions.TrimEntries).Select(column => column.Trim('"'))],
                definition.StartsWith("CREATE UNIQUE INDEX", StringComparison.Ordinal)));
        }
        return indexes;
    }

    private static string InfrastructureDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArquitecturaBaseMultitenant.slnx")))
            directory = directory.Parent;
        return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("ArquitecturaBaseMultitenant.slnx was not found."),
            "src", "ArquitecturaBaseMultitenant.Infrastructure");
    }

    private sealed record SortMapField(string Name, Type RowType, IReadOnlyDictionary<string, LambdaExpression> Fields);

    // Scope: la columna que acota el orden después de TenantId (DefinitionId en las respuestas), o null.
    private sealed record SortedColumn(string Schema, string Table, string Column, string? Scope = null);

    private sealed record ProjectedSortField(string Map, string Field, SortedColumn? Column);

    private sealed record BtreeIndex(string Schema, string Table, string[] Columns, bool Unique);
}
