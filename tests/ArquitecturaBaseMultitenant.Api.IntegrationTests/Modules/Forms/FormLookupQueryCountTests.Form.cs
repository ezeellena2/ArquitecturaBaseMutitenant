using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormLookupQueryCountTests
{
    [Fact]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/entry/questions/{fieldId}/options")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/own-records/{recordId}/correction/questions/{fieldId}/options")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/records/{recordId}/correction/questions/{fieldId}/options")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/rules/options/members")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/rules/options/roles")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/rules/options/templates")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/rules/questions/{fieldId}/options")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/rules/revisions")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/suggestions/options/forms")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/suggestions/options/questions/{fieldId}/options")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/suggestions/revisions")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/reading/examples")]
    [ConstantQueryRoute("POST /api/organization/forms/documents/options/senders")]
    public async Task Form_lookups_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var stage = await FormQueryCountStage.OpenAsync(factory, "Consultas del formulario");
        await WhatsAppAttentionJourney.EnableAsync(stage.Host, stage.TenantId, ct);
        var members = await stage.MembersAsync(Volume, "Persona", ct);
        var userIds = members.Select(member => member.UserId).ToArray();
        await SeedApprovedTemplatesAsync(stage, ct);
        var (form, recordId) = await SeedFormAsync(stage, members, ct);
        var documentIds = await stage.AddDocumentsAsync(userIds, form, null, ct);
        await SeedCorrectionsAsync(stage, form, documentIds, userIds, ct);

        var root = $"{FormsTestData.Forms}/{form.Id:D}";
        var field = $"{form.FieldId:D}";
        await AssertEntryOptionsAsync(stage, "GET /api/organization/forms/{id}/entry/questions/{fieldId}/options",
            $"{root}/entry/questions/{field}/options", ct);
        await AssertEntryOptionsAsync(stage, "GET /api/organization/forms/{id}/own-records/{recordId}/correction/questions/{fieldId}/options",
            $"{root}/own-records/{recordId:D}/correction/questions/{field}/options", ct);
        await AssertEntryOptionsAsync(stage, "GET /api/organization/forms/{id}/records/{recordId}/correction/questions/{fieldId}/options",
            $"{root}/records/{recordId:D}/correction/questions/{field}/options", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/rules/options/members", $"{root}/rules/options/members", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/rules/options/roles", $"{root}/rules/options/roles", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/rules/options/templates", $"{root}/rules/options/templates", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/rules/questions/{fieldId}/options",
            $"{root}/rules/questions/{field}/options", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/rules/revisions", $"{root}/rules/revisions", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/suggestions/options/forms",
            $"{root}/suggestions/options/forms", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/suggestions/options/questions/{fieldId}/options",
            $"{root}/suggestions/options/questions/{field}/options", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/suggestions/revisions", $"{root}/suggestions/revisions", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/reading/examples", $"{root}/reading/examples", ct);
        await stage.AssertPostAsync("POST /api/organization/forms/documents/options/senders",
            $"{FormsTestData.Forms}/documents/options/senders", size => new { page = 1, pageSize = size }, ct);
    }

    // Las opciones al cargar tienen un solo tamaño de página (50): la página chica sale de buscar las diez que
    // empiezan con «Opción 00».
    private static async Task AssertEntryOptionsAsync(FormQueryCountStage stage, string route, string path, CancellationToken ct)
    {
        async Task PageAsync(string search, int rows)
        {
            using var response = await stage.Client.GetAsync($"{path}?search={Uri.EscapeDataString(search)}", ct);
            Assert.True(response.IsSuccessStatusCode,
                $"{path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(ct)}");
            using var result = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
            Assert.Equal(rows, result.RootElement.GetProperty("items").GetArrayLength());
        }

        await ConstantQueryCount.AssertAsync(stage.Recorder, route,
            () => PageAsync("Opción 00", ConstantQueryCount.Rows), () => PageAsync("Opción", FormEntryOptionsRequest.Size));
    }

    // El formulario medido (con su catálogo, una respuesta propia y sus revisiones) y uno compatible por fila de «sugerir en».
    private static async Task<(FormQueryForm Form, Guid RecordId)> SeedFormAsync(FormQueryCountStage stage,
        (Guid MemberId, Guid UserId)[] members, CancellationToken ct)
    {
        FormQueryForm? form = null;
        var recordId = Guid.Empty;
        await stage.SaveAsync((db, _, _) =>
        {
            var (catalog, _) = FormQueryCountStage.AddCatalog(db, "Sectores", Volume);
            form = FormQueryCountStage.Publish(db, "Medido", "MED", stage.OwnerId, FormQueryCountStage.ChoiceQuestion(catalog.Id));
            recordId = FormQueryCountStage.AddRecord(db, form, stage.OwnerId, 0).Id;
            for (var index = 0; index < members.Length; index++)
            {
                FormQueryCountStage.Publish(db, $"Destino {index:D3}", $"D{index:D3}", stage.OwnerId,
                    FormQueryCountStage.TextQuestion());
                var role = Role.Create($"Rol {index:D3}", null, RoleScope.Organization, null, [Permissions.Forms.Read]).Value;
                db.Add(role);
                db.Add(RoleAssignment.Assign(members[index].MemberId, role.Id, role.Scope, null, null).Value);

                // Cada revisión es de otra persona, así nombrar a sus autores se nota si va de a uno.
                var at = FormQueryCountStage.StartUtc.AddMinutes(index);
                db.Add(FormRuleSet.Seal(form.Id, index + 1, [], members[index].UserId, at));
                db.Add(FormSuggestionSet.Seal(form.Id, index + 1, "[]", "[]", members[index].UserId, at));
            }

            return Task.CompletedTask;
        }, ct);
        return (form!, recordId);
    }

    private static Task SeedCorrectionsAsync(FormQueryCountStage stage, FormQueryForm form, Guid[] documentIds, Guid[] userIds,
        CancellationToken ct) => stage.SaveAsync((db, services, _) =>
        {
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var proposed = JsonSerializer.Serialize(new StructuredCapturedValue(form.FieldId, Text: "antes"), JsonSerializerOptions.Web);
            var confirmed = JsonSerializer.Serialize(new StructuredCapturedValue(form.FieldId, Text: "después"), JsonSerializerOptions.Web);
            for (var index = 0; index < documentIds.Length; index++)
                db.Add(FormDocumentCorrection.Seal(documentIds[index], form.Id, form.FieldId, proposed, confirmed, userIds[index],
                    now.AddMinutes(-index - 1)));
            return Task.CompletedTask;
        }, ct);

    // Un número conectado de la organización y plantillas aprobadas en su cuenta, para «mandar un comprobante».
    private static async Task SeedApprovedTemplatesAsync(FormQueryCountStage stage, CancellationToken ct)
    {
        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        var wabaId = "waba-" + phoneId;
        var at = FormQueryCountStage.StartUtc;
        await using (var scope = stage.Host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var channel = WhatsAppChannel.Connect(stage.TenantId, null, phoneId, wabaId,
                PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, "Comprobantes", false, true,
                WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", at);
            channel.ProtectSecrets(services.GetRequiredService<IWhatsAppTokenProtector>().Protect(channel.Id, "token-medido"), null);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                db.Add(channel);
                db.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, stage.TenantId,
                    "Número de la prueba de consultas", at));
                for (var index = 0; index < Volume; index++)
                {
                    var template = Template(index);
                    var state = WhatsAppTemplateState.CreateIssued(wabaId, template.MetaName, template.MetaLanguage, template.Category, at);
                    state.Apply($"{phoneId}{index:D3}", WhatsAppTemplateStatus.Approved, template.Category, null, at);
                    db.Add(state);
                }

                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        }

        await stage.SaveAsync((db, _, _) =>
        {
            for (var index = 0; index < Volume; index++) db.Add(Template(index));
            return Task.CompletedTask;
        }, ct);
    }

    private static WhatsAppTemplate Template(int index) => WhatsAppTemplate.Create($"Comprobante {index:D3}", "es-AR",
        WhatsAppTemplateCategory.Utility, "Comprobante {{1}} listo", [new WhatsAppTemplateVariable("Número", "VIS-000001")]);
}
