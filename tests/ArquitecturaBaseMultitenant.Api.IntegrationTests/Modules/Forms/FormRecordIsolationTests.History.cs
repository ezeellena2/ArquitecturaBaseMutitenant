using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task History_lists_the_current_and_previous_responses_and_own_rejection_never_names_the_decider()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Historial propio");
        using var owner = client;
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId,
            "Visita", "HIS", FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = true }]);
        var note = questions[0].GetProperty("fieldId").GetGuid();
        using var respondent = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        using var stranger = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);
        var id = await SubmitHistoryRecordAsync(respondent, formId, versionId, note);
        var path = $"{FormsTestData.Forms}/{formId:D}";
        var own = $"{path}/own-records/{id:D}";
        var initial = await respondent.GetFromJsonAsync<JsonElement>($"{own}/correction", Ct);
        using var accepted = await SendCorrectionAsync(respondent, own, versionId, initial.GetProperty("version").GetUInt32(),
            Guid.CreateVersion7(), note, keepFileId: null);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var currentId = (await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("recordId").GetGuid();

        var history = await respondent.GetFromJsonAsync<JsonElement>($"{own}/history?page=1&pageSize=10", Ct);
        Assert.Equal(2, history.GetProperty("totalCount").GetInt32());
        Assert.Collection(history.GetProperty("items").EnumerateArray(), current =>
        {
            Assert.Equal(currentId, current.GetProperty("id").GetGuid());
            Assert.Equal("Era necesario completar la nota", current.GetProperty("reason").GetString());
            Assert.False(current.GetProperty("superseded").GetBoolean());
        }, previous =>
        {
            Assert.Equal(id, previous.GetProperty("id").GetGuid());
            Assert.True(previous.GetProperty("superseded").GetBoolean());
        });
        using (var hidden = await stranger.GetAsync($"{own}/history", Ct))
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using (var businessHistory = await owner.GetAsync($"{path}/records/{currentId:D}/history", Ct))
            Assert.Equal(HttpStatusCode.OK, businessHistory.StatusCode);

        var rejection = "Completá el detalle de la visita";
        await SetHistoryApprovalAsync(tenantId, formId, currentId, ownerId, rejection);
        var personal = await respondent.GetFromJsonAsync<JsonElement>($"{path}/own-records/{currentId:D}", Ct);
        var outcome = personal.GetProperty("rejection");
        Assert.Equal(rejection, outcome.GetProperty("reason").GetString());
        Assert.Equal(["reason", "atUtc"], outcome.EnumerateObject().Select(item => item.Name));
        Assert.Equal(id, personal.GetProperty("previousRevisionId").GetGuid());
        Assert.Equal("Era necesario completar la nota", personal.GetProperty("correctionReason").GetString());
        var business = await owner.GetFromJsonAsync<JsonElement>($"{path}/records/{currentId:D}", Ct);
        Assert.False(business.TryGetProperty("rejection", out _));

        await ExtendHistoryAsync(tenantId, currentId, ownerId);
        var firstPage = await respondent.GetFromJsonAsync<JsonElement>($"{own}/history?page=1&pageSize=10", Ct);
        Assert.DoesNotContain(firstPage.GetProperty("items").EnumerateArray(), revision => revision.GetProperty("id").GetGuid() == currentId);
        var previousCorrection = await respondent.GetFromJsonAsync<JsonElement>($"{path}/own-records/{currentId:D}", Ct);
        Assert.Equal(id, previousCorrection.GetProperty("previousRevisionId").GetGuid());
        Assert.Equal("Era necesario completar la nota", previousCorrection.GetProperty("correctionReason").GetString());
    }

    [Fact]
    public async Task Lifecycle_shows_the_global_pending_count_and_workflow_only_to_record_readers()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Aviso de baja con aprobaciones");
        using var owner = client;
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId,
            "Visita", "BAJ", FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = true }]);
        var note = questions[0].GetProperty("fieldId").GetGuid();
        var id = await SubmitHistoryRecordAsync(owner, formId, versionId, note);
        var rejected = await SubmitHistoryRecordAsync(owner, formId, versionId, note);
        await SetHistoryApprovalAsync(tenantId, formId, id, ownerId, rejection: null);
        await SetHistoryApprovalAsync(tenantId, formId, rejected, ownerId, rejection: "Incompleta");
        var route = $"{FormsTestData.Forms}/{formId:D}/lifecycle";
        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read, Permissions.Forms.RecordsRead);
        using var editor = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read, Permissions.Forms.Manage);
        var visible = await reader.GetFromJsonAsync<JsonElement>(route, Ct);
        Assert.Equal(1, visible.GetProperty("pendingApprovals").GetInt32());
        Assert.True(visible.GetProperty("hasWorkflow").GetBoolean());
        var restricted = await editor.GetFromJsonAsync<JsonElement>(route, Ct);
        Assert.False(restricted.TryGetProperty("pendingApprovals", out _));
        Assert.False(restricted.TryGetProperty("hasWorkflow", out _));
    }

    private static async Task<Guid> SubmitHistoryRecordAsync(HttpClient respondent, Guid formId, Guid versionId, Guid note)
    {
        using var submitted = await SendEntryAsync(respondent, formId, versionId, Guid.CreateVersion7(),
            new[] { new { fieldId = note, value = "Una visita" } });
        Assert.Equal(HttpStatusCode.Created, submitted.StatusCode);
        return (await submitted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("recordId").GetGuid();
    }

    private async Task SetHistoryApprovalAsync(Guid tenantId, Guid formId, Guid recordId, Guid actorId, string? rejection)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var record = await db.Set<FormRecord>().SingleAsync(row => row.Id == recordId, ct);
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var task = FormApprovalTask.Create(formId, recordId, Guid.NewGuid(), nowUtc, false, true);
            record.RequestApproval();
            if (rejection is not null)
            {
                task.RecordDecision(false, rejection, actorId, nowUtc);
                record.ResolveApproval(approved: false);
            }
            db.Set<FormApprovalTask>().Add(task);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private async Task ExtendHistoryAsync(Guid tenantId, Guid recordId, Guid actorId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var records = services.GetRequiredService<IFormRecordRepository>();
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var previous = Assert.IsType<FormRecord>(await records.LockAsync(recordId, ct));
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            await records.SupersedeAsync(previous, nowUtc, ct);
            for (var index = 0; index < 11; index++)
            {
                var next = previous.CreateCorrection(previous.VersionId, $"correction:fixture:{Guid.CreateVersion7():N}",
                    "Corrección posterior", actorId, nowUtc);
                if (index < 10) next.Supersede(nowUtc);
                records.Add(next);
                previous = next;
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }
}
