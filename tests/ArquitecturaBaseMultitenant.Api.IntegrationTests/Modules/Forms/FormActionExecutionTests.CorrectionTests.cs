using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormActionExecutionTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Earlier_correctors_follow_the_sealed_rule_on_both_copies(bool mayDecide, bool hasPeer)
    {
        var (client, tenantId, senderId) = await FormsTestData.BusinessAsync(factory, "Correcciones sucesivas");
        using var sender = client;
        await using var replica = factory.WithWebHostBuilder(_ => { });
        using var first = FormsTestData.Client(factory);
        using var last = replica.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var peer = replica.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var role = await AssignCorrectionRoleAsync(tenantId, replica, first, last, hasPeer ? peer : null);
        var root = factory.Services;
        var capture = await PrepareCaptureAsync(root, tenantId, senderId,
            [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.RequestApproval) { RoleId = role, SubmitterMayDecide = mayDecide }])]);
        var form = $"{FormsTestData.Forms}/{capture.DefinitionId:D}";
        var original = await SubmitFromWebAsync(sender, capture);
        var previous = await CorrectForApprovalAsync(first, capture, original, "Ana Pérez");
        var current = await CorrectForApprovalAsync(last, capture, previous, "Ana Pérez Gómez");
        var record = $"{form}/records/{current:D}";
        var execution = Assert.Single(await ActionsAsync(root, tenantId, current));
        await Task.WhenAll(DeliverAsync(root, tenantId, execution.Id), DeliverAsync(replica.Services, tenantId, execution.Id));
        var task = await InTenantAsync(root, tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormApprovalTask>().AsNoTracking().SingleOrDefaultAsync(row => row.RecordId == current, Ct));
        if (!mayDecide && !hasPeer)
        {
            Assert.Equal("RoleWithoutMembers", Assert.Single(await ActionsAsync(root, tenantId, current)).FailureCode);
            Assert.Null(task);
            var activity = (await ReadDocumentApprovalAsync(sender, record + "/workflow")).GetProperty("activity");
            Assert.False(Assert.Single(activity.EnumerateArray(), row => row.GetProperty("kind").GetString() == "Action")
                .GetProperty("canRetry").GetBoolean());
            return;
        }

        Assert.NotNull(task);
        await CheckApprovalVisibilityAsync(first, form, record, mayDecide);
        await CheckApprovalVisibilityAsync(last, form, record, mayDecide);
        if (mayDecide)
        {
            using var allowed = await FormsTestData.PostIdempotentAsync(first, record + "/decision", new { decision = "Approve", version = task.Version });
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
            return;
        }

        await CheckApprovalVisibilityAsync(peer, form, record, true);
        await CheckExcludedDecisionsAsync(first, peer, form, record, task);
    }

    private async Task CheckExcludedDecisionsAsync(HttpClient first, HttpClient peer, string form, string record, FormApprovalTask task)
    {
        using var detail = await first.GetAsync($"{form}/approvals/{task.Id:D}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
        using var next = await first.GetAsync($"{form}/approvals/{task.Id:D}/continuation?direction=next&limit=1", Ct);
        Assert.Equal(HttpStatusCode.NotFound, next.StatusCode);
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, "Otra organización");
        using var foreign = client;
        var url = record + "/decision";
        var approve = new { decision = "Approve", version = task.Version };
        using var outside = await FormsTestData.PostIdempotentAsync(foreign, url, approve);
        Assert.Equal(HttpStatusCode.NotFound, outside.StatusCode);
        using var forbidden = await FormsTestData.PostIdempotentAsync(first, url, approve);
        await AssertOwnRecordAsync(forbidden);
        var key = Guid.NewGuid();
        var rejected = FormsTestData.PostIdempotentAsync(first, url, new { decision = "Reject", version = task.Version, reason = "Revisar" });
        var approved = FormsTestData.PostIdempotentAsync(peer, url, approve, key);
        await Task.WhenAll(rejected, approved);
        using var denial = await rejected;
        using var saved = await approved;
        await AssertOwnRecordAsync(denial);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var replay = await FormsTestData.PostIdempotentAsync(peer, url, approve, key);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Empty((await ReadDocumentApprovalAsync(peer, form + "/approvals")).GetProperty("items").EnumerateArray());

        static async Task AssertOwnRecordAsync(HttpResponseMessage response)
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(FormApprovalErrors.OwnRecord.Code, (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }
    }

    private static async Task CheckApprovalVisibilityAsync(HttpClient user, string form, string record, bool eligible)
    {
        var workflow = await ReadDocumentApprovalAsync(user, record + "/workflow");
        Assert.Equal(eligible, workflow.GetProperty("approval").GetProperty("canDecide").GetBoolean());
        foreach (var path in new[] { form + "/approvals", FormsTestData.Forms + "/pending" })
            Assert.Equal(eligible ? 1 : 0, (await ReadDocumentApprovalAsync(user, path)).GetProperty("items").GetArrayLength());
        var notifications = (await ReadDocumentApprovalAsync(user, "/api/notifications")).GetProperty("items");
        Assert.Equal(eligible, notifications.EnumerateArray().Any(row => row.GetProperty("kind").GetString() == "formApprovals"));
        var groups = (await ReadDocumentApprovalAsync(user, "/api/home")).GetProperty("pendingGroups");
        Assert.Equal(eligible, groups.EnumerateArray().Any(row => row.GetProperty("kind").GetString() == "formApproval"));
    }

    private async Task<Guid> AssignCorrectionRoleAsync(Guid tenantId, WebApplicationFactory<Program> replica,
        HttpClient first, HttpClient last, HttpClient? peer)
    {
        var role = Role.Create("Supervisión", null, RoleScope.Organization, null,
            [Permissions.Forms.ApprovalsDecide, Permissions.Forms.RecordsRead, Permissions.Forms.RecordsCorrect]).Value;
        var clients = new[] { first, last, peer }.OfType<HttpClient>().ToArray();
        var assignments = new List<RoleAssignment>();
        foreach (var client in clients)
        {
            var account = await AccountJourney.RegisterAsync(client == first ? factory : replica, client, Ct);
            var member = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
            assignments.Add(RoleAssignment.Assign(member, role.Id, role.Scope, null, null).Value);
        }
        var saved = await InTenantAsync(factory.Services, tenantId, services => services.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                db.Add(role);
                db.AddRange(assignments);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(saved.IsSuccess);
        foreach (var client in clients) await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return role.Id;
    }

    private static async Task<Guid> CorrectForApprovalAsync(HttpClient user, StructuredRecordCapture capture, Guid id, string text)
    {
        var path = $"{FormsTestData.Forms}/{capture.DefinitionId:D}/records/{id:D}";
        var prepared = await ReadDocumentApprovalAsync(user, path + "/correction");
        var answers = JsonSerializer.Serialize(new[] { new { fieldId = Assert.Single(capture.Values).FieldId, value = text } });
        using var request = new HttpRequestMessage(HttpMethod.Post, path + "/corrections");
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        request.Content = new MultipartFormDataContent
        {
            { new StringContent(capture.VersionId.ToString("D")), "versionId" },
            { new StringContent(prepared.GetProperty("version").GetRawText()), "version" },
            { new StringContent(answers), "answers" },
            { new StringContent("Actualizar nombre"), "reason" },
        };
        using var response = await user.SendAsync(request, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("recordId").GetGuid();
    }
}
