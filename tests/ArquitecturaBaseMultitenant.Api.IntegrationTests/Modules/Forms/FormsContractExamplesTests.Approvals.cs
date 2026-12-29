using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormsContractExamplesTests
{
    private async Task RecordApprovalExamplesAsync()
    {
        const string FormsRoot = FormsTestData.Forms;
        const string Pending = FormsRoot + "/pending";
        const string Queue = FormsRoot + "/{id}/approvals";
        const string Detail = Queue + "/{taskId}";
        const string Continuation = Detail + "/continuation";
        const string Decision = FormsRoot + "/{id}/records/{recordId}/decision";
        var fixtures = await FormsTestData.BusinessAsync(factory, "Aprobaciones de visitas");
        using var owner = fixtures.Client;
        using var approver = FormsTestData.Client(factory);
        var member = await AccountJourney.RegisterAsync(factory, approver, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, fixtures.TenantId, member.UserId, Ct);
        using var anotherRole = await FormsTestData.MemberAsync(factory, fixtures.TenantId, Permissions.Forms.ApprovalsDecide);

        var date = new DateTime(2026, 11, 27, 15, 0, 0, DateTimeKind.Utc);
        var (formId, _, records) = await FormsTestData.SeedPublishedFormAsync(factory, fixtures.TenantId, fixtures.OwnerId,
            "Visita a cliente", "APR", 2, date);
        await SeedApprovalExamplesAsync(factory, fixtures.TenantId, fixtures.OwnerId, memberId, formId, records, date);
        await AccountJourney.AuthorizeAsync(approver, "business", Ct, fixtures.TenantId);

        var home = await ReadAsync("Formularios por aprobar", Pending, Pending + "?search=Visita", HttpStatusCode.OK);
        Assert.Equal(2, Assert.Single(home.GetProperty("items").EnumerateArray()).GetProperty("pending").GetInt32());
        await ReadAsync("Buscar aprobaciones con página inválida", Pending, Pending + "?page=0",
            HttpStatusCode.BadRequest, "Validation.Failed");

        var queueUrl = $"{FormsRoot}/{formId:D}/approvals";
        var queue = await ReadAsync("Cola por aprobar sin ver los datos de la respuesta", Queue, queueUrl, HttpStatusCode.OK);
        var tasks = queue.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("taskId").GetGuid()).ToArray();
        Assert.Equal(2, tasks.Length);
        await ReadAsync("Cola con página inválida", Queue, queueUrl + "?page=0", HttpStatusCode.BadRequest, "Validation.Failed");
        await ReadAsync("Cola en un formulario que no existe", Queue, $"{FormsRoot}/{Guid.NewGuid():D}/approvals",
            HttpStatusCode.NotFound, FormApprovalErrors.NotFound.Code);

        var taskUrl = $"{queueUrl}/{tasks[0]:D}";
        var task = await ReadAsync("Detalle de una tarea por aprobar", Detail, taskUrl, HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, task.GetProperty("respondent").ValueKind);
        var review = task.GetProperty("recordId").GetGuid();
        var version = task.GetProperty("version").GetUInt32();
        var missing = $"{queueUrl}/{Guid.NewGuid():D}";
        await ReadAsync("Tarea que no existe", Detail, missing, HttpStatusCode.NotFound, FormApprovalErrors.NotFound.Code);
        await ReadAsync("Siguiente tarea por aprobar", Continuation, taskUrl + "/continuation?direction=next&limit=1", HttpStatusCode.OK);
        await ReadAsync("Continuación con dirección inválida", Continuation, taskUrl + "/continuation?direction=primero",
            HttpStatusCode.BadRequest, "Validation.Failed");
        await ReadAsync("Continuación desde una tarea que no existe", Continuation, missing + "/continuation",
            HttpStatusCode.NotFound, FormApprovalErrors.NotFound.Code);

        await DecideAsync("Aprobación sin decisión", approver, review, new { version }, HttpStatusCode.BadRequest, "Validation.Failed");
        await DecideAsync("Aprobación con decisión de tipo inválido", approver, review, new { decision = false, version },
            HttpStatusCode.BadRequest, "Request.Invalid");
        await DecideAsync("Decidir una respuesta que no existe", approver, Guid.NewGuid(), new { decision = "Approve", version },
            HttpStatusCode.NotFound, FormApprovalErrors.NotFound.Code);
        await DecideAsync("Decidir una respuesta propia", owner, review, new { decision = "Approve", version },
            HttpStatusCode.Forbidden, FormApprovalErrors.OwnRecord.Code);
        await DecideAsync("Decidir sin el rol de la tarea", anotherRole, review, new { decision = "Approve", version },
            HttpStatusCode.Forbidden, FormApprovalErrors.RoleRequired.Code);
        await DecideAsync("Decidir con una versión vieja", approver, review, new { decision = "Approve", version = version + 1 },
            HttpStatusCode.Conflict, "General.ConcurrencyConflict");
        await DecideAsync("Rechazar sin el motivo obligatorio", approver, review, new { decision = "Reject", version },
            HttpStatusCode.BadRequest, FormApprovalErrors.ReasonRequired.Code);
        await DecideAsync("Rechazar con un motivo demasiado largo", approver, review,
            new { decision = "Reject", version, reason = new string('a', FormApprovalTask.MaxReasonLength + 1) },
            HttpStatusCode.BadRequest, "Validation.Failed");
        var approved = await DecideAsync("Aprobar una respuesta", approver, review, new { decision = "Approve", version }, HttpStatusCode.OK);
        Assert.Equal("Approved", approved.GetProperty("state").GetString());
        await DecideAsync("Decidir una tarea ya resuelta", approver, review, new { decision = "Approve", version },
            HttpStatusCode.Conflict, FormApprovalErrors.AlreadyDecided.Code);

        var second = await ReadAsync("Tarea que todavía espera una decisión", Detail, $"{queueUrl}/{tasks[1]:D}", HttpStatusCode.OK);
        var rejected = await DecideAsync("Rechazar una respuesta con un motivo", approver, second.GetProperty("recordId").GetGuid(),
            new { decision = "Reject", version = second.GetProperty("version").GetUInt32(), reason = "Revisá la observación de la visita." },
            HttpStatusCode.OK);
        Assert.Equal("Rejected", rejected.GetProperty("state").GetString());
        var empty = await ReadAsync("Cola de aprobaciones vacía", Queue, queueUrl, HttpStatusCode.OK);
        Assert.Empty(empty.GetProperty("items").EnumerateArray());

        async Task<JsonElement> ReadAsync(string name, string route, string url, HttpStatusCode status, string? code = null)
        {
            using var response = await approver.GetAsync(url, Ct);
            return await RecordApprovalResponseAsync(name, "GET", route, response, status, code);
        }

        async Task<JsonElement> DecideAsync(string name, HttpClient actor, Guid recordId, object body, HttpStatusCode status, string? code = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{FormsRoot}/{formId:D}/records/{recordId:D}/decision")
            {
                Content = JsonContent.Create(body),
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var response = await actor.SendAsync(request, Ct);
            return await RecordApprovalResponseAsync(name, "POST", Decision, response, status, code);
        }
    }

    private async Task<JsonElement> RecordApprovalResponseAsync(string name, string method, string path,
        HttpResponseMessage response, HttpStatusCode status, string? code)
    {
        var body = await _recorder.RecordAsync(name, method, path, response, Ct);
        Assert.True(status == response.StatusCode, $"{name}: {(int)response.StatusCode} {body}");
        if (code is not null) Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    internal static async Task SeedApprovalExamplesAsync(ApiFactory host, Guid tenantId, Guid ownerId, Guid memberId, Guid formId,
        IReadOnlyCollection<Guid> recordIds, DateTime date)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var ownerMemberId = await db.Set<Member>().Where(member => member.UserId == ownerId).Select(member => member.Id).SingleAsync(ct);
            var role = Role.Create("Supervisor de visitas", null, RoleScope.Organization, null, [Permissions.Forms.ApprovalsDecide]).Value;
            db.AddRange(role, RoleAssignment.Assign(ownerMemberId, role.Id, RoleScope.Organization, null, null).Value,
                RoleAssignment.Assign(memberId, role.Id, RoleScope.Organization, null, null).Value);
            var records = await db.Set<FormRecord>().Where(record => recordIds.Contains(record.Id)).OrderBy(record => record.Number).ToArrayAsync(ct);
            foreach (var record in records)
            {
                record.RequestApproval();
                db.Add(FormApprovalTask.Create(formId, record.Id, role.Id, date.AddMinutes(record.Number),
                    submitterMayDecide: false, rejectReasonRequired: true));
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }
}
