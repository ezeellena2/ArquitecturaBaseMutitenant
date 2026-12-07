using System.Net;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E17 · revisión: copiar y borrar toman la fila de estado del formulario, la misma que guardar el borrador y capturar una respuesta
/// (concurrencia.md, lista de control 8). Cada prueba tiene esa fila en otra transacción, como una publicación que todavía no
/// confirmó, y suelta a los dos actores en el orden en que llegaron: Postgres les da la fila en ese orden, así cada una dice qué gana.
/// </summary>
public sealed partial class FormLifecycleTests
{
    [Fact]
    public async Task Two_copies_with_the_same_prefix_at_once_wait_for_the_original_and_the_second_finds_the_prefix_taken()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Copias a la vez");
        var (original, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas", "VIS", 0, StartUtc);

        var (first, second) = await RaceOnStateAsync(tenantId, original,
            () => FormsTestData.PostIdempotentAsync(client, $"{FormsTestData.Forms}/{original}/copies", new { name = "Visitas A", prefix = "VIS2" }),
            () => FormsTestData.PostIdempotentAsync(client, $"{FormsTestData.Forms}/{original}/copies", new { name = "Visitas B", prefix = "VIS2" }));

        using (first)
        using (second)
        {
            Assert.Equal("Visitas A", (await ReadAsync(first, HttpStatusCode.Created)).GetProperty("name").GetString());
            Assert.Equal(FormDefinitionErrors.PrefixTakenCode, (await ReadAsync(second, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        }

        Assert.Equal(1, await ReadInTenantAsync(tenantId, db => db.Set<FormDefinition>().CountAsync(row => row.Prefix == "VIS2", Ct)));
    }

    [Fact]
    public async Task A_copy_that_waits_for_a_draft_save_copies_the_saved_draft()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Copia y borrador");
        var (original, fieldId, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas", "VIS", 0, StartUtc);
        var version = await VersionOfAsync(client, original);

        var (saved, copied) = await RaceOnStateAsync(tenantId, original,
            () => SaveDraftAsync(client, original, fieldId, "Nombre y apellido", version),
            () => FormsTestData.PostIdempotentAsync(client, $"{FormsTestData.Forms}/{original}/copies", new { name = "Visitas 2", prefix = "VIS2" }));

        using (saved)
        using (copied)
        {
            await ReadAsync(saved, HttpStatusCode.OK);
            var copyId = (await ReadAsync(copied, HttpStatusCode.Created)).GetProperty("id").GetGuid();
            using var detail = await client.GetAsync($"{FormsTestData.Forms}/{copyId}", Ct);
            var question = Assert.Single((await ReadAsync(detail, HttpStatusCode.OK)).GetProperty("questions").EnumerateArray());
            Assert.Equal("Nombre y apellido", question.GetProperty("label").GetString());
            Assert.Equal(fieldId, question.GetProperty("fieldId").GetGuid());
        }
    }

    [Fact]
    public async Task A_deletion_that_wins_the_state_row_leaves_the_draft_save_with_not_found()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Borrar antes de guardar");
        var (formId, fieldId, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas", "VIS", 0, StartUtc);
        var version = await VersionOfAsync(client, formId);

        var (deleted, saved) = await RaceOnStateAsync(tenantId, formId,
            () => DeleteFormAsync(client, formId, version),
            () => SaveDraftAsync(client, formId, fieldId, "Nombre y apellido", version));

        using (deleted)
        using (saved)
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.Equal(FormDefinitionErrors.NotFoundCode, (await ReadAsync(saved, HttpStatusCode.NotFound)).GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task A_draft_save_that_wins_the_state_row_leaves_the_deletion_with_a_concurrency_conflict()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Guardar antes de borrar");
        var (formId, fieldId, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas", "VIS", 0, StartUtc);
        var version = await VersionOfAsync(client, formId);

        var (saved, deleted) = await RaceOnStateAsync(tenantId, formId,
            () => SaveDraftAsync(client, formId, fieldId, "Nombre y apellido", version),
            () => DeleteFormAsync(client, formId, version));

        using (saved)
        using (deleted)
        {
            await ReadAsync(saved, HttpStatusCode.OK);
            Assert.Equal("General.ConcurrencyConflict", (await ReadAsync(deleted, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        }

        using var still = await client.GetAsync($"{FormsTestData.Forms}/{formId}", Ct);
        await ReadAsync(still, HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_response_captured_while_the_form_is_deleted_is_refused_with_not_found_and_issues_no_number()
    {
        // La captura ya leyó el formulario y espera la fila de estado que tiene el borrado: lo vuelve a mirar bajo ese bloqueo.
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Borrar mientras se captura");
        var (formId, fieldId, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas", "VIS", 0, StartUtc);
        var versionId = await ActiveVersionIdAsync(tenantId, formId);
        var version = await VersionOfAsync(client, formId);

        var (deleted, captured) = await RaceOnStateAsync(tenantId, formId,
            () => DeleteFormAsync(client, formId, version),
            () => CaptureAsync(tenantId, formId, versionId, ownerId, fieldId));

        using (deleted)
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        Assert.True(captured.IsFailure);
        Assert.Equal(FormDefinitionErrors.NotFoundCode, captured.Error.Code);
        Assert.Equal(0, (await StateAsync(tenantId, formId)).LastRecordNumber);
        Assert.Equal(0, await ReadInTenantAsync(tenantId, db => db.Set<FormRecord>()
            .CountAsync(row => row.DefinitionId == formId, Ct)));
    }

    [Fact]
    public async Task A_capture_that_wins_the_state_row_leaves_the_deletion_with_records()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Capturar antes de borrar");
        var (formId, fieldId, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas", "VIS", 0, StartUtc);
        var versionId = await ActiveVersionIdAsync(tenantId, formId);
        var version = await VersionOfAsync(client, formId);

        var (captured, deleted) = await RaceOnStateAsync(tenantId, formId,
            () => CaptureAsync(tenantId, formId, versionId, ownerId, fieldId),
            () => DeleteFormAsync(client, formId, version));

        Assert.True(captured.IsSuccess, captured.IsFailure ? captured.Error.Code : null);
        Assert.Equal(1, captured.Value.Number);
        using (deleted)
        {
            Assert.Equal(FormDefinitionErrors.HasRecordsCode, (await ReadAsync(deleted, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        }
    }

    /// <summary>
    /// Toma la fila de estado del formulario, lanza <paramref name="first"/>, espera a que llegue al bloqueo, lanza
    /// <paramref name="second"/> y espera a los dos antes de soltarla: el primero en llegar la toma primero.
    /// </summary>
    private async Task<(TFirst First, TSecond Second)> RaceOnStateAsync<TFirst, TSecond>(Guid tenantId, Guid formId,
        Func<Task<TFirst>> first, Func<Task<TSecond>> second)
    {
        var (connection, transaction) = await FormsTestData.HoldFormStateAsync(factory, tenantId, formId);
        Task<TFirst> one;
        Task<TSecond> other;
        await using (connection)
        await using (transaction)
        {
            one = first();
            await FormsTestData.WaitForFormStateWaiterAsync(factory);
            other = second();
            await FormsTestData.WaitForFormStateWaiterAsync(factory, count: 2);
            await transaction.RollbackAsync(Ct);
        }

        return (await one, await other);
    }

    private static Task<HttpResponseMessage> SaveDraftAsync(HttpClient client, Guid formId, Guid fieldId, string label, uint version) =>
        client.PutAsJsonAsync($"{FormsTestData.Forms}/{formId}/draft", new
        {
            name = "Visitas",
            prefix = "VIS",
            audience = "Both",
            submitLabel = "Enviar",
            questions = new object[] { new { fieldId, type = "ShortText", label, required = false, maxLength = 80 } },
            titles = Array.Empty<object>(),
            version,
        }, Ct);

    private async Task<Result<StructuredRecordReceipt>> CaptureAsync(Guid tenantId, Guid formId, Guid versionId, Guid ownerId, Guid fieldId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        return await scope.ServiceProvider.GetRequiredService<IStructuredRecordSink>().CaptureAsync(new StructuredRecordCapture(
            $"whatsapp:{Guid.CreateVersion7():D}",
            formId,
            versionId,
            StructuredRecipient.Member(ownerId),
            StartUtc,
            [new StructuredCapturedValue(fieldId, Text: "Ana")],
            "es-AR"), Ct);
    }
}
