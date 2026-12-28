using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Consultas constantes de las rutas de carga, aprobación, historial, documentos y temas de Formularios (KAN-720).</summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormWorkQueryCountTests(ApiFactory factory)
{
    private const int Volume = FormQueryCountStage.Volume;

    [Fact]
    [ConstantQueryRoute("GET /api/organization/forms/entry")]
    [ConstantQueryRoute("GET /api/organization/forms/missing")]
    [ConstantQueryRoute("GET /api/organization/forms/overview")]
    [ConstantQueryRoute("GET /api/organization/forms/pending")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/approvals")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/own-records/{recordId}/history")]
    [ConstantQueryRoute("GET /api/organization/forms/{id}/records/{recordId}/history")]
    [ConstantQueryRoute("POST /api/organization/forms/documents/search")]
    [ConstantQueryRoute("POST /api/organization/forms/{id}/own-records/search")]
    [ConstantQueryRoute("POST /api/organization/forms/{id}/own-records/facet-options")]
    [ConstantQueryRoute("POST /api/organization/forms/{id}/records/facet-options")]
    public async Task Work_routes_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var stage = await FormQueryCountStage.OpenAsync(factory, "Consultas de trabajo");
        await FormsTestData.EnableAsync(stage.Host, stage.TenantId, "assistant");
        var members = await stage.MembersAsync(Volume, "Persona", ct);
        var userIds = members.Select(member => member.UserId).ToArray();
        var ownerMemberId = await stage.OwnerMemberIdAsync(ct);
        var seeded = await SeedAsync(stage, userIds, ownerMemberId, ct);
        await stage.AddDocumentsAsync(userIds, seeded.Big, seeded.CompanyIds, ct);

        const string forms = FormsTestData.Forms;
        // Desde un enlace a la primera versión, la última página también se acota a esa respuesta.
        stage.Recorder.Take();
        await ConstantQueryCount.GetPageAsync(stage.Client,
            $"{forms}/{seeded.History.Id:D}/own-records/{seeded.OriginalRecordId:D}/history?page=2", 100, ct, rows: Volume - 100);
        var lastPage = stage.Recorder.Take();
        Assert.NotEmpty(lastPage);
        Assert.Empty(GrowingTablePaging.Offenses(lastPage.Select(command => command.Sql), stage.Recorder.GrowingTables));

        await stage.AssertGetAsync("GET /api/organization/forms/entry", $"{forms}/entry", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/missing", $"{forms}/missing", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/overview", $"{forms}/overview", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/pending", $"{forms}/pending", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/approvals", $"{forms}/{seeded.Big.Id:D}/approvals", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/own-records/{recordId}/history",
            $"{forms}/{seeded.History.Id:D}/own-records/{seeded.CurrentRecordId:D}/history", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/{id}/records/{recordId}/history",
            $"{forms}/{seeded.History.Id:D}/records/{seeded.CurrentRecordId:D}/history", ct);
        await stage.AssertPostAsync("POST /api/organization/forms/documents/search", $"{forms}/documents/search",
            size => new { pageSize = size }, ct);
        await stage.AssertPostAsync("POST /api/organization/forms/{id}/own-records/search",
            $"{forms}/{seeded.Big.Id:D}/own-records/search", size => new { pageSize = size }, ct);
        await stage.AssertPostAsync("POST /api/organization/forms/{id}/own-records/facet-options",
            $"{forms}/{seeded.Big.Id:D}/own-records/facet-options",
            size => new { dimension = $"field:{seeded.Big.FieldId:D}", pageSize = size }, ct);
        await stage.AssertPostAsync("POST /api/organization/forms/{id}/records/facet-options",
            $"{forms}/{seeded.Big.Id:D}/records/facet-options", size => new { dimension = "respondent", pageSize = size }, ct);
    }

    private static async Task<Seeded> SeedAsync(FormQueryCountStage stage, Guid[] userIds, Guid ownerMemberId, CancellationToken ct)
    {
        FormQueryForm? big = null, history = null;
        var original = Guid.Empty;
        var current = Guid.Empty;
        var companyIds = new Guid[Volume];
        await stage.SaveAsync((db, _, _) =>
        {
            var at = FormQueryCountStage.StartUtc;
            var role = Role.Create("Aprobadores", null, RoleScope.Organization, null, [Permissions.Forms.ApprovalsDecide]).Value;
            db.Add(role);
            db.Add(RoleAssignment.Assign(ownerMemberId, role.Id, role.Scope, null, null).Value);
            for (var index = 0; index < Volume; index++)
            {
                var company = Company.Create($"Empresa {index:D3}", null, "America/Argentina/Buenos_Aires").Value;
                db.Add(company);
                companyIds[index] = company.Id;

                var topic = new FormMissingTopic($"Tema {index:D3}", "Falta un formulario", at);
                topic.RecordQuestion(addsPerson: true, at);
                // Cada tema lo revisó otra persona, así nombrar a quien revisó se nota si va de a una.
                Assert.True(topic.Review(userIds[index], at).IsSuccess);
                db.Add(topic);
            }

            var (catalog, items) = FormQueryCountStage.AddCatalog(db, "Sectores", Volume);
            big = FormQueryCountStage.Publish(db, "Respuestas", "RES", stage.OwnerId, FormQueryCountStage.ChoiceQuestion(catalog.Id));
            for (var index = 0; index < Volume; index++)
            {
                // Una pendiente de cada persona (aprobaciones y quién cargó) y una propia con su opción (las rutas «mías»).
                var theirs = FormQueryCountStage.AddRecord(db, big, userIds[index], index);
                db.Add(Choice(theirs, big, catalog.Id, items[index]));
                RequestApproval(db, big, theirs, role.Id);
                var mine = FormQueryCountStage.AddRecord(db, big, stage.OwnerId, Volume + index);
                db.Add(Choice(mine, big, catalog.Id, items[index]));

                // Un formulario por fila de «cargar», «resumen» y «pendientes», con respuestas propias y una por aprobar.
                var queue = FormQueryCountStage.Publish(db, $"Cola {index:D3}", $"C{index:D3}", stage.OwnerId,
                    FormQueryCountStage.TextQuestion());
                FormQueryCountStage.AddRecord(db, queue, stage.OwnerId, index);
                RequestApproval(db, queue, FormQueryCountStage.AddRecord(db, queue, stage.OwnerId, index + 1), role.Id);
            }

            history = FormQueryCountStage.Publish(db, "Historial", "HIS", stage.OwnerId, FormQueryCountStage.TextQuestion());
            var record = FormQueryCountStage.AddRecord(db, history, stage.OwnerId, 0);
            original = record.Id;
            for (var index = 1; index < Volume; index++)
            {
                var correctedAt = at.AddHours(1).AddMinutes(index);
                record.Supersede(correctedAt);
                record = record.CreateCorrection(history.Version.Id, $"web:{Guid.CreateVersion7():D}", "Corrección",
                    userIds[index], correctedAt);
                db.Add(record);
            }

            current = record.Id;
            return Task.CompletedTask;
        }, ct);
        return new Seeded(big!, history!, original, current, companyIds);
    }

    private static FormRecordValue Choice(FormRecord record, FormQueryForm form, Guid catalogId, FormCatalogItem item) =>
        FormRecordValue.ForChoice(record.Id, form.FieldId, FormQuestionType.Choice, 0, item.Id, item.Text, catalogId, item.Code);

    private static void RequestApproval(ApplicationDbContext db, FormQueryForm form, FormRecord record,
        Guid roleId)
    {
        record.RequestApproval();
        db.Add(FormApprovalTask.Create(form.Id, record.Id, roleId, record.SubmittedAtUtc, submitterMayDecide: true,
            rejectReasonRequired: false));
    }

    private sealed record Seeded(FormQueryForm Big, FormQueryForm History, Guid OriginalRecordId, Guid CurrentRecordId, Guid[] CompanyIds);
}
