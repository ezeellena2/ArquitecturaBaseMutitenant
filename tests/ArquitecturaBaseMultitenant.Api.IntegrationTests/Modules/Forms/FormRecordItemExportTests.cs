using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormRecordItemExportTests(ApiFactory factory)
{
    private static readonly DateTime ReceivedUtc = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Excel_expands_items_and_dashboard_totals_the_sealed_money()
    {
        var world = await SeedAsync(factory, factory, "Ítems Excel", boundary: false);
        using var response = await world.Client.PostAsJsonAsync(world.Export, new { sort = "number" }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));

        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync(Ct));
        var sheet = Assert.Single(workbook.Worksheets);
        Assert.Equal(["N°", "Recibida", "Cargó", "Canal", "Estado", "Empresas", "Pedido", "Nota", "Ítem", "Cantidad", "Total (ARS)"], Headers(sheet));
        Assert.Equal("—", sheet.Cell(2, 9).GetString());
        Assert.Equal(FormRecord.FormatDisplayNumber("PED", 2), sheet.Cell(3, 1).GetString());
        Assert.Equal(sheet.Cell(3, 1).GetString(), sheet.Cell(4, 1).GetString());
        Assert.Equal("Pedido nuevo", sheet.Cell(4, 7).GetString());
        Assert.Equal("No se mostró", sheet.Cell(3, 8).GetString());
        Assert.Equal(1, sheet.Cell(3, 9).GetValue<int>());
        Assert.Equal(2, sheet.Cell(4, 9).GetValue<int>());
        Assert.Equal(5, sheet.Cell(3, 10).GetValue<int>());
        Assert.True(sheet.Cell(4, 10).IsEmpty());
        Assert.Equal(12.25m, sheet.Cell(3, 11).GetValue<decimal>());
        Assert.Equal("#,##0.00", sheet.Cell(3, 11).Style.NumberFormat.Format);
        Assert.True(sheet.Cell(5, 9).IsEmpty());
        Assert.Equal(5, sheet.LastRowUsed()!.RowNumber());

        using var onePerResponse = await world.Client.PostAsJsonAsync(world.Export, new { rowsPer = "record" }, Ct);
        Assert.True(onePerResponse.StatusCode == HttpStatusCode.OK, await onePerResponse.Content.ReadAsStringAsync(Ct));
        using var recordsWorkbook = new XLWorkbook(await onePerResponse.Content.ReadAsStreamAsync(Ct));
        var records = Assert.Single(recordsWorkbook.Worksheets);
        Assert.DoesNotContain("Ítem", Headers(records));
        Assert.DoesNotContain("Cantidad", Headers(records));
        Assert.Equal(4, records.LastRowUsed()!.RowNumber());

        using var dashboard = await world.Client.PostAsJsonAsync(world.Dashboard, new { }, Ct);
        Assert.True(dashboard.StatusCode == HttpStatusCode.OK, await dashboard.Content.ReadAsStringAsync(Ct));
        using var payload = JsonDocument.Parse(await dashboard.Content.ReadAsStringAsync(Ct));
        var card = Assert.Single(payload.RootElement.GetProperty("numbers").EnumerateArray());
        Assert.Equal("ARS", card.GetProperty("currency").GetString());
        Assert.Equal("17.25", card.GetProperty("sum").GetString());
    }

    [Fact]
    public async Task Blank_items_keep_one_row_each_even_when_no_response_of_the_file_has_item_values()
    {
        var world = await SeedAsync(factory, factory, "Ítems en blanco Excel", boundary: false, blankItems: true);
        using var mixed = await world.Client.PostAsJsonAsync(world.Export, new { sort = "number" }, Ct);
        Assert.True(mixed.StatusCode == HttpStatusCode.OK, await mixed.Content.ReadAsStringAsync(Ct));
        using (var workbook = new XLWorkbook(await mixed.Content.ReadAsStreamAsync(Ct)))
        {
            // Las tres respuestas de siempre ocupan hasta la fila 5; la que trae dos ítems sin contestar suma dos más.
            AssertBlankItems(Assert.Single(workbook.Worksheets), firstRow: 6);
        }

        // Desde el minuto cuatro queda solo esa respuesta: el lote entero llega sin valores de ítems.
        using var alone = await world.Client.PostAsJsonAsync(world.Export,
            new { filters = new { received = new { fromUtc = ReceivedUtc.AddMinutes(4) } } }, Ct);
        Assert.True(alone.StatusCode == HttpStatusCode.OK, await alone.Content.ReadAsStringAsync(Ct));
        using var onlyBlank = new XLWorkbook(await alone.Content.ReadAsStreamAsync(Ct));
        AssertBlankItems(Assert.Single(onlyBlank.Worksheets), firstRow: 2);

        static void AssertBlankItems(IXLWorksheet sheet, int firstRow)
        {
            Assert.Equal(firstRow + 1, sheet.LastRowUsed()!.RowNumber());
            for (var item = 0; item < 2; item++)
            {
                Assert.Equal(FormRecord.FormatDisplayNumber("PED", 4), sheet.Cell(firstRow + item, 1).GetString());
                Assert.Equal("Todo en blanco", sheet.Cell(firstRow + item, 7).GetString());
                Assert.Equal(item + 1, sheet.Cell(firstRow + item, 9).GetValue<int>());
                Assert.True(sheet.Cell(firstRow + item, 10).IsEmpty());
            }
        }
    }

    [Fact]
    public async Task At_the_row_cap_the_writer_opens_and_one_more_is_rejected_before_opening_it()
    {
        var writer = new CountingWriter();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFormRecordSpreadsheet>();
            services.AddSingleton<IFormRecordSpreadsheet>(writer);
        }));
        var world = await SeedAsync(factory, host, "Tope filas Excel", boundary: true);

        using var refused = await world.Client.PostAsJsonAsync(world.Export, new { }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        using var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Ct));
        Assert.Equal(FormRecordExportErrors.TooManyRowsCode, problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, writer.Opened);

        // Hasta el último minuto antes de cargar la respuesta extra quedan exactamente cien mil filas.
        using var allowed = await world.Client.PostAsJsonAsync(world.Export,
            new { filters = new { received = new { toUtc = ReceivedUtc.AddMinutes(1004) } } }, Ct);
        Assert.True(allowed.StatusCode == HttpStatusCode.OK, await allowed.Content.ReadAsStringAsync(Ct));
        Assert.Equal(1, writer.Opened);
    }

    internal static async Task<World> SeedAsync(ApiFactory factory, WebApplicationFactory<Program> host, string name, bool boundary,
        bool blankItems = false)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, name);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var formId = Guid.Empty;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var definition = FormDefinition.Create("Pedido", "PED", FormAudience.Employees, "Enviar",
                [Input(FormQuestionType.ShortText, "Pedido")], []).Value;
            formId = definition.Id;
            var state = FormDefinitionState.Create(formId);
            state.LockPrefix(ReceivedUtc);
            db.Add(definition);
            db.Add(state);
            var first = Publish(db, definition, state, ownerId, 1);
            var nameId = Assert.Single(definition.ReadDraft().Questions).FieldId;
            var blockAlias = Guid.NewGuid();
            var saved = definition.SaveDraft("Pedido", "PED", FormAudience.Employees, "Enviar",
            [
                Input(FormQuestionType.ShortText, "Pedido") with { FieldId = nameId },
                Input(FormQuestionType.ShortText, "Nota") with
                {
                    VisibleIf = [new(nameId, FormConditionOperators.Unanswered, [])],
                },
                Input(FormQuestionType.Rows, "Productos") with { ClientFieldId = blockAlias, Rows = new(0, 100) },
                Input(FormQuestionType.Number, "Cantidad") with { RowsOf = blockAlias },
                Input(FormQuestionType.Calculation, "Total") with
                {
                    Calculation = new([new(FormFormulaTokenKind.Number, 5m)], "ARS", 2),
                },
            ], [], isPrefixLocked: true);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
            var second = Publish(db, definition, state, ownerId, 2);
            var questions = definition.ReadDraft().Questions;
            var blockId = questions[2].FieldId;
            var currency = CurrencyCode.Create("ARS").Value;

            AddRecord(db, ownerId, first, 1);
            var filled = AddRecord(db, ownerId, second, 2);
            filled.SetHiddenFields([questions[1].FieldId]);
            db.Add(FormRecordValue.ForText(filled.Id, nameId, FormQuestionType.ShortText, "Pedido nuevo"));
            db.Add(FormRecordValue.ForRows(filled.Id, blockId, 2));
            db.Add(FormRecordValue.ForCalculation(filled.Id, questions[4].FieldId, 12.25m, currency));
            db.Add(FormRecordRowValue.From(blockId, 0, FormRecordValue.ForNumber(filled.Id, questions[3].FieldId, 5m)));
            var empty = AddRecord(db, ownerId, second, 3);
            db.Add(FormRecordValue.ForCalculation(empty.Id, questions[4].FieldId, 5m, currency));
            if (blankItems)
            {
                var blank = AddRecord(db, ownerId, second, 4);
                db.Add(FormRecordValue.ForText(blank.Id, nameId, FormQuestionType.ShortText, "Todo en blanco"));
                db.Add(FormRecordValue.ForRows(blank.Id, blockId, 2));
            }

            if (boundary)
            {
                for (var number = 4; number <= 1002; number++)
                    db.Add(FormRecordValue.ForRows(AddRecord(db, ownerId, second, number).Id, blockId, 100));
                db.Add(FormRecordValue.ForRows(AddRecord(db, ownerId, second, 1003).Id, blockId, 96));
                AddRecord(db, ownerId, second, 1004);
            }

            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return new World(client, formId);
    }

    private static FormVersion Publish(ApplicationDbContext db, FormDefinition definition, FormDefinitionState state, Guid ownerId,
        int number)
    {
        var version = FormVersion.Seal(definition, number, ownerId, ReceivedUtc).Value;
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, ReceivedUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, ReceivedUtc).IsSuccess);
        db.Add(version);
        db.Add(publication);
        return version;
    }

    private static FormRecord AddRecord(ApplicationDbContext db, Guid ownerId, FormVersion version, int number)
    {
        var when = ReceivedUtc.AddMinutes(number);
        var record = FormRecord.CreateMember(version.DefinitionId, version.Id, number, $"whatsapp:{Guid.NewGuid():D}", "whatsapp",
            ownerId, [], when, when);
        db.Add(record);
        return record;
    }

    private static FormDraftQuestionInput Input(FormQuestionType type, string label) =>
        new(null, type, label, Help: null, Required: false, MaxLength: type == FormQuestionType.ShortText ? 80 : null,
            Decimals: type == FormQuestionType.Number ? 0 : null, MinSelections: null, MaxSelections: null, CatalogId: null,
            Presentation: null, Options: []);

    private static string[] Headers(IXLWorksheet sheet) => [.. sheet.Row(1).CellsUsed().Select(cell => cell.GetString())];

    internal sealed record World(HttpClient Client, Guid FormId)
    {
        public string Export => $"{FormsTestData.Forms}/{FormId}/records/export";
        public string Dashboard => $"{FormsTestData.Forms}/{FormId}/records/dashboard";
    }

    private sealed class CountingWriter : IFormRecordSpreadsheet
    {
        public int Opened { get; private set; }

        public Task<Stream> WriteAsync(FormRecordSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormRecordCell>> rows,
            CancellationToken ct)
        {
            Opened++;
            return Task.FromResult<Stream>(new MemoryStream([1]));
        }
    }
}
