using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormDocumentRecordTests
{
    private const string DocumentDetail = DocumentCollection + "/{id}";

    [Fact]
    public async Task Document_review_and_lifecycle_responses_are_recorded_from_http()
    {
        var contract = new ContractExampleRecorder("forms-document-decisions.json");
        var access = new InboxAccess();
        var origin = new DocumentReviewOrigin();
        using var host = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(access);
            services.RemoveAll<IStructuredDocumentOriginGuard>().AddSingleton<IStructuredDocumentOriginGuard>(origin);
        }));
        var (browser, tenantId, reviewerId) = await FormsTestData.BusinessAsync(Factory, host, "Decisiones de documentos");
        using var client = browser;
        await FormsTestData.EnableAsync(Factory, tenantId, "assistant");
        var form = await SeedFormAsync(tenantId, reviewerId);
        var missing = Guid.NewGuid();
        var document = await SeedDocumentAsync(tenantId, reviewerId, form, 'A', "Acta de visita", null, reusableReading: true);
        var withoutReading = await SeedDocumentAsync(tenantId, reviewerId, form, 'B', "Revisar antes de pasar", null);
        origin.Current = new(Guid.NewGuid(), document.ConversationId, document.SourceMessageId, document.FileId,
            document.CompanyId, StructuredRecipient.Member(reviewerId));

        foreach (var suffix in new[] { "", "/content" })
        {
            using var response = await client.GetAsync($"{DocumentCollection}/{missing:D}{suffix}", Ct);
            await CaptureDocumentResultAsync(contract, "Documento no encontrado", "GET", DocumentDetail + suffix,
                response, HttpStatusCode.NotFound, "Forms.Document.NotFound");
        }

        var decisions = new (string Suffix, string Name)[]
        {
            ("", "Guardar correcciones"),
            ("/reading", "Volver a leer"),
            ("/discard", "Descartar"),
            ("/reopen", "Reabrir"),
            ("/record", "Pasar a respuesta"),
        };
        foreach (var (suffix, name) in decisions)
        {
            await ActAsync(missing, suffix, document.Version, $"{name} un documento inexistente",
                HttpStatusCode.NotFound, "Forms.Document.NotFound");
            access.Allowed = false;
            await ActAsync(document.Id, suffix, document.Version, $"{name} sin acceso a la bandeja",
                HttpStatusCode.Forbidden, "Forms.Document.InboxForbidden");
            access.Allowed = true;
            await ActAsync(document.Id, suffix, unchecked(document.Version + 1), $"{name} con una versión vieja",
                HttpStatusCode.Conflict, "General.ConcurrencyConflict");
        }

        await ActAsync(withoutReading.Id, "/reading", withoutReading.Version, "Volver a leer sin lectura previa",
            HttpStatusCode.Conflict, "Forms.Document.ReadingUnavailable");
        await ActAsync(document.Id, "/reopen", document.Version, "Reabrir un documento que sigue propuesto",
            HttpStatusCode.Conflict, "Forms.Document.NotDiscarded");
        var limits = FormDocumentLimits.Defaults;
        var receivedUtc = Factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime
            .AddDays(-limits.ProposedExpiryDays - limits.DiscardedRetentionDays);
        var expired = await SeedDocumentAsync(tenantId, reviewerId, form, 'C', "Acta vencida", null, receivedUtc: receivedUtc);
        await ActAsync(expired.Id, "/reopen", expired.Version, "Reabrir un documento fuera del plazo de conservación",
            HttpStatusCode.Conflict, "Forms.Document.AlreadyResolved");
        using (var empty = await client.PutAsJsonAsync($"{DocumentCollection}/{document.Id:D}",
            new { document.Version, values = new Dictionary<Guid, string>() }, Ct))
            await CaptureDocumentResultAsync(contract, "Guardar correcciones sin valores", "PUT", DocumentDetail,
                empty, HttpStatusCode.BadRequest, "Forms.Entry.AnswersInvalid");
        var saved = await ActAsync(document.Id, "", document.Version, "Guardar una corrección",
            HttpStatusCode.OK);
        var discarded = await ActAsync(document.Id, "/discard", saved.GetProperty("version").GetUInt32(),
            "Descartar un documento propuesto", HttpStatusCode.OK);
        var discardedVersion = discarded.GetProperty("version").GetUInt32();
        foreach (var (suffix, name) in decisions.Where(item => item.Suffix != "/reopen"))
            await ActAsync(document.Id, suffix, discardedVersion, $"{name} un documento descartado",
                HttpStatusCode.Conflict, "Forms.Document.AlreadyResolved");

        var reopened = await ActAsync(document.Id, "/reopen", discardedVersion, "Reabrir un documento descartado",
            HttpStatusCode.OK);
        await ActAsync(document.Id, "/reading", reopened.GetProperty("version").GetUInt32(),
            "Encolar una nueva lectura de un documento propuesto", HttpStatusCode.OK);
        contract.Publish();

        async Task<JsonElement> ActAsync(Guid id, string suffix, uint version, string name, HttpStatusCode expected,
            string? code = null)
        {
            var path = $"{DocumentCollection}/{id:D}{suffix}";
            var method = suffix.Length == 0 ? "PUT" : "POST";
            using var response = suffix switch
            {
                "" => await client.PutAsJsonAsync(path, new { version, values = new Dictionary<Guid, string> { [form.FieldId] = "Nota revisada" } }, Ct),
                "/reading" => await client.PostAsJsonAsync(path, new { version, formId = form.DefinitionId }, Ct),
                "/record" => await FormsTestData.PostIdempotentAsync(client, path, new { version }),
                _ => await client.PostAsJsonAsync(path, new { version }, Ct),
            };
            return await CaptureDocumentResultAsync(contract, name, method, DocumentDetail + suffix, response, expected, code);
        }
    }

    private static async Task<JsonElement> CaptureDocumentResultAsync(ContractExampleRecorder contract, string name, string method,
        string path, HttpResponseMessage response, HttpStatusCode expected, string? code)
    {
        Assert.True(expected == response.StatusCode, $"{name}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        var body = await contract.RecordAsync(name, method, path, response, Ct);
        if (code is not null) Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    private sealed class DocumentReviewOrigin : IStructuredDocumentOriginGuard
    {
        internal StructuredDocumentOrigin? Current { get; set; }

        public Task<bool> IsCurrentAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
            Task.FromResult(Current == origin);

        public Task<Guid?> FindCaptureChannelAsync(Guid conversationId, Guid? companyId, StructuredRecipient sender, CancellationToken ct) =>
            Task.FromResult<Guid?>(Current is { } origin && origin.ConversationId == conversationId
                && origin.CompanyId == companyId && origin.Sender == sender ? origin.ChannelId : null);
    }
}
