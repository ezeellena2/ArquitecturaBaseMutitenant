using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task Correcting_an_own_response_keeps_its_number_and_file_and_replays_without_another_revision()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Corrección de respuesta propia");
        using var owner = client;
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId,
            "Visita", "COR", FormAudience.Employees,
            [new { type = "ShortText", label = "Nota", required = true },
                new { type = "Photo", label = "Entrada", required = true, photoSource = "CameraOrGallery", minFiles = 1, maxFiles = 2 }]);
        var note = questions[0].GetProperty("fieldId").GetGuid();
        var photo = questions[1].GetProperty("fieldId").GetGuid();
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsRead, Permissions.Forms.RecordsCreate);
        using var stranger = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        using var entry = await SendEntryAsync(respondent, formId, versionId, Guid.CreateVersion7(),
            new[] { new { fieldId = note, value = "Nota inicial" } }, (photo, ContractExamplePhoto.Create(), "entrada.png"));
        Assert.Equal(HttpStatusCode.Created, entry.StatusCode);
        var original = await entry.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = original.GetProperty("recordId").GetGuid();
        var path = $"{FormsTestData.Forms}/{formId:D}";
        var organizationRecord = $"{path}/records/{id:D}";
        var personalRecord = $"{path}/own-records/{id:D}";
        var detail = await respondent.GetFromJsonAsync<JsonElement>(organizationRecord, Ct);
        Assert.True(detail.GetProperty("canCorrect").GetBoolean());
        var prepared = await respondent.GetFromJsonAsync<JsonElement>($"{personalRecord}/correction", Ct);
        Assert.Equal(versionId, prepared.GetProperty("versionId").GetGuid());
        Assert.Equal("Nota inicial", prepared.GetProperty("answers").GetProperty(note.ToString("D")).GetProperty("text").GetString());
        var fileId = Assert.Single(prepared.GetProperty("files").EnumerateArray()).GetProperty("id").GetGuid();
        var recordVersion = prepared.GetProperty("version").GetUInt32();
        using (var wrongScope = await SendCorrectionAsync(respondent, organizationRecord, versionId, recordVersion, Guid.CreateVersion7(), note, fileId))
            Assert.Equal(HttpStatusCode.Forbidden, wrongScope.StatusCode);
        using (var missing = await SendCorrectionAsync(stranger, personalRecord, versionId, recordVersion, Guid.CreateVersion7(), note, fileId))
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using (var invalidFile = await SendCorrectionAsync(respondent, personalRecord, versionId, recordVersion, Guid.CreateVersion7(), note, Guid.NewGuid()))
            Assert.Equal(HttpStatusCode.BadRequest, invalidFile.StatusCode);
        using (var stale = await SendCorrectionAsync(respondent, personalRecord, versionId, recordVersion + 1, Guid.CreateVersion7(), note, fileId))
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var key = Guid.CreateVersion7();
        using var corrected = await SendCorrectionAsync(respondent, personalRecord, versionId, recordVersion, key, note, fileId);
        Assert.Equal(HttpStatusCode.OK, corrected.StatusCode);
        var receipt = await corrected.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var correctedId = receipt.GetProperty("recordId").GetGuid();
        Assert.NotEqual(id, correctedId);
        Assert.Equal(original.GetProperty("displayNumber").GetString(), receipt.GetProperty("displayNumber").GetString());
        Assert.Equal(original.GetProperty("submittedAtUtc").GetDateTime(), receipt.GetProperty("submittedAtUtc").GetDateTime());
        using var replay = await SendCorrectionAsync(respondent, personalRecord, versionId, recordVersion, key, note, fileId);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(receipt.GetRawText(), (await replay.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetRawText());
        using (var changed = await SendCorrectionAsync(respondent, personalRecord, versionId, recordVersion, key, note, Guid.NewGuid()))
            Assert.Equal(HttpStatusCode.UnprocessableEntity, changed.StatusCode);
        var previous = await respondent.GetFromJsonAsync<JsonElement>(organizationRecord, Ct);
        Assert.Equal("Superseded", previous.GetProperty("state").GetString());
        Assert.Equal(correctedId, previous.GetProperty("supersededBy").GetGuid());
        var current = await respondent.GetFromJsonAsync<JsonElement>($"{path}/own-records/{correctedId:D}/correction", Ct);
        Assert.Equal(fileId, Assert.Single(current.GetProperty("files").EnumerateArray()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task An_organization_corrector_can_replace_an_approved_response_after_deactivation()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Corrección de una respuesta aprobada");
        using var owner = client;
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId,
            "Visita", "CPA", FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = true }]);
        var note = questions[0].GetProperty("fieldId").GetGuid();
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        using var submitted = await SendEntryAsync(respondent, formId, versionId, Guid.CreateVersion7(),
            new[] { new { fieldId = note, value = "Nota inicial" } });
        Assert.Equal(HttpStatusCode.Created, submitted.StatusCode);
        var originalId = (await submitted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("recordId").GetGuid();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var setup = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var original = await db.Set<FormRecord>().SingleAsync(row => row.Id == originalId, ct);
            original.RequestApproval();
            original.ResolveApproval(approved: true);
            var state = await db.Set<FormDefinitionState>().SingleAsync(row => row.DefinitionId == formId, ct);
            return state.Deactivate(ownerId, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(setup.IsSuccess);

        var path = $"{FormsTestData.Forms}/{formId:D}";
        var own = $"{path}/own-records/{originalId:D}";
        using (var forbidden = await respondent.GetAsync($"{own}/correction", Ct))
            Assert.Equal(HttpStatusCode.Conflict, forbidden.StatusCode);
        var record = $"{path}/records/{originalId:D}";
        var prepared = await owner.GetFromJsonAsync<JsonElement>($"{record}/correction", Ct);
        using var success = await SendCorrectionAsync(owner, record, versionId, prepared.GetProperty("version").GetUInt32(),
            Guid.CreateVersion7(), note, keepFileId: null);
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        var replacementId = (await success.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("recordId").GetGuid();
        // Como la anulación, la corrección queda en la auditoría de la organización.
        using (var audit = new HttpRequestMessage(HttpMethod.Get, "/api/organization/audit?period=all"))
        {
            audit.Headers.AcceptLanguage.ParseAdd("es-AR");
            using var audited = await owner.SendAsync(audit, Ct);
            audited.EnsureSuccessStatusCode();
            var entries = await audited.Content.ReadFromJsonAsync<JsonElement>(Ct);
            var entry = Assert.Single(entries.GetProperty("items").EnumerateArray(),
                row => row.GetProperty("entityType").GetString() == nameof(FormRecord));
            Assert.Equal("Corrigió una respuesta", entry.GetProperty("actionText").GetString());
            Assert.Equal("una respuesta", entry.GetProperty("entityText").GetString());
        }
        var rows = await db.Set<FormRecord>().AsNoTracking().Where(row => row.DefinitionId == formId).ToArrayAsync(Ct);
        var replacement = Assert.Single(rows, row => row.Id == replacementId);
        var previous = Assert.Single(rows, row => row.Id == originalId);
        Assert.Equal(previous.RespondentUserId, replacement.RespondentUserId);
        Assert.Equal(previous.RespondentCompanyIds, replacement.RespondentCompanyIds);
        Assert.Equal(previous.Channel, replacement.Channel);
        Assert.Equal(previous.Number, replacement.Number);
        Assert.Equal(FormRecordState.Received, replacement.State);
        Assert.Equal(1, await db.Set<FormDefinitionState>().Where(state => state.DefinitionId == formId).Select(state => state.LastRecordNumber).SingleAsync(Ct));
    }

    [Fact]
    public async Task Blank_items_are_shown_in_the_detail_and_survive_a_correction()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Corrección con ítems en blanco");
        using var owner = client;
        var blockAlias = Guid.NewGuid();
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId,
            "Pedido", "CIB", FormAudience.Employees,
            [
                new { type = "ShortText", label = "Nota", required = true },
                new { type = "Rows", label = "Productos", required = false, clientFieldId = blockAlias, rows = new { minRows = 0, maxRows = 3 } },
                new { type = "Number", label = "Cantidad", required = false, rowsOf = blockAlias, decimals = 0 },
                new { type = "ShortText", label = "Detalle", required = false, rowsOf = blockAlias },
            ]);
        var ids = questions.Select(question => question.GetProperty("fieldId").GetGuid()).ToArray();
        object[] Answers(string note, object[][] rows) => [new { fieldId = ids[0], value = note }, new { fieldId = ids[1], rows }];
        using var submitted = await SendEntryAsync(owner, formId, versionId, Guid.CreateVersion7(), Answers("Nota inicial", [[], []]));
        Assert.True(submitted.StatusCode == HttpStatusCode.Created, await submitted.Content.ReadAsStringAsync(Ct));
        var id = (await submitted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("recordId").GetGuid();

        var path = $"{FormsTestData.Forms}/{formId:D}/records";
        await AssertBlankDetailAsync(id);
        var prepared = await owner.GetFromJsonAsync<JsonElement>($"{path}/{id:D}/correction", Ct);
        AssertBlankRows(prepared.GetProperty("rows"));

        // Se corrige la nota y vuelven los ítems tal como los entregó la preparación, igual que hace la pantalla.
        object[][] kept = [.. prepared.GetProperty("rows").EnumerateArray().Select(_ => Array.Empty<object>())];
        using var form = new MultipartFormDataContent
        {
            { new StringContent(versionId.ToString("D")), "versionId" },
            { new StringContent(prepared.GetProperty("version").GetRawText()), "version" },
            { new StringContent(JsonSerializer.Serialize(Answers("Nota corregida", kept))), "answers" },
            { new StringContent("Era necesario completar la nota"), "reason" },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{path}/{id:D}/corrections") { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.CreateVersion7().ToString("D"));
        using var corrected = await owner.SendAsync(request, Ct);
        Assert.True(corrected.StatusCode == HttpStatusCode.OK, await corrected.Content.ReadAsStringAsync(Ct));
        await AssertBlankDetailAsync((await corrected.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("recordId").GetGuid());

        async Task AssertBlankDetailAsync(Guid recordId)
        {
            var detail = await owner.GetFromJsonAsync<JsonElement>($"{path}/{recordId:D}", Ct);
            var block = detail.GetProperty("values").GetProperty(ids[1].ToString("D"));
            Assert.Equal(2, block.GetProperty("count").GetInt32());
            AssertBlankRows(block.GetProperty("rows"));
        }

        void AssertBlankRows(JsonElement rows)
        {
            Assert.Equal([0, 1], rows.EnumerateArray().Select(row => row.GetProperty("position").GetInt32()));
            Assert.All(rows.EnumerateArray(), row =>
            {
                Assert.Equal(JsonValueKind.Null, row.GetProperty("values").GetProperty(ids[2].ToString("D")).ValueKind);
                Assert.Equal(JsonValueKind.Null, row.GetProperty("values").GetProperty(ids[3].ToString("D")).ValueKind);
            });
        }
    }

    private static async Task<HttpResponseMessage> SendCorrectionAsync(HttpClient client, string recordPath, Guid versionId,
        uint version, Guid key, Guid questionId, Guid? keepFileId)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(versionId.ToString("D")), "versionId" },
            { new StringContent(version.ToString(System.Globalization.CultureInfo.InvariantCulture)), "version" },
            { new StringContent(JsonSerializer.Serialize(new[] { new { fieldId = questionId, value = "Nota corregida" } })), "answers" },
            { new StringContent("Era necesario completar la nota"), "reason" },
        };
        if (keepFileId is { } kept) form.Add(new StringContent(kept.ToString("D")), "keepFileIds[]");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{recordPath}/corrections") { Content = form };
        request.Headers.Add("Idempotency-Key", key.ToString("D"));
        return await client.SendAsync(request, Ct);
    }
}
