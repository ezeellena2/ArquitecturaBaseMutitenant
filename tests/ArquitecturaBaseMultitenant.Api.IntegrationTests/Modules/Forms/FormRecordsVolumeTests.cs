using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Volumen (E15, B12): un formulario con 10.000 respuestas de todos los tipos (texto corto y largo, una opción de un catálogo con un
/// dato sellado, número, sí o no, «elegir varias» y fecha) y otro de la misma organización con 2.000. Cada lectura de la etapa se
/// pide por HTTP: la lista y <c>overview</c>, la planilla (con la búsqueda, cada condición, los filtros de la barra y el orden, también
/// por un dato sellado), los conteos y las opciones de «Filtros», el detalle y la navegación, los ids del Excel y el tablero. Un
/// interceptor junta el SQL que EF manda de verdad en cada pedido, con sus parámetros, y su plan (EXPLAIN ANALYZE con el recorrido
/// secuencial apagado y la organización en el alcance, como <see cref="FormCatalogVolumeTests"/>) entra a cada tabla de Formularios
/// por un índice: nunca la recorre entera, y a las respuestas entra por el formulario, la pregunta, la respuesta o el texto buscado,
/// nunca por toda la organización, así no lee las del otro formulario. Sin consultas por fila: una página de 100 manda las mismas
/// que una de 10, y el Excel lee por tandas.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormRecordsVolumeTests(ApiFactory factory)
{
    private const int Records = FormLimits.MaxExportRecords;
    private const int OtherRecords = 2_000;
    private const int CatalogOptions = 2_000;
    private const int Batch = 1_000;
    private static readonly DateTime StartUtc = new(2026, 8, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly string[] FaultLabels = ["Frío", "Ruido", "Humo", "Pérdida", "Óxido", "Vibración", "Olor"];

    // Las tablas que leen las rutas de las respuestas, con el nombre como lo escribe EF.
    private static readonly string[] Watched = ["FormRecords", "FormRecordValues", "FormRecordCatalogFields", "FormDefinitions",
        "FormDefinitionStates", "FormVersions", "FormPublications", "FormCatalogs", "FormCatalogItems", "FormDashboardSettings"];

    // Las que crecen con las respuestas: ninguna lectura las recorre por toda la organización.
    private static readonly string[] Responses = ["FormRecords", "FormRecordValues"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_read_of_ten_thousand_records_enters_each_table_by_an_index_that_narrows_it()
    {
        var capture = new RequestCommandCapture();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Respuestas " + Guid.NewGuid().ToString("N")[..8], Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Clientes",
            [.. Enumerable.Range(1, CatalogOptions).Select(index => ($"C{index:D4}", $"Cliente {index:D4}"))]);
        var world = await SeedAsync(tenantId, owner.UserId, catalog.Id);
        await AnalyzeAsync();
        var records = $"{FormsTestData.Forms}/{world.FormId}/records";
        var step = 0;

        async Task MeasureAsync(string name, Func<Task> requests)
        {
            capture.Clear();
            await requests();
            await AssertIndexedAsync(tenantId, capture.Reads(), $"{++step:D2} {name}");
        }

        await MeasureAsync("la lista", async () =>
        {
            var list = await GetAsync(client, $"{FormsTestData.Forms}?sort=-lastRecordAtUtc");
            var form = list.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == world.FormId);
            Assert.Equal(Records, form.GetProperty("recordCount").GetInt32());
            Assert.Equal(1, (await GetAsync(client, $"{FormsTestData.Forms}?search=visitas")).GetProperty("totalCount").GetInt32());
        });

        await MeasureAsync("overview", async () =>
        {
            var overview = await GetAsync(client, $"{FormsTestData.Forms}/overview?search=visitas&sort=-recordCount");
            Assert.Equal(Records, Assert.Single(overview.GetProperty("items").EnumerateArray()).GetProperty("recordCount").GetInt32());
        });

        await MeasureAsync("la planilla", async () =>
        {
            var first = await PostAsync(client, $"{records}/search", new { });
            Assert.Equal(Records, first.GetProperty("totalCount").GetInt32());
            Assert.Equal("VIS-010000", first.GetProperty("items")[0].GetProperty("displayNumber").GetString());
            var middle = await PostAsync(client, $"{records}/search", new { page = 50, pageSize = 100 });
            Assert.Equal("VIS-005100", middle.GetProperty("items")[0].GetProperty("displayNumber").GetString());
            await PostAsync(client, $"{records}/search", new { sort = "number" });
            await PostAsync(client, $"{records}/search", new { sort = "-field", sortFieldId = world.Liters });
        });

        // Sin consultas por fila: una página de 100 no manda más consultas que una de 10. Las diez primeras ya tienen un empleado, un
        // cliente y una empresa, así que las dos piden los mismos nombres, una vez por página.
        capture.Clear();
        await PostAsync(client, $"{records}/search", new { pageSize = 10 });
        var tenRows = capture.Count;
        capture.Clear();
        await PostAsync(client, $"{records}/search", new { pageSize = 100 });
        Assert.InRange(capture.Count, 1, tenRows);

        await MeasureAsync("la planilla por un dato sellado", async () =>
        {
            foreach (var sort in new[] { "catalogField", "-catalogField" })
            {
                var page = await PostAsync(client, $"{records}/search",
                    new { sort, sortFieldId = world.Customer, sortCatalogFieldId = world.Quota });
                Assert.Equal(Records, page.GetProperty("totalCount").GetInt32());
            }
        });

        await MeasureAsync("la búsqueda", async () =>
        {
            var found = await PostAsync(client, $"{records}/search", new { filters = new { search = "ruido" } });
            Assert.Equal(Records / 10, found.GetProperty("totalCount").GetInt32());
        });

        foreach (var (name, condition) in world.Conditions())
        {
            await MeasureAsync($"la condición {name}", async () =>
            {
                var found = await PostAsync(client, $"{records}/search", new { filters = new { conditions = new[] { condition } } });
                Assert.InRange(found.GetProperty("totalCount").GetInt32(), 1, Records - 1);
            });
        }

        await MeasureAsync("los filtros de la barra", async () =>
        {
            var filters = new
            {
                companies = new[] { world.Companies[0].ToString("D"), "none" },
                respondents = new object[] { new { kind = "Member", id = owner.UserId }, new { kind = "Contact", id = world.Contacts[0] } },
                versions = new[] { 1 },
                received = new { fromUtc = StartUtc.AddDays(10), toUtc = StartUtc.AddDays(80) },
            };
            Assert.InRange((await PostAsync(client, $"{records}/search", new { filters })).GetProperty("totalCount").GetInt32(), 1, Records - 1);
        });

        await MeasureAsync("el reporte por opción y semana", () => capture.RunDirectAsync(async () =>
        {
            await using var scope = host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            var report = await services.GetRequiredService<IReportExecutor>().RunAsync(new ReportQuery("form_submissions", 1,
                [new("form", ReportFilterOperator.Eq, Value: $"{world.FormId:D}")],
                [new(Field(world.Faults)), new("received", ReportDateBucket.Week)], [new("count")], []), new ReportRun(50), Ct);
            Assert.True(report.IsSuccess, report.IsFailure ? report.Error.Code : null);
            Assert.NotEmpty(report.Value.Rows);
        }));

        await MeasureAsync("los conteos", async () =>
        {
            var facets = await PostAsync(client, $"{records}/facets", new
            {
                filters = new { conditions = new[] { new { fieldId = world.Urgent, @operator = "in", values = new[] { "true" } } } },
                dimensions = new[]
                {
                    "company", "respondent", "version", "received", Field(world.Customer), Field(world.Faults), Field(world.Urgent),
                    Field(world.Liters),
                },
            });
            Assert.InRange(facets.GetProperty("total").GetInt32(), 1, Records - 1);
        });

        await MeasureAsync("las opciones de «Filtros»", async () =>
        {
            var customers = await PostAsync(client, $"{records}/facet-options", new { dimension = Field(world.Customer), page = 3, pageSize = 20 });
            Assert.Equal(CatalogOptions, customers.GetProperty("totalCount").GetInt32());
            var searched = await PostAsync(client, $"{records}/facet-options",
                new { dimension = Field(world.Customer), search = "cliente 0042", pageSize = 20 });
            Assert.Equal("Cliente 0042", Assert.Single(searched.GetProperty("items").EnumerateArray()).GetProperty("label").GetString());
            await PostAsync(client, $"{records}/facet-options", new { dimension = "company", pageSize = 20 });
            await PostAsync(client, $"{records}/facet-options", new { dimension = "respondent", pageSize = 20 });
            // Buscar por nombre lee las empresas y las personas que aparecen en las respuestas, por el índice del formulario.
            await PostAsync(client, $"{records}/facet-options", new { dimension = "company", search = "a", pageSize = 20 });
            await PostAsync(client, $"{records}/facet-options", new { dimension = "respondent", search = "a", pageSize = 20 });
        });

        // La del medio: la 5.001 de la más vieja a la más nueva, que menciona un ruido.
        var target = world.RecordIds[Records / 2];
        await MeasureAsync("el detalle", async () =>
            Assert.Equal("VIS-005001", (await GetAsync(client, $"{records}/{target}")).GetProperty("displayNumber").GetString()));

        await MeasureAsync("la navegación", async () =>
        {
            var plain = await PostAsync(client, $"{records}/{target}/navigation", new { });
            Assert.Equal((Records / 2, Records), (plain.GetProperty("position").GetInt32(), plain.GetProperty("total").GetInt32()));
            Assert.Equal(world.RecordIds[(Records / 2) + 1], plain.GetProperty("previousId").GetGuid());
            var found = await PostAsync(client, $"{records}/{target}/navigation",
                new { sort = "-field", sortFieldId = world.Liters, filters = new { search = "ruido" } });
            Assert.Equal(Records / 10, found.GetProperty("total").GetInt32());
        });

        await MeasureAsync("la navegación por un dato sellado", async () =>
        {
            var sealedSort = await PostAsync(client, $"{records}/{target}/navigation",
                new { sort = "-catalogField", sortFieldId = world.Customer, sortCatalogFieldId = world.Quota });
            Assert.Equal(Records, sealedSort.GetProperty("total").GetInt32());
        });

        await MeasureAsync("los ids del Excel", async () =>
        {
            foreach (var body in new object[] { new { }, new { sort = "catalogField", sortFieldId = world.Customer, sortCatalogFieldId = world.Quota } })
            {
                using var exported = await client.PostAsJsonAsync($"{records}/export", body, Ct);
                Assert.True(exported.StatusCode == HttpStatusCode.OK, await exported.Content.ReadAsStringAsync(Ct));
                Assert.True((await exported.Content.ReadAsByteArrayAsync(Ct)).Length > 0);
            }
        });

        // Los dos Excel de 10.000 filas leen por tandas: menos de una consulta cada diez filas.
        Assert.InRange(capture.Count, 1, 2 * Records / 10);

        await MeasureAsync("el tablero", async () =>
        {
            var day = await PostAsync(client, $"{records}/dashboard", new { period = "Day" });
            Assert.Equal(Records, day.GetProperty("total").GetInt32());
            var month = await PostAsync(client, $"{records}/dashboard", new
            {
                period = "Month",
                filters = new { received = new { fromUtc = StartUtc.AddDays(10), toUtc = StartUtc.AddDays(80) }, search = "ruido" },
            });
            Assert.InRange(month.GetProperty("total").GetInt32(), 1, Records / 10);
        });
    }

    private static string Field(Guid fieldId) => $"field:{fieldId:D}";

    /// <summary>
    /// El formulario de las 10.000 (con un dato sellado, el cupo del cliente, que falta en una de cada once) y otro de la misma
    /// organización con 2.000, que ninguna lectura del primero debe recorrer. Las respuestas, un cuarto de hora entre cada una.
    /// </summary>
    private async Task<World> SeedAsync(Guid tenantId, Guid ownerId, Guid catalogId)
    {
        var customers = await CatalogItemsAsync(tenantId, catalogId);
        var (formId, versionId, questions) = await PublishAsync(tenantId, ownerId, "Visitas", "VIS", Records,
        [
            Input(FormQuestionType.ShortText, "Nombre", maxLength: 80),
            Input(FormQuestionType.Choice, "Cliente", catalogId: catalogId),
            Input(FormQuestionType.LongText, "Notas", maxLength: 500),
            Input(FormQuestionType.Number, "Litros", decimals: 2),
            Input(FormQuestionType.YesNo, "Urgente"),
            Input(FormQuestionType.MultiChoice, "Fallas", minSelections: 0, maxSelections: FaultLabels.Length,
                options: [.. FaultLabels.Select(label => new FormDraftChoiceInput(null, label))]),
            Input(FormQuestionType.Date, "Fecha"),
        ]);
        Guid[] members = [ownerId, .. Enumerable.Range(0, 7).Select(_ => Guid.NewGuid())];
        Guid[] contacts = [.. Enumerable.Range(0, 4).Select(_ => Guid.NewGuid())];
        Guid[] companies = [.. Enumerable.Range(0, 5).Select(_ => Guid.NewGuid())];
        var world = new World(formId, [], questions, Guid.NewGuid(), [.. questions[5].Options.Select(option => option.ChoiceId)],
            [.. customers.Select(customer => customer.Id)], companies, contacts);

        var recordIds = await AddRecordsAsync(tenantId, Records, index =>
        {
            var submittedAtUtc = StartUtc.AddMinutes(15 * index);
            var sourceKey = $"whatsapp:{Guid.CreateVersion7():D}";
            return index % 6 == 5
                ? FormRecord.CreateContact(formId, versionId, index + 1, sourceKey, "whatsapp", contacts[index % contacts.Length],
                    submittedAtUtc, submittedAtUtc)
                : FormRecord.CreateMember(formId, versionId, index + 1, sourceKey, "whatsapp", members[index % members.Length],
                    index % 4 == 0 ? [] : [companies[index % companies.Length]], submittedAtUtc, submittedAtUtc);
        }, (index, recordId) => world.ValuesOf(index, recordId, customers[index % customers.Count], catalogId));

        var (otherId, otherVersionId, other) = await PublishAsync(tenantId, ownerId, "Inspecciones", "INS", OtherRecords,
        [
            Input(FormQuestionType.ShortText, "Nombre", maxLength: 80),
            Input(FormQuestionType.LongText, "Notas", maxLength: 500),
            Input(FormQuestionType.Number, "Litros", decimals: 2),
        ]);
        await AddRecordsAsync(tenantId, OtherRecords, index =>
        {
            var submittedAtUtc = StartUtc.AddMinutes(15 * index);
            return FormRecord.CreateMember(otherId, otherVersionId, index + 1, $"whatsapp:{Guid.CreateVersion7():D}", "whatsapp", ownerId,
                [], submittedAtUtc, submittedAtUtc);
        }, (index, recordId) =>
        [
            FormRecordValue.ForText(recordId, other[0].FieldId, FormQuestionType.ShortText, $"Persona {index % 300:D3}"),
            FormRecordValue.ForText(recordId, other[1].FieldId, FormQuestionType.LongText,
                index % 4 == 0 ? $"Inspección {index}: hay ruido" : $"Inspección {index} sin novedad"),
            FormRecordValue.ForNumber(recordId, other[2].FieldId, index % 50),
        ]);

        await SaveAsync(tenantId, db => db.Add(FormRecordCatalogField.Create(formId, world.Customer, world.Quota, "cupo", "Cupo",
            FormCatalogFieldType.DecimalNumber, 0)));
        return world with { RecordIds = recordIds };
    }

    /// <summary>Las opciones del catálogo, en su orden, como las sella la captura: su id, su código y su texto.</summary>
    private async Task<IReadOnlyList<(Guid Id, string Code, string Text)>> CatalogItemsAsync(Guid tenantId, Guid catalogId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var items = await services.GetRequiredService<ApplicationDbContext>().Set<FormCatalogItem>().AsNoTracking()
            .Where(item => item.CatalogId == catalogId).OrderBy(item => item.Position)
            .Select(item => new { item.Id, item.Code, item.Text })
            .ToListAsync(Ct);
        return [.. items.Select(item => (item.Id, item.Code, item.Text))];
    }

    /// <summary>Un formulario publicado (v1) con sus preguntas y los números ya emitidos para <paramref name="records"/> respuestas.</summary>
    private async Task<(Guid FormId, Guid VersionId, IReadOnlyList<FormDraftQuestion> Questions)> PublishAsync(Guid tenantId,
        Guid ownerId, string name, string prefix, int records, IReadOnlyList<FormDraftQuestionInput> questions)
    {
        (Guid FormId, Guid VersionId, IReadOnlyList<FormDraftQuestion> Questions) published = default;
        await SaveAsync(tenantId, db =>
        {
            var definition = FormDefinition.Create(name, prefix, FormAudience.Both, "Enviar", questions, []).Value;
            var state = FormDefinitionState.Create(definition.Id);
            state.LockPrefix(StartUtc);
            var nowUtc = StartUtc.AddHours(-1);
            var version = FormVersion.Seal(definition, 1, ownerId, nowUtc).Value;
            var publication = FormPublication.Create(definition.Id, version.Id, ownerId, nowUtc);
            Assert.True(publication.BeginPreparing().IsSuccess);
            Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
            for (var number = 0; number < records; number++) state.IssueNextNumber();
            db.AddRange(definition, state, version, publication);
            published = (definition.Id, version.Id, FormDraft.QuestionsFromJson(version.QuestionsJson));
        });
        return published;
    }

    /// <summary>Las respuestas, de a tandas de mil en su propia transacción, como las deja la captura: sus ids en su orden.</summary>
    private async Task<Guid[]> AddRecordsAsync(Guid tenantId, int count, Func<int, FormRecord> record,
        Func<int, Guid, IEnumerable<FormRecordValue>> values)
    {
        var ids = new Guid[count];
        for (var start = 0; start < count; start += Batch)
        {
            var (from, to) = (start, Math.Min(count, start + Batch));
            await SaveAsync(tenantId, db =>
            {
                for (var index = from; index < to; index++)
                {
                    var created = record(index);
                    db.Add(created);
                    db.AddRange(values(index, created.Id));
                    ids[index] = created.Id;
                }
            });
        }

        return ids;
    }

    private async Task SaveAsync(Guid tenantId, Action<ApplicationDbContext> add)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            add(db);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    private static FormDraftQuestionInput Input(FormQuestionType type, string label, int? maxLength = null, int? decimals = null,
        int? minSelections = null, int? maxSelections = null, Guid? catalogId = null, IReadOnlyList<FormDraftChoiceInput>? options = null) =>
        new(null, type, label, Help: null, Required: false, maxLength, decimals, minSelections, maxSelections, catalogId,
            Presentation: null, options ?? []);

    /// <summary>Las estadísticas de las tablas, como las deja el autovacuum después de una carga grande.</summary>
    private async Task AnalyzeAsync()
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        foreach (var table in Watched)
        {
            await using var analyze = new NpgsqlCommand($"""ANALYZE tenant."{table}" """, connection);
            await analyze.ExecuteNonQueryAsync(Ct);
        }
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        return await OkAsync(response, path);
    }

    private static async Task<JsonElement> PostAsync(HttpClient client, string path, object body)
    {
        using var response = await client.PostAsJsonAsync(path, body, Ct);
        return await OkAsync(response, path);
    }

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, string step)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{step}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    /// <summary>
    /// Cada lectura de las tablas de Formularios, con el recorrido secuencial apagado y la organización en el alcance: ningún
    /// <c>Seq Scan</c> sobre ellas, y cada índice de las respuestas (<c>FormRecords</c> y <c>FormRecordValues</c>) se recorre con una
    /// condición que acota más que la organización: el formulario, la pregunta, la respuesta o el texto buscado.
    /// </summary>
    private async Task AssertIndexedAsync(Guid tenantId, IReadOnlyList<CapturedCommand> reads, string step)
    {
        Assert.NotEmpty(reads);
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using (var setup = new NpgsqlCommand("SET enable_seqscan = off; SELECT set_config('app.tenant_id', @tenant, false)", connection))
        {
            setup.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await setup.ExecuteNonQueryAsync(Ct);
        }

        foreach (var read in reads.DistinctBy(read => read.Sql))
        {
            using var document = JsonDocument.Parse(await ExplainAsync(connection, read));
            List<string> wrong = [.. Nodes(document.RootElement[0].GetProperty("Plan")).Select(Unbounded).OfType<string>()];
            Assert.True(wrong.Count == 0, $"{step}: {string.Join("; ", wrong)}\n{read.Sql}");
        }
    }

    // Lo que un nodo del plan recorre de más, o null: una tabla de Formularios entera, o un índice de las respuestas sin una condición
    // que acote más que la organización.
    private static string? Unbounded(JsonElement node)
    {
        var type = node.GetProperty("Node Type").GetString();
        if (type == "Seq Scan" && node.TryGetProperty("Relation Name", out var relation) && Watched.Contains(relation.GetString()!))
            return $"recorre entera {relation.GetString()}";
        if (node.TryGetProperty("Index Name", out var index) && Responses.Contains(index.GetString()!.Split('_')[1])
            && !(node.TryGetProperty("Index Cond", out var condition) && Narrows(condition.GetString()!)))
            return $"recorre {index.GetString()} por toda la organización";
        return null;
    }

    // Una condición de índice acota si nombra alguna columna además de TenantId.
    private static bool Narrows(string condition) =>
        Regex.Matches(condition, @"""(\w+)""").Any(match => match.Groups[1].Value != "TenantId");

    private static async Task<string> ExplainAsync(NpgsqlConnection connection, CapturedCommand read)
    {
        await using var explain = new NpgsqlCommand("EXPLAIN (ANALYZE, FORMAT JSON) " + read.Sql, connection);
        foreach (var parameter in read.Parameters) explain.Parameters.Add(parameter.Clone());
        return (string)(await explain.ExecuteScalarAsync(Ct))!;
    }

    private static IEnumerable<JsonElement> Nodes(JsonElement node) =>
        node.TryGetProperty("Plans", out var children)
            ? [node, .. children.EnumerateArray().SelectMany(Nodes)]
            : [node];

    /// <summary>
    /// El formulario de las 10.000 con sus preguntas y lo que comparten sus respuestas: las fallas, los clientes del catálogo, las
    /// empresas y los contactos.
    /// </summary>
    private sealed record World(Guid FormId, Guid[] RecordIds, IReadOnlyList<FormDraftQuestion> Questions, Guid Quota, Guid[] FaultIds,
        Guid[] CustomerIds, Guid[] Companies, Guid[] Contacts)
    {
        public Guid Name => Questions[0].FieldId;
        public Guid Customer => Questions[1].FieldId;
        public Guid Notes => Questions[2].FieldId;
        public Guid Liters => Questions[3].FieldId;
        public Guid Urgent => Questions[4].FieldId;
        public Guid Faults => Questions[5].FieldId;
        public Guid Visited => Questions[6].FieldId;

        /// <summary>
        /// Los valores de la respuesta <paramref name="index"/>: un nombre entre 300, uno de los clientes con su cupo sellado (salvo una
        /// de cada once), una nota que menciona un ruido en una de cada diez, litros salvo en una de cada siete, «Urgente» salvo en una
        /// de cada cinco, una o dos fallas y una fecha.
        /// </summary>
        public IEnumerable<FormRecordValue> ValuesOf(int index, Guid recordId, (Guid Id, string Code, string Text) customer, Guid catalogId)
        {
            yield return FormRecordValue.ForText(recordId, Name, FormQuestionType.ShortText, $"Persona {index % 300:D3}");
            yield return FormRecordValue.ForChoice(recordId, Customer, FormQuestionType.Choice, 0, customer.Id, customer.Text, catalogId,
                choiceCode: customer.Code, choiceFieldsJson: index % 11 == 0 ? null : FormSealedChoiceField.ToJson(
                [
                    new(Quota, "cupo", "Cupo", FormCatalogFieldType.DecimalNumber,
                        JsonSerializer.SerializeToElement(((index * 37) % 5_000).ToString(CultureInfo.InvariantCulture))),
                ]));
            yield return FormRecordValue.ForText(recordId, Notes, FormQuestionType.LongText,
                index % 10 == 0 ? $"Visita {index}: el equipo hace ruido" : $"Visita {index} sin novedad");
            if (index % 7 != 0) yield return FormRecordValue.ForNumber(recordId, Liters, (index % 400) * 0.25m);
            if (index % 5 != 0) yield return FormRecordValue.ForYesNo(recordId, Urgent, index % 3 == 0);
            yield return FormRecordValue.ForChoice(recordId, Faults, FormQuestionType.MultiChoice, 0, FaultIds[index % FaultIds.Length],
                FaultLabels[index % FaultIds.Length]);
            if (index % 2 == 0)
            {
                var second = (index + 3) % FaultIds.Length;
                yield return FormRecordValue.ForChoice(recordId, Faults, FormQuestionType.MultiChoice, 1, FaultIds[second], FaultLabels[second]);
            }

            yield return FormRecordValue.ForDate(recordId, Visited, DateOnly.FromDateTime(StartUtc).AddDays(index % 120));
        }

        /// <summary>Una condición por operador y tipo, cada una con su nombre.</summary>
        public IEnumerable<(string Name, object Condition)> Conditions() =>
        [
            ("«contiene» en un texto corto", new { fieldId = Name, @operator = "contains", values = new[] { "persona 01" } }),
            ("«igual» en un texto corto", new { fieldId = Name, @operator = "equals", values = new[] { "PERSONA 042" } }),
            ("«contiene» en un texto largo", new { fieldId = Notes, @operator = "contains", values = new[] { "ruido" } }),
            ("«desde» en un número", new { fieldId = Liters, @operator = "gte", values = new[] { "50" } }),
            ("«igual» en una fecha", new { fieldId = Visited, @operator = "equals", values = new[] { "2026-09-01" } }),
            ("«en» un sí o no", new { fieldId = Urgent, @operator = "in", values = new[] { "true" } }),
            ("«en» una opción de un catálogo", new { fieldId = Customer, @operator = "in", values = new[] { CustomerIds[41].ToString() } }),
            ("«alguna de» en elegir varias", new { fieldId = Faults, @operator = "anyOf", values = new[] { FaultIds[1].ToString() } }),
            ("«contestada»", new { fieldId = Liters, @operator = "answered", values = (string[]?)null }),
            ("«sin contestar»", new { fieldId = Urgent, @operator = "unanswered", values = (string[]?)null }),
        ];
    }

    private sealed record CapturedCommand(string Sql, NpgsqlParameter[] Parameters);

    /// <summary>
    /// Guarda cada consulta que manda un pedido HTTP, con sus parámetros: la cuenta de todas, para ver que no hay una por fila, y las
    /// lecturas de las tablas de Formularios, para su plan. Un trabajo de fondo no corre dentro de un pedido y queda afuera.
    /// </summary>
    private sealed class RequestCommandCapture : DbCommandInterceptor
    {
        private static readonly HttpContextAccessor Http = new();
        private readonly List<CapturedCommand> _commands = [];
        private readonly AsyncLocal<bool> _direct = new();

        internal async Task RunDirectAsync(Func<Task> work)
        {
            _direct.Value = true;
            try { await work(); }
            finally { _direct.Value = false; }
        }

        internal int Count
        {
            get
            {
                lock (_commands) return _commands.Count;
            }
        }

        internal void Clear()
        {
            lock (_commands) _commands.Clear();
        }

        // Las de una sola sentencia que leen alguna tabla de Formularios.
        internal IReadOnlyList<CapturedCommand> Reads()
        {
            lock (_commands)
                return [.. _commands.Where(command => command.Sql.TrimStart().StartsWith("SELECT", StringComparison.Ordinal)
                    && !command.Sql.TrimEnd().TrimEnd(';').Contains(';', StringComparison.Ordinal)
                    && Watched.Any(table => command.Sql.Contains($"\"{table}\"", StringComparison.Ordinal)))];
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<object> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return ValueTask.FromResult(result);
        }

        private void Capture(DbCommand command)
        {
            if (Http.HttpContext is null && !_direct.Value) return;
            lock (_commands)
                _commands.Add(new(command.CommandText, [.. command.Parameters.Cast<NpgsqlParameter>().Select(parameter => parameter.Clone())]));
        }
    }
}
