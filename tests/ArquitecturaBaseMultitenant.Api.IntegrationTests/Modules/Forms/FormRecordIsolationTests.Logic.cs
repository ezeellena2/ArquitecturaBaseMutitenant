using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task Capture_keeps_empty_items_calculates_stored_amounts_discards_hidden_values_and_replays_by_contents()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Captura de condiciones e ítems");
        using var ownedClient = client;
        var gateAlias = Guid.NewGuid();
        var blockAlias = Guid.NewGuid();
        var quantityAlias = Guid.NewGuid();
        var amountAlias = Guid.NewGuid();
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(client, tenantId, ownerId,
            "Pedido de materiales", "PED", FormAudience.Both,
            [
                new { type = "YesNo", label = "¿Mostrás detalle?", required = true, clientFieldId = gateAlias },
                new { type = "ShortText", label = "Detalle", required = true,
                    visibleIf = new[] { new { fieldId = gateAlias, @operator = "in", values = new[] { "true" } } } },
                new { type = "Rows", label = "Productos", required = false, clientFieldId = blockAlias, rows = new { minRows = 0, maxRows = 3 } },
                new { type = "Number", label = "Cantidad", required = false, clientFieldId = quantityAlias, rowsOf = blockAlias, decimals = 3 },
                new { type = "Calculation", label = "Importe", required = false, clientFieldId = amountAlias, rowsOf = blockAlias,
                    calculation = new { currency = "USD", decimals = 2, tokens = new[] { new { kind = "question", fieldId = quantityAlias } } } },
                new { type = "Calculation", label = "Total", required = false,
                    calculation = new { currency = "USD", decimals = 2, tokens = new[] { new { kind = "rowSum", fieldId = amountAlias } } } },
            ]);

        var fieldIds = questions.Select(question => question.GetProperty("fieldId").GetGuid()).ToArray();
        var capture = new StructuredRecordCapture($"whatsapp:{Guid.NewGuid():D}", formId, versionId, StructuredRecipient.Member(ownerId),
            new DateTime(2026, 12, 3, 19, 0, 0, DateTimeKind.Utc),
            [new StructuredCapturedValue(fieldIds[0], Bool: false), new StructuredCapturedValue(fieldIds[1], Text: "No se guarda")], "es-AR")
        {
            InvalidFieldIds = new HashSet<Guid> { fieldIds[1] },
            Rows = new StructuredCapturedRows(fieldIds[2], [[], [new StructuredCapturedValue(fieldIds[3], Number: 2.205m)]]),
        };

        var invalid = await CaptureInScopeAsync(tenantId, capture with
        {
            Rows = new StructuredCapturedRows(fieldIds[2], [[new StructuredCapturedValue(fieldIds[5], Number: 10)]]),
        });
        Assert.Equal(FormRecordErrors.RowsInvalidCode, invalid.Error.Code);
        var received = await CaptureInScopeAsync(tenantId, capture);
        Assert.True(received.IsSuccess, received.IsFailure ? received.Error.Code : null);
        Assert.Equal(1, received.Value.Number);

        var retry = await CaptureInScopeAsync(tenantId, capture with
        {
            Values = [new StructuredCapturedValue(fieldIds[0], Bool: false)],
            InvalidFieldIds = new HashSet<Guid>(),
        });
        Assert.True(retry.IsSuccess);
        Assert.Equal(received.Value.RecordId, retry.Value.RecordId);
        var differing = await CaptureInScopeAsync(tenantId, capture with
        {
            Rows = new StructuredCapturedRows(fieldIds[2], [[], [new StructuredCapturedValue(fieldIds[3], Number: 2.215m)]]),
        });
        Assert.Equal(FormRecordErrors.ReplayConflictCode, differing.Error.Code);
        var sameValuesWithoutRows = await CaptureInScopeAsync(tenantId, capture with { Rows = null });
        Assert.Equal(FormRecordErrors.ReplayConflictCode, sameValuesWithoutRows.Error.Code);

        var second = await CaptureInScopeAsync(tenantId, capture with { SourceKey = $"whatsapp:{Guid.NewGuid():D}", Rows = null });
        Assert.True(second.IsSuccess);
        Assert.Equal(2, second.Value.Number);

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var recordId = received.Value.RecordId;
        Assert.Equal([fieldIds[1]], await db.Set<FormRecord>().Where(row => row.Id == recordId)
            .Select(row => row.HiddenFieldIds).SingleAsync(Ct));
        var values = await db.Set<FormRecordValue>().Where(value => value.RecordId == recordId).ToArrayAsync(Ct);
        Assert.DoesNotContain(values, value => value.FieldId == fieldIds[1]);
        Assert.Equal(2m, Assert.Single(values, value => value.Type == FormQuestionType.Rows).NumberValue);
        var total = Assert.Single(values, value => value.FieldId == fieldIds[5]);
        Assert.Equal((2.20m, "USD"), (total.NumberValue!.Value, total.Currency));

        var items = await db.Set<FormRecordRowValue>().Where(item => item.RecordId == recordId).ToArrayAsync(Ct);
        Assert.Equal(2, items.Length);
        Assert.All(items, item => Assert.Equal(1, item.RowPosition));
        var amount = Assert.Single(items, item => item.Type == FormQuestionType.Calculation);
        Assert.Equal((2.20m, "USD"), (amount.NumberValue!.Value, amount.Currency));
        Assert.False(await db.Set<FormRecordValue>().AnyAsync(value => value.RecordId == second.Value.RecordId
            && value.Type == FormQuestionType.Rows, Ct));
    }
}
