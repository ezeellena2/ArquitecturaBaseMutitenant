using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordsTests
{
    [Fact]
    public async Task Item_conditions_match_the_same_item_and_facet_options_count_each_response_once()
    {
        var data = await SeedLogicAsync("Ítems y filtros");
        var quantityFilter = new { fieldId = data.Quantity, @operator = "gte", values = new[] { "10" } };
        var filtered = new
        {
            conditions = new[]
        {
            quantityFilter,
            new { fieldId = data.ItemText, @operator = "contains", values = new[] { "motor" } },
        }
        };
        Assert.Equal([data.SameItem], await LogicIdsAsync(data.World, filtered));
        Assert.Equal([data.SameItem, data.SplitItems], await LogicIdsAsync(data.World, new { search = "MOTOR" }));

        var (status, facets) = await PostAsync(data.World, "facets", new
        {
            filters = new { conditions = new[] { quantityFilter } },
            dimensions = new[] { $"field:{data.ItemChoice:D}" },
        });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(2, facets.GetProperty("total").GetInt32());
        var counts = facets.GetProperty("dimensions")[0].GetProperty("options").EnumerateArray()
            .ToDictionary(option => option.GetProperty("label").GetString()!, option => option.GetProperty("count").GetInt32());
        Assert.Equal(1, counts["Disponible"]);
        Assert.Equal(1, counts["Faltante"]);

        var (navStatus, navigation) = await PostAsync(data.World, $"{data.SameItem}/navigation", new { filters = filtered });
        Assert.Equal(HttpStatusCode.OK, navStatus);
        Assert.Equal(1, navigation.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Old_missing_hidden_and_unanswered_are_distinct_and_detail_lists_even_the_empty_item()
    {
        var data = await SeedLogicAsync("Detalle e importes");
        Assert.Equal([data.SplitItems], await LogicIdsAsync(data.World, Presence(data.Conditional, "notShown")));
        Assert.Equal([data.Old], await LogicIdsAsync(data.World, Presence(data.Conditional, "notAsked")));
        Assert.Equal([data.SameItem, data.SplitItems, data.Old], await LogicIdsAsync(data.World, Presence(data.Conditional, "unanswered")));
        Assert.Equal([data.SameItem, data.SplitItems], await LogicIdsAsync(data.World, Presence(data.Quantity, "answered")));

        var (status, page) = await SearchAsync(data.World, new { sort = "field", sortFieldId = data.Total });
        Assert.Equal(HttpStatusCode.OK, status);
        var items = page.GetProperty("items");
        Assert.Equal([data.SameItem, data.SplitItems, data.Old], items.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()));
        Assert.Equal("hidden", items[1].GetProperty("values").GetProperty(data.Conditional.ToString()).GetProperty("kind").GetString());
        Assert.False(items[2].GetProperty("values").TryGetProperty(data.Block.ToString(), out _));
        var sheetBlock = items[0].GetProperty("values").GetProperty(data.Block.ToString());
        Assert.Equal(3, sheetBlock.GetProperty("count").GetInt32());
        Assert.False(sheetBlock.TryGetProperty("rows", out _));

        using var response = await data.World.Client.GetAsync($"{FormsTestData.Forms}/{data.World.FormId}/records/{data.SameItem}", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var details = document.RootElement;
        var values = details.GetProperty("values");
        var rows = values.GetProperty(data.Block.ToString()).GetProperty("rows");
        Assert.Equal([0, 1, 2], rows.EnumerateArray().Select(row => row.GetProperty("position").GetInt32()));
        Assert.Equal(3, rows[2].GetProperty("values").EnumerateObject().Count());
        Assert.All(rows[2].GetProperty("values").EnumerateObject(), entry => Assert.Equal(JsonValueKind.Null, entry.Value.ValueKind));
        var total = values.GetProperty(data.Total.ToString());
        Assert.Equal("money", total.GetProperty("kind").GetString());
        Assert.Equal(2.50m, total.GetProperty("amount").GetDecimal());
        Assert.Equal("ARS", total.GetProperty("currency").GetString());
        var definition = details.GetProperty("questions").EnumerateArray()
            .Single(question => question.GetProperty("fieldId").GetGuid() == data.Total);
        Assert.Equal("2.5", definition.GetProperty("calculation").GetProperty("tokens")[0].GetProperty("value").GetString());
    }

    private static object Presence(Guid fieldId, string op) => new { conditions = new[] { new { fieldId, @operator = op } } };

    private static async Task<Guid[]> LogicIdsAsync(World world, object filters)
    {
        var (status, body) = await SearchAsync(world, new { filters });
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return [.. body.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetGuid())];
    }

    private async Task<LogicWorld> SeedLogicAsync(string name, bool withCompany = false)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, name);
        Guid? company = withCompany ? await OrganizationJourney.CreateCompanyAsync(client, "Empresa de los ítems", Ct) : null;
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        FormDefinition definition = null!;
        var versionIds = new Guid[3];
        Dictionary<int, IReadOnlyList<FormDraftQuestion>> questions = [];
        var logicDone = await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            definition = FormDefinition.Create("Pedido", "PED", FormAudience.Both, "Enviar", [Input(FormQuestionType.YesNo, "¿Mostrar nota?")], []).Value;
            var state = FormDefinitionState.Create(definition.Id);
            state.LockPrefix(StartUtc);
            db.Add(definition);
            db.Add(state);
            var first = Publish(db, definition, state, 1, ownerId, fails: false);
            versionIds[1] = first.Id;
            questions[1] = FormDraft.QuestionsFromJson(first.QuestionsJson);
            var switchQuestion = questions[1][0];
            var blockAlias = Guid.NewGuid();
            var saved = definition.SaveDraft("Pedido", "PED", FormAudience.Both, "Enviar", [
                Keep(switchQuestion),
                Input(FormQuestionType.ShortText, "Nota", maxLength: 80) with
                {
                    VisibleIf = [new FormLogicCondition(switchQuestion.FieldId, "in", ["true"])],
                },
                Input(FormQuestionType.Rows, "Productos") with { ClientFieldId = blockAlias, Rows = new(0, 3) },
                Input(FormQuestionType.Number, "Unidades") with { RowsOf = blockAlias },
                Input(FormQuestionType.LongText, "Descripción", maxLength: 100) with { RowsOf = blockAlias },
                Input(FormQuestionType.Choice, "Estado del ítem", options: [new(null, "Disponible"), new(null, "Faltante")]) with { RowsOf = blockAlias },
                Input(FormQuestionType.Calculation, "Total") with { Calculation = new([new(FormFormulaTokenKind.Number, 2.5m)], "ARS", 2) },
            ], [], isPrefixLocked: true, new HashSet<Guid> { switchQuestion.FieldId });
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
            var second = Publish(db, definition, state, 2, ownerId, fails: false);
            versionIds[2] = second.Id;
            questions[2] = FormDraft.QuestionsFromJson(second.QuestionsJson);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(logicDone.IsSuccess);

        var world = new World(client, tenantId, ownerId, definition.Id, questions, versionIds, Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid());
        var current = questions[2];
        var data = new LogicWorld(world, current[1].FieldId, current[2].FieldId, current[3].FieldId, current[4].FieldId,
            current[5].FieldId, current[6].FieldId)
        { Company = company };
        var inserted = await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            var old = NewLogicRecord(world, 1, versionIds[1]);
            var split = NewLogicRecord(world, 2, versionIds[2]);
            var same = NewLogicRecord(world, 3, versionIds[2], company);
            split.SetHiddenFields([data.Conditional]);
            db.AddRange(old, split, same);
            db.AddRange(FormRecordValue.ForRows(split.Id, data.Block, 2), FormRecordValue.ForRows(same.Id, data.Block, 3));
            var currency = CurrencyCode.Create("ARS").Value;
            db.AddRange(FormRecordValue.ForCalculation(split.Id, data.Total, 10m, currency),
                FormRecordValue.ForCalculation(same.Id, data.Total, 2.5m, currency));
            AddLogicItem(db, data, current[5].Options[0], split.Id, 0, 1m, "Motor");
            AddLogicItem(db, data, current[5].Options[1], split.Id, 1, 20m, "Bomba");
            AddLogicItem(db, data, current[5].Options[0], same.Id, 0, 10m, "Motor principal");
            AddLogicItem(db, data, current[5].Options[0], same.Id, 1, 15m, "Motor auxiliar");
            data = data with { Old = old.Id, SplitItems = split.Id, SameItem = same.Id };
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(inserted.IsSuccess);
        return data;
    }

    private static FormRecord NewLogicRecord(World world, int number, Guid versionId, Guid? company = null) => FormRecord.CreateMember(world.FormId,
        versionId, number, Guid.NewGuid().ToString("D"), "whatsapp", world.OwnerId, company is { } id ? [id] : [],
        StartUtc.AddHours(number), StartUtc.AddHours(number));

    private static void AddLogicItem(ApplicationDbContext db, LogicWorld data, FormDraftChoice choice, Guid recordId, short item,
        decimal quantity, string text) => db.AddRange(
        FormRecordRowValue.From(data.Block, item, FormRecordValue.ForNumber(recordId, data.Quantity, quantity)),
        FormRecordRowValue.From(data.Block, item, FormRecordValue.ForText(recordId, data.ItemText, FormQuestionType.LongText, text)),
        FormRecordRowValue.From(data.Block, item, FormRecordValue.ForChoice(recordId, data.ItemChoice, FormQuestionType.Choice, 0,
            choice.ChoiceId, choice.Label)));

    private sealed record LogicWorld(World World, Guid Conditional, Guid Block, Guid Quantity, Guid ItemText, Guid ItemChoice, Guid Total)
    {
        public Guid Old { get; init; }
        public Guid SplitItems { get; init; }
        public Guid SameItem { get; init; }
        public Guid? Company { get; init; }
    }
}
