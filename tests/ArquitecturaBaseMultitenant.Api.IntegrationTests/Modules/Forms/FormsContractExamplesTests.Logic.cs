using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormsContractExamplesTests
{
    private const string LogicForms = FormsTestData.Forms;
    private const string LogicForm = LogicForms + "/{id}";
    private const string LogicDraft = LogicForm + "/draft";
    private const string LogicChecks = LogicForm + "/publication-checks";
    private const string LogicPublications = LogicForm + "/publications";
    private const string LogicRecords = LogicForm + "/records";

    private async Task RecordFormLogicExamplesAsync()
    {
        var channel = new FormPublicationsTests.FakeFormChannel
        {
            NextCheck = WhatsAppFlowBuilder.Check,
            NextPublish = request => new(StructuredPublicationState.Published, false,
                $"Pedido de materiales · v{request.Version.Number} · 00000000", null, []),
        };
        var clock = new ControllableClock();
        using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Forms:MetaCalls:PerOrganizationPerMinute", "20");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IStructuredFormChannel>();
                services.AddScoped<IStructuredFormChannel>(_ => channel);
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            });
        });
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Ejemplos de lógica");
        using var http = client;
        _client = client;
        using (var me = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct))
            if (me!.RootElement.GetProperty("displayName").GetString() is { Length: > 0 } ownerName)
                _recorder.Replace(ownerName, "Ana Ríos");

        var initial = await PostAsync("Alta del formulario antes de mover una pregunta al bloque", LogicForms, LogicForms,
            LogicDraftBody([new { type = "Number", label = "Cantidad", required = false }]), idempotent: true);
        var formId = initial.GetProperty("id").GetGuid();
        await PublishLogicFormAsync(host.Services, formId, "Pedido de materiales · v1");
        var draft = await FormDetailAsync(formId);
        var questions = LogicQuestionsWithAliases();
        var updated = await PutDraftAsync("Guardar preguntas, opciones, cálculos y bloque en una operación", formId, LogicDraft,
            LogicDraftBody(questions, draft.GetProperty("version").GetUInt32()));
        AssertLogicReferences(updated.GetProperty("questions"));
        var copy = await PostAsync("Copiar un formulario con condiciones, cálculos y bloque", LogicForm + "/copies",
            $"{LogicForms}/{formId}/copies", new { name = "Copia del pedido", prefix = "PEDC" }, idempotent: true);
        AssertLogicReferences(copy.GetProperty("questions"));
        var versionId = await PublishLogicFormAsync(host.Services, formId, "Pedido de materiales · v2", recordCheck: true);
        var saved = await GetAsync("Leer la definición con condiciones, cálculos y bloque", LogicForm, $"{LogicForms}/{formId}");
        var recordId = await CaptureLogicExampleAsync(host.Services, clock, tenantId, ownerId, formId, versionId,
            saved.GetProperty("questions"));
        await RecordLogicReadsAsync(formId, recordId, saved.GetProperty("questions"));

        var forty = questions.Concat(Enumerable.Range(1, 34).Select(index => (object)new
        {
            type = "ShortText",
            label = $"Nota {index}",
            required = false,
        })).ToArray();
        var max = await PostAsync("Alta con 40 preguntas además del bloque", LogicForms, LogicForms,
            new { name = "Pedido completo", prefix = "MAX", audience = "Employees", questions = forty }, idempotent: true);
        Assert.Equal(41, max.GetProperty("questions").GetArrayLength());
        AssertLogicReferences(max.GetProperty("questions"));
        await RecordLogicDraftErrorsAsync(formId, saved.GetProperty("version").GetUInt32());
        await RecordLogicIssueExamplesAsync(host.Services, channel);
        var boundary = await FormRecordItemExportTests.SeedAsync(factory, host, "Ejemplo del tope de filas", boundary: true);
        using var boundaryClient = boundary.Client;
        using var tooManyRows = await boundaryClient.PostAsJsonAsync(boundary.Export, new { }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, tooManyRows.StatusCode);
        AssertContractCode(await _recorder.RecordAsync("Excel que superaría el tope de filas por ítem", "POST",
            LogicRecords + "/export", tooManyRows, Ct), FormRecordExportErrors.TooManyRowsCode);
    }

    private static object LogicDraftBody(object[] questions, uint? version = null) =>
        new { name = "Pedido de materiales", prefix = "PED", audience = "Employees", submitLabel = "Enviar", questions, version };

    private static object[] LogicQuestionsWithAliases()
    {
        var gate = Guid.NewGuid();
        var yes = Guid.NewGuid();
        var block = Guid.NewGuid();
        var units = Guid.NewGuid();
        var price = Guid.NewGuid();
        return
        [
            new { type = "Choice", label = "Estado", required = true, clientFieldId = gate,
                options = new[] { new { label = "Mostrar", clientChoiceId = yes }, new { label = "Omitir", clientChoiceId = Guid.NewGuid() } } },
            new { type = "ShortText", label = "Nota", required = false,
                visibleIf = new[] { new { fieldId = gate, @operator = "in", values = new[] { yes.ToString("D") } } } },
            new { type = "Rows", label = "Productos", required = false, clientFieldId = block, rows = new { minRows = 0, maxRows = 3 } },
            new { type = "Number", label = "Cantidad", required = false, rowsOf = block, clientFieldId = units, decimals = 3 },
            new { type = "ShortText", label = "Producto", required = false, rowsOf = block },
            new { type = "Calculation", label = "Importe", required = false, rowsOf = block, clientFieldId = price,
                calculation = new { tokens = new[] { new { kind = "question", fieldId = units } }, currency = "ARS", decimals = 2 } },
            new { type = "Calculation", label = "Total", required = false,
                calculation = new { tokens = new[] { new { kind = "rowSum", fieldId = price } }, currency = "ARS", decimals = 2 } },
        ];
    }

    private static void AssertLogicReferences(JsonElement questions)
    {
        var condition = questions[1].GetProperty("visibleIf")[0];
        Assert.Equal(LogicField(questions, 0), condition.GetProperty("fieldId").GetGuid());
        Assert.Equal(questions[0].GetProperty("options")[0].GetProperty("choiceId").GetGuid(),
            condition.GetProperty("values")[0].GetGuid());
        Assert.Equal(LogicField(questions, 2), questions[3].GetProperty("rowsOf").GetGuid());
        Assert.Equal(LogicField(questions, 5), questions[6].GetProperty("calculation").GetProperty("tokens")[0].GetProperty("fieldId").GetGuid());
    }

    private async Task<Guid> PublishLogicFormAsync(IServiceProvider services, Guid formId,
        string label, bool recordCheck = false)
    {
        var checkUrl = $"{LogicForms}/{formId}/publication-checks";
        var checkedForm = await PostEmptyAsync(null, LogicChecks, checkUrl);
        var contentHash = checkedForm.GetProperty("contentHash").GetString()!;
        _recorder.Replace(contentHash, new string(recordCheck ? 'b' : 'a', 64));
        if (recordCheck)
        {
            var check = await PostEmptyAsync("Comprobar condiciones y una pregunta que pasa al bloque", LogicChecks, checkUrl);
            Assert.Contains(check.GetProperty("changes").EnumerateArray(), change =>
                change.GetProperty("kind").GetString() == "movedToBlock");
            Assert.True(check.GetProperty("componentCount").GetInt32() > 0);
        }
        var publicationId = await StartSilentPublicationAsync(formId, contentHash);
        await FormPublicationsTests.RunPublicationAsync(services, publicationId);
        await GetAsync(label, LogicPublications + "/{publicationId}", $"{LogicForms}/{formId}/publications/{publicationId}");
        var current = await FormDetailAsync(formId);
        var active = current.GetProperty("activeVersion");
        return active.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CaptureLogicExampleAsync(IServiceProvider services, ControllableClock clock,
        Guid tenantId, Guid ownerId, Guid formId, Guid versionId, JsonElement questions)
    {
        clock.Freeze(new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero));
        try
        {
            await using var scope = services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            var choice = questions[0].GetProperty("options")[1].GetProperty("choiceId").GetGuid();
            var capture = new StructuredRecordCapture($"whatsapp:{Guid.NewGuid():D}", formId, versionId,
                StructuredRecipient.Member(ownerId), clock.GetUtcNow().UtcDateTime,
                [new StructuredCapturedValue(LogicField(questions, 0), Choices: [new StructuredChosenOption(choice, "Omitir")])], "es-AR")
            {
                Rows = new StructuredCapturedRows(LogicField(questions, 2),
                    [[new StructuredCapturedValue(LogicField(questions, 3), Number: 12.245m),
                        new StructuredCapturedValue(LogicField(questions, 4), Text: "Motor")], []]),
            };
            var saved = await scope.ServiceProvider.GetRequiredService<IStructuredRecordSink>().CaptureAsync(capture, Ct);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
            return saved.Value.RecordId;
        }
        finally
        {
            clock.Unfreeze();
        }
    }

    private async Task RecordLogicReadsAsync(Guid formId, Guid recordId, JsonElement questions)
    {
        var url = $"{LogicForms}/{formId}/records";
        var columns = await GetAsync("Columnas con preguntas dentro del bloque", LogicRecords + "/columns", url + "/columns");
        Assert.Contains(columns.GetProperty("columns").EnumerateArray(), column =>
            column.TryGetProperty("questions", out var children) && children.GetArrayLength() == 3);
        var itemFilters = new
        {
            conditions = new object[]
            {
                new { fieldId = LogicField(questions, 3), @operator = "gte", values = new[] { "10" } },
                new { fieldId = LogicField(questions, 4), @operator = "contains", values = new[] { "Motor" } },
                new { fieldId = LogicField(questions, 1), @operator = "notShown" },
            },
        };
        var page = await PostAsync("Planilla con dos condiciones en el mismo ítem y una pregunta oculta",
            LogicRecords + "/search", url + "/search", new { filters = itemFilters, sort = "field", sortFieldId = LogicField(questions, 6) });
        var values = Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("values");
        Assert.Equal("hidden", values.GetProperty(LogicField(questions, 1).ToString("D")).GetProperty("kind").GetString());
        Assert.Equal("money", values.GetProperty(LogicField(questions, 6).ToString("D")).GetProperty("kind").GetString());
        var detail = await GetAsync("Respuesta con monto, bloque e ítem sin valores", LogicRecords + "/{recordId}", $"{url}/{recordId}");
        var rows = detail.GetProperty("values").GetProperty(LogicField(questions, 2).ToString("D")).GetProperty("rows");
        Assert.Equal(2, rows.GetArrayLength());
        Assert.All(rows[1].GetProperty("values").EnumerateObject(), entry => Assert.Equal(JsonValueKind.Null, entry.Value.ValueKind));
        var dashboard = await PostAsync("Tablero con monto por moneda", LogicRecords + "/dashboard", url + "/dashboard", new
        {
            filters = new
            {
                itemFilters.conditions,
                received = new
                {
                    fromUtc = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc),
                    toUtc = new DateTime(2026, 12, 4, 3, 0, 0, DateTimeKind.Utc),
                },
            },
            period = "Day",
        });
        Assert.Contains(dashboard.GetProperty("numbers").EnumerateArray(), card =>
            card.TryGetProperty("currency", out var currency) && currency.GetString() == "ARS");
        using var excel = await _client.PostAsJsonAsync(url + "/export", new { filters = itemFilters, rowsPer = "item" }, Ct);
        Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
    }

    private async Task RecordLogicDraftErrorsAsync(Guid formId, uint version)
    {
        var errors = new (string Caption, string Code, object Question)[]
        {
            ("condición con una referencia ajena", FormDraftErrors.ConditionInvalidCode, new
            {
                type = "ShortText", label = "Nota", required = false,
                visibleIf = new[] { new { fieldId = Guid.NewGuid(), @operator = "answered", values = Array.Empty<string>() } },
            }),
            ("fórmula con una referencia ajena", FormDraftErrors.FormulaInvalidCode, new
            {
                type = "Calculation", label = "Total", required = false,
                calculation = new { tokens = new[] { new { kind = "question", fieldId = Guid.NewGuid() } }, decimals = 2 },
            }),
            ("mínimo de ítems mayor al máximo", FormDraftErrors.RowsInvalidCode,
                new { type = "Rows", label = "Productos", required = false, rows = new { minRows = 2, maxRows = 1 } }),
        };
        foreach (var (caption, code, question) in errors)
        {
            var created = await PostAsync("Alta con " + caption, LogicForms, LogicForms, LogicDraftBody([question]), idempotent: true);
            var saved = await PutDraftAsync("Guardar con " + caption, formId, LogicDraft, LogicDraftBody([question], version));
            AssertContractCode(created, code);
            AssertContractCode(saved, code);
        }
    }

    private async Task RecordLogicIssueExamplesAsync(IServiceProvider services, FormPublicationsTests.FakeFormChannel channel)
    {
        var block = Guid.NewGuid();
        var earlier = Guid.NewGuid();
        await RecordLogicCheckIssueAsync("Bloque vacío", "VAC", FormDraftErrors.RowsEmptyCode,
            [new { type = "Rows", label = "Productos", required = false, rows = new { minRows = 0, maxRows = 3 } }]);
        await RecordLogicCheckIssueAsync("Condición que no admite WhatsApp", "CON", WhatsAppErrors.FlowConditionNotSupportedCode,
            [new { type = "Number", label = "Cantidad", required = false, clientFieldId = earlier },
                new { type = "ShortText", label = "Nota", required = false,
                    visibleIf = new[] { new { fieldId = earlier, @operator = "gte", values = new[] { "2" } } } }]);
        await RecordLogicCheckIssueAsync("Mínimo fuera del límite de WhatsApp", "MIN", WhatsAppErrors.FlowRowsMinimumOverLimitCode,
            [new { type = "Rows", label = "Productos", required = true, clientFieldId = block, rows = new { minRows = 11, maxRows = 12 } },
                new { type = "ShortText", label = "Producto", required = false, rowsOf = block }]);

        var limitForm = await CreateLogicExampleAsync("Máximo por encima del límite", "LIM",
            [new { type = "Rows", label = "Productos", required = false, clientFieldId = block, rows = new { minRows = 0, maxRows = 12 } },
                new { type = "ShortText", label = "Producto", required = false, rowsOf = block }]);
        var limit = await RecordLogicCheckAsync(limitForm, "Aviso de máximo de ítems de WhatsApp", 'f');
        Assert.Contains(limit.GetProperty("warnings").EnumerateArray(), entry => entry.GetProperty("code").GetString() == "RowsOverLimit");

        var rejection = await CreateLogicExampleAsync("Rechazo sin ubicación", "REJ",
            [new { type = "ShortText", label = "Nota", required = true }]);
        channel.NextPublish = _ => new(StructuredPublicationState.Failed, false, null, WhatsAppErrors.FlowValidationUnlocatedCode,
            [new StructuredFormIssue(null, null, null, "channel", WhatsAppErrors.FlowValidationUnlocatedCode)]);
        var check = await PostEmptyAsync(null, LogicChecks, $"{LogicForms}/{rejection}/publication-checks");
        var publication = await StartSilentPublicationAsync(rejection, check.GetProperty("contentHash").GetString()!);
        await FormPublicationsTests.RunPublicationAsync(services, publication);
        var rejected = await GetAsync("WhatsApp rechazó el Flow sin indicar una pregunta", LogicPublications + "/{publicationId}",
            $"{LogicForms}/{rejection}/publications/{publication}");
        Assert.Equal(WhatsAppErrors.FlowValidationUnlocatedCode, rejected.GetProperty("errorCode").GetString());
    }

    private async Task RecordLogicCheckIssueAsync(string name, string prefix, string code, object[] questions)
    {
        var id = await CreateLogicExampleAsync(name, prefix, questions);
        var fixedHash = prefix switch { "VAC" => 'c', "CON" => 'd', _ => 'e' };
        var checkedForm = await RecordLogicCheckAsync(id, name, fixedHash);
        Assert.Contains(checkedForm.GetProperty("issues").EnumerateArray(), issue => issue.GetProperty("code").GetString() == code);
    }

    private async Task<Guid> CreateLogicExampleAsync(string name, string prefix, object[] questions)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, LogicForms)
        {
            Content = JsonContent.Create(new { name, prefix, audience = "Employees", submitLabel = "Enviar", questions }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await _client.SendAsync(request, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> RecordLogicCheckAsync(Guid id, string label, char fixedHash)
    {
        var url = $"{LogicForms}/{id}/publication-checks";
        var check = await PostEmptyAsync(null, LogicChecks, url);
        _recorder.Replace(check.GetProperty("contentHash").GetString()!, new string(char.ToLowerInvariant(fixedHash), 64));
        return await PostEmptyAsync(label, LogicChecks, url);
    }

    private static void AssertContractCode(JsonElement response, string expected)
    {
        var code = response.GetProperty("code").GetString();
        Assert.True(code == expected || code == "Validation.Failed" && response.TryGetProperty("errors", out _), response.ToString());
    }

    private static Guid LogicField(JsonElement questions, int position) => questions[position].GetProperty("fieldId").GetGuid();
}
