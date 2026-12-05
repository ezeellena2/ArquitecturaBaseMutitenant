using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E15 · B4 (decisión 264, precisiones 2, 5 y 8): las columnas y la planilla de respuestas por HTTP, con la función única de filtros y
/// orden en PostgreSQL. Un formulario con tres versiones (la 2 falló al publicarse) y cinco respuestas: cada condición trae en SQL las
/// mismas respuestas que <see cref="FormRecordCondition.Matches"/> en memoria; el orden por una opción y por un dato sellado numérico
/// deja lo vacío al final en los dos sentidos; la búsqueda mira solo los textos largos. Los conteos de «Filtros» (B6) están en
/// <c>FormRecordsTests.Facets.cs</c>, y el detalle, su origen y la navegación (B7), en <c>FormRecordsTests.Detail.cs</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class FormRecordsTests(ApiFactory factory)
{
    private static readonly DateTime StartUtc = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Columns_leave_out_a_failed_version_and_the_sheet_pages_newest_first()
    {
        var world = await SeedAsync("Planilla", filler: 7);

        using var columns = await world.Client.GetAsync($"{FormsTestData.Forms}/{world.FormId}/records/columns", Ct);
        Assert.Equal(HttpStatusCode.OK, columns.StatusCode);
        using var schema = JsonDocument.Parse(await columns.Content.ReadAsStringAsync(Ct));
        Assert.Equal([3, 1], schema.RootElement.GetProperty("versions").EnumerateArray().Select(number => number.GetInt32()).ToArray());
        var fieldIds = schema.RootElement.GetProperty("columns").EnumerateArray()
            .Select(column => column.GetProperty("fieldId").GetGuid()).ToHashSet();
        Assert.Contains(world.Liters, fieldIds);
        Assert.DoesNotContain(world.Ghost, fieldIds);

        // Doce respuestas, de a diez y las más nuevas primero: la segunda página son R2 y R1, de la versión 1.
        var (status, first) = await SearchAsync(world, new { });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(12, first.GetProperty("totalCount").GetInt32());
        Assert.Equal([12, 11, 10, 9, 8, 7, 6, 5, 4, 3], world.Numbers(first));
        var third = first.GetProperty("items")[9];
        Assert.Equal(3, third.GetProperty("versionNumber").GetInt32());
        Assert.Equal("0", third.GetProperty("values").GetProperty(world.Liters.ToString()).GetProperty("number").GetString());
        var (_, page) = await SearchAsync(world, new { page = 2 });
        Assert.Equal([2, 1], world.Numbers(page));
        // R2 es de la versión 1: la pregunta de litros no existía y no viene.
        var second = page.GetProperty("items")[0];
        Assert.Equal(1, second.GetProperty("versionNumber").GetInt32());
        Assert.False(second.GetProperty("values").TryGetProperty(world.Liters.ToString(), out _));
    }

    [Fact]
    public async Task Each_condition_brings_in_sql_the_same_records_as_in_memory()
    {
        var world = await SeedAsync("Condiciones");
        FormRecordConditionInput[] inputs =
        [
            new(world.Liters, "answered", null),
            new(world.Liters, "unanswered", null),
            new(world.Liters, "notAsked", null),
            new(world.Liters, "gte", ["0"]),
            new(world.Liters, "lte", ["10"]),
            new(world.Liters, "equals", ["12.5"]),
            new(world.Urgent, "answered", null),
            new(world.Urgent, "unanswered", null),
            new(world.Urgent, "in", ["false"]),
            new(world.State, "in", [world.Closed.ToString()]),
            new(world.State, "in", [world.Open.ToString(), world.Closed.ToString()]),
            new(world.State, "unanswered", null),
            new(world.Faults, "anyOf", [world.Noise.ToString()]),
            new(world.Faults, "notAsked", null),
            new(world.Name, "equals", ["  ÁNA "]),
            new(world.Name, "contains", ["AR"]),
            new(world.Notes, "contains", ["ruído"]),
        ];

        foreach (var input in inputs)
        {
            var (status, page) = await SearchAsync(world, new
            {
                filters = new { conditions = new[] { new { fieldId = input.FieldId, @operator = input.Operator, values = input.Values } } },
                pageSize = 50,
            });
            Assert.True(status == HttpStatusCode.OK, $"{input.Operator}: {page}");
            Assert.Equal(world.InMemory(input), world.Numbers(page).Order().ToArray());
        }

        // Cero y false son respuestas; «in» trae la opción retirada y anyOf, una de las elegidas.
        Assert.Equal([3, 4], world.InMemory(new(world.Liters, "answered", null)));
        Assert.Equal([3, 4], world.InMemory(new(world.Urgent, "answered", null)));
        Assert.Equal([1], world.InMemory(new(world.State, "in", [world.Closed.ToString()])));
        Assert.Equal([4], world.InMemory(new(world.Faults, "anyOf", [world.Noise.ToString()])));
        Assert.Equal([1, 2, 5], world.InMemory(new(world.Liters, "unanswered", null)));
        Assert.Equal([1, 2], world.InMemory(new(world.Liters, "notAsked", null)));
    }

    [Fact]
    public async Task Companies_respondents_versions_range_and_search_narrow_the_sheet()
    {
        var world = await SeedAsync("Filtros");

        Assert.Equal(new[] { 2 }, await NumbersAsync(world, new { companies = new[] { world.Company.ToString() } }));
        // «Sin empresa» es la respuesta sin ninguna: también la de un contacto.
        Assert.Equal(new[] { 1, 3, 4, 5 }, await NumbersAsync(world, new { companies = new[] { "none" } }));
        Assert.Equal(new[] { 5 }, await NumbersAsync(world, new { respondents = new[] { new { kind = "Contact", id = world.Contact } } }));
        Assert.Equal(new[] { 1, 2, 3, 4 },
            await NumbersAsync(world, new { respondents = new[] { new { kind = "Member", id = world.OwnerId } } }));
        Assert.Equal(new[] { 1, 2 }, await NumbersAsync(world, new { versions = new[] { 1 } }));
        Assert.Empty(await NumbersAsync(world, new { versions = new[] { 2 } }));
        Assert.Equal(new[] { 2, 3 }, await NumbersAsync(world, new { received = new { fromUtc = StartUtc.AddHours(1), toUtc = StartUtc.AddHours(3) } }));
        // Solo los textos largos: «Ana» es un texto corto y «ruido» está en las notas.
        Assert.Equal(new[] { 1 }, await NumbersAsync(world, new { search = "RUIDO" }));
        Assert.Empty(await NumbersAsync(world, new { search = "Ana" }));
        Assert.Equal(new[] { 3 }, await NumbersAsync(world, new { search = "100%" }));
        Assert.Empty(await NumbersAsync(world, new { search = "_" }));
    }

    [Fact]
    public async Task Sorts_by_an_option_and_by_a_sealed_number_with_empties_last_in_both_directions()
    {
        var world = await SeedAsync("Orden");

        // La opción por su texto sellado: Abierto (R3 y R2, la más nueva primero), Cerrado (la retirada) y después las vacías.
        Assert.Equal(new[] { 3, 2, 1, 5, 4 }, await SortedAsync(world, "field", world.State));
        Assert.Equal(new[] { 1, 3, 2, 5, 4 }, await SortedAsync(world, "-field", world.State));
        // El cupo sellado como número (30 < 200 < 1500; como texto sería al revés); R3 tiene el cliente sin cupo y R5, ninguno.
        Assert.Equal(new[] { 4, 2, 1, 5, 3 }, await SortedAsync(world, "catalogField", world.Customer, world.Quota));
        Assert.Equal(new[] { 1, 2, 4, 5, 3 }, await SortedAsync(world, "-catalogField", world.Customer, world.Quota));
        // Un número: el cero es un valor.
        Assert.Equal(new[] { 3, 4, 5, 2, 1 }, await SortedAsync(world, "field", world.Liters));
        Assert.Equal(new[] { 4, 3, 5, 2, 1 }, await SortedAsync(world, "-field", world.Liters));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, await SortedAsync(world, "number"));
        // Quién cargó, por el orden de su enum (miembro y después contacto); el canal es el mismo y manda el orden de siempre.
        Assert.Equal(new[] { 4, 3, 2, 1, 5 }, await SortedAsync(world, "respondentKind"));
        Assert.Equal(new[] { 5, 4, 3, 2, 1 }, await SortedAsync(world, "-respondentKind"));
        Assert.Equal(new[] { 5, 4, 3, 2, 1 }, await SortedAsync(world, "channel"));
    }

    [Fact]
    public async Task An_inverted_range_or_a_column_that_does_not_sort_is_400_and_a_foreign_form_is_404()
    {
        var world = await SeedAsync("Errores");

        var (inverted, invertedBody) = await SearchAsync(world, new
        {
            filters = new { received = new { fromUtc = StartUtc.AddDays(1), toUtc = StartUtc } },
        });
        Assert.Equal(HttpStatusCode.BadRequest, inverted);
        Assert.Equal(FormRecordFilterErrors.InvalidCode, invertedBody.GetProperty("code").GetString());

        var (unsorted, unsortedBody) = await SearchAsync(world, new { sort = "field", sortFieldId = world.Faults });
        Assert.Equal(HttpStatusCode.BadRequest, unsorted);
        Assert.Equal(FormRecordFilterErrors.InvalidCode, unsortedBody.GetProperty("code").GetString());

        var (unknown, _) = await SearchAsync(world, new { sort = "respondentName" });
        Assert.Equal(HttpStatusCode.BadRequest, unknown);

        var (missing, missingBody) = await SearchAsync(world with { FormId = Guid.NewGuid() }, new { });
        Assert.Equal(HttpStatusCode.NotFound, missing);
        var (other, _, _) = await FormsTestData.BusinessAsync(factory, "Ajena");
        using var foreign = await other.GetAsync($"{FormsTestData.Forms}/{world.FormId}/records/columns", Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var foreignBody = JsonDocument.Parse(await foreign.Content.ReadAsStringAsync(Ct));
        Assert.Equal(missingBody.GetProperty("code").GetString(), foreignBody.RootElement.GetProperty("code").GetString());

        var reader = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.Read);
        using var forbidden = await reader.PostAsJsonAsync($"{FormsTestData.Forms}/{world.FormId}/records/search", new { }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    private static async Task<int[]> NumbersAsync(World world, object filters)
    {
        var (status, page) = await SearchAsync(world, new { filters, pageSize = 50 });
        Assert.Equal(HttpStatusCode.OK, status);
        return [.. world.Numbers(page).Order()];
    }

    private static async Task<int[]> SortedAsync(World world, string sort, Guid? sortFieldId = null, Guid? sortCatalogFieldId = null)
    {
        var (status, page) = await SearchAsync(world, new { sort, sortFieldId, sortCatalogFieldId, pageSize = 50 });
        Assert.Equal(HttpStatusCode.OK, status);
        return world.Numbers(page);
    }

    private static Task<(HttpStatusCode Status, JsonElement Body)> SearchAsync(World world, object body) =>
        PostAsync(world, "search", body);

    private static async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(World world, string route, object body)
    {
        using var response = await world.Client.PostAsJsonAsync($"{FormsTestData.Forms}/{world.FormId}/records/{route}", body, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        if (text.Length == 0) return (response.StatusCode, default);
        using var document = JsonDocument.Parse(text);
        return (response.StatusCode, document.RootElement.Clone());
    }

    // v1 publicada (nombre, estado con Abierto y Cerrado, cliente de un catálogo y notas), v2 fallida (suma «Fantasma») y v3 activa:
    // sin Fantasma, «Cerrado» retirada y con litros, urgente y fallas. R1 y R2 son de la v1; R3, R4 y R5 (un contacto), de la v3.
    private async Task<World> SeedAsync(string name, int filler = 0)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, name);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var catalogId = Guid.NewGuid();
        Dictionary<int, IReadOnlyList<FormDraftQuestion>> questions = [];
        var versionIds = new Guid[4];
        FormDefinition definition = null!;

        var published = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            definition = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar",
            [
                Input(FormQuestionType.ShortText, "Nombre", maxLength: 80),
                Input(FormQuestionType.Choice, "Estado", options: [new(null, "Abierto"), new(null, "Cerrado")]),
                Input(FormQuestionType.Choice, "Cliente", catalogId: catalogId),
                Input(FormQuestionType.LongText, "Notas", maxLength: 500),
            ], []).Value;
            var state = FormDefinitionState.Create(definition.Id);
            state.LockPrefix(StartUtc);
            db.Add(definition);
            db.Add(state);

            var v1 = Publish(db, definition, state, 1, ownerId, fails: false);
            questions[1] = FormDraft.QuestionsFromJson(v1.QuestionsJson);
            var (nameQ, stateQ, clientQ, notesQ) = (questions[1][0], questions[1][1], questions[1][2], questions[1][3]);
            Assert.True(definition.SaveDraft("Visita", "VIS", FormAudience.Both, "Enviar",
                [Keep(nameQ), Keep(stateQ), Keep(clientQ), Keep(notesQ), Input(FormQuestionType.ShortText, "Fantasma", maxLength: 80)],
                [], isPrefixLocked: true, questions[1].Select(question => question.FieldId).ToHashSet()).IsSuccess);
            var v2 = Publish(db, definition, state, 2, ownerId, fails: true);
            questions[2] = FormDraft.QuestionsFromJson(v2.QuestionsJson);
            // La v3 cambia el nombre y suma un título antes de litros: el detalle de una respuesta de la v1 no los tiene (B7).
            Assert.True(definition.SaveDraft("Visita técnica", "VIS", FormAudience.Both, "Enviar",
            [
                Keep(nameQ), Keep(stateQ with { Options = [stateQ.Options[0]] }), Keep(clientQ), Keep(notesQ),
                Input(FormQuestionType.Number, "Litros", decimals: 2),
                Input(FormQuestionType.YesNo, "Urgente"),
                Input(FormQuestionType.MultiChoice, "Fallas", minSelections: 0, maxSelections: 2,
                    options: [new(null, "Frío"), new(null, "Ruido")]),
            ], [new(null, "Equipo", 4)], isPrefixLocked: true, questions[2].Select(question => question.FieldId).ToHashSet()).IsSuccess);
            var v3 = Publish(db, definition, state, 3, ownerId, fails: false);
            questions[3] = FormDraft.QuestionsFromJson(v3.QuestionsJson);
            (versionIds[1], versionIds[2], versionIds[3]) = (v1.Id, v2.Id, v3.Id);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(published.IsSuccess, published.IsFailure ? published.Error.Code : null);

        var world = new World(client, tenantId, ownerId, definition.Id, questions, versionIds, Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid());
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            world.AddRecords(db, filler);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return world;
    }

    private static FormVersion Publish(ApplicationDbContext db, FormDefinition definition, FormDefinitionState state, int number,
        Guid ownerId, bool fails)
    {
        var nowUtc = StartUtc.AddMinutes(-60 + number);
        var version = FormVersion.Seal(definition, number, ownerId, nowUtc).Value;
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, nowUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True((fails ? publication.Fail("Meta.Rejected", null, nowUtc) : publication.PublishAndActivate(state, nowUtc)).IsSuccess);
        db.Add(version);
        db.Add(publication);
        return version;
    }

    private static FormDraftQuestionInput Input(FormQuestionType type, string label, int? maxLength = null, int? decimals = null,
        int? minSelections = null, int? maxSelections = null, Guid? catalogId = null, IReadOnlyList<FormDraftChoiceInput>? options = null) =>
        new(null, type, label, Help: null, Required: false, maxLength, decimals, minSelections, maxSelections, catalogId,
            Presentation: null, options ?? []);

    private static FormDraftQuestionInput Keep(FormDraftQuestion question) =>
        new(question.FieldId, question.Type, question.Label, question.Help, question.Required, question.MaxLength, question.Decimals,
            question.MinSelections, question.MaxSelections, question.CatalogId, question.Presentation,
            [.. question.Options.Select(option => new FormDraftChoiceInput(option.ChoiceId, option.Label))]);

    private sealed record World(HttpClient Client, Guid TenantId, Guid OwnerId, Guid FormId,
        IReadOnlyDictionary<int, IReadOnlyList<FormDraftQuestion>> Questions, Guid[] VersionIds, Guid Company, Guid Contact,
        Guid Quota, Guid TaxId)
    {
        private readonly Dictionary<Guid, (int Number, Guid VersionId, List<FormRecordValue> Values)> _records = [];

        public Guid Name => Questions[1][0].FieldId;
        public Guid State => Questions[1][1].FieldId;
        public Guid Customer => Questions[1][2].FieldId;
        public Guid Notes => Questions[1][3].FieldId;
        public Guid Ghost => Questions[2][4].FieldId;
        public Guid Liters => Questions[3][4].FieldId;
        public Guid Urgent => Questions[3][5].FieldId;
        public Guid Faults => Questions[3][6].FieldId;
        public Guid Open => Questions[1][1].Options[0].ChoiceId;
        public Guid Closed => Questions[1][1].Options[1].ChoiceId;
        public Guid Noise => Questions[3][6].Options[1].ChoiceId;

        public Guid Id(int number) => _records.Single(record => record.Value.Number == number).Key;

        public int[] Numbers(JsonElement page) =>
            [.. page.GetProperty("items").EnumerateArray().Select(item => _records[item.GetProperty("id").GetGuid()].Number)];

        // Lo que dice el dominio en memoria para cada respuesta, con las versiones que tenían la pregunta.
        public int[] InMemory(FormRecordConditionInput input)
        {
            var created = FormRecordCondition.CreateMany([input],
                fieldId => Questions.Values.SelectMany(version => version).FirstOrDefault(question => question.FieldId == fieldId)?.Type);
            Assert.True(created.IsSuccess);
            var condition = Assert.Single(created.Value);
            return [.. _records.Values
                .Where(record => condition.Matches(
                    Questions[Array.IndexOf(VersionIds, record.VersionId)].Any(question => question.FieldId == condition.FieldId),
                    [.. record.Values.Where(value => value.FieldId == condition.FieldId)]))
                .Select(record => record.Number).Order()];
        }

        public void AddRecords(ApplicationDbContext db, int filler)
        {
            Add(db, 1, VersionIds[1], member: true, [], record =>
            [
                FormRecordValue.ForText(record, Name, FormQuestionType.ShortText, "Ána"),
                Choice(record, State, Closed, "Cerrado"),
                CustomerChoice(record, "Frigorífico Norte", ("1500", true)),
                FormRecordValue.ForText(record, Notes, FormQuestionType.LongText, "El equipo hace un ruido extraño"),
            ]);
            Add(db, 2, VersionIds[1], member: true, [Company], record =>
            [
                FormRecordValue.ForText(record, Name, FormQuestionType.ShortText, "Beto"),
                Choice(record, State, Open, "Abierto"),
                CustomerChoice(record, "Lácteos Sur", ("200", true)),
            ]);
            Add(db, 3, VersionIds[3], member: true, [], record =>
            [
                FormRecordValue.ForText(record, Name, FormQuestionType.ShortText, "Carla"),
                Choice(record, State, Open, "Abierto"),
                CustomerChoice(record, "Granja Este", (null, false)),
                FormRecordValue.ForNumber(record, Liters, 0m),
                FormRecordValue.ForYesNo(record, Urgent, false),
                FormRecordValue.ForText(record, Notes, FormQuestionType.LongText, "Sin novedad, 100% en orden"),
            ]);
            Add(db, 4, VersionIds[3], member: true, [], record =>
            [
                FormRecordValue.ForText(record, Name, FormQuestionType.ShortText, "Darío"),
                CustomerChoice(record, "Molino Oeste", ("30", true)),
                FormRecordValue.ForNumber(record, Liters, 12.5m),
                FormRecordValue.ForYesNo(record, Urgent, true),
                FormRecordValue.ForChoice(record, Faults, FormQuestionType.MultiChoice, 0, Questions[3][6].Options[0].ChoiceId, "Frío"),
                FormRecordValue.ForChoice(record, Faults, FormQuestionType.MultiChoice, 1, Noise, "Ruido"),
            ]);
            Add(db, 5, VersionIds[3], member: false, [], record =>
            [
                FormRecordValue.ForText(record, Name, FormQuestionType.ShortText, "Eva"),
            ]);
            for (var number = 6; number < 6 + filler; number++)
                Add(db, number, VersionIds[3], member: true, [], record => []);
            db.Add(FormRecordCatalogField.Create(FormId, Customer, Quota, "cupo", "Cupo", FormCatalogFieldType.DecimalNumber, 0));
            db.Add(FormRecordCatalogField.Create(FormId, Customer, TaxId, "cuit", "CUIT", FormCatalogFieldType.Text, 1));
        }

        private void Add(ApplicationDbContext db, int number, Guid versionId, bool member, Guid[] companyIds,
            Func<Guid, FormRecordValue[]> values)
        {
            var submittedAtUtc = StartUtc.AddHours(number - 1);
            var sourceKey = $"whatsapp:{Guid.CreateVersion7():D}";
            var record = member
                ? FormRecord.CreateMember(FormId, versionId, number, sourceKey, "whatsapp", OwnerId, companyIds,
                    submittedAtUtc, submittedAtUtc)
                : FormRecord.CreateContact(FormId, versionId, number, sourceKey, "whatsapp", Contact, submittedAtUtc, submittedAtUtc);
            var rows = values(record.Id);
            db.Add(record);
            db.AddRange(rows);
            _records[record.Id] = (number, versionId, [.. rows]);
        }

        private static FormRecordValue Choice(Guid record, Guid fieldId, Guid choiceId, string label) =>
            FormRecordValue.ForChoice(record, fieldId, FormQuestionType.Choice, 0, choiceId, label);

        // La opción del catálogo con sus datos sellados: el CUIT siempre y el cupo (un número canónico) cuando lo tiene.
        private FormRecordValue CustomerChoice(Guid record, string label, (string? Quota, bool HasQuota) quota)
        {
            List<FormSealedChoiceField> fields = [new(TaxId, "cuit", "CUIT", FormCatalogFieldType.Text,
                JsonSerializer.SerializeToElement("30-" + label.Length))];
            if (quota.HasQuota)
                fields.Add(new(Quota, "cupo", "Cupo", FormCatalogFieldType.DecimalNumber, JsonSerializer.SerializeToElement(quota.Quota)));
            return FormRecordValue.ForChoice(record, Customer, FormQuestionType.Choice, 0, Guid.NewGuid(), label,
                Questions[1][2].CatalogId, choiceFieldsJson: FormSealedChoiceField.ToJson(fields));
        }
    }
}
