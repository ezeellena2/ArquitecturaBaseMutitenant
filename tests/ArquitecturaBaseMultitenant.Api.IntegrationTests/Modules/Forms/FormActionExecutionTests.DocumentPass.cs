using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormActionExecutionTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Passing_a_document_is_excluded_from_the_approval_unless_the_sealed_rule_allows_it(bool mayDecide, bool hasPeer)
    {
        var (browser, tenantId, senderId) = await FormsTestData.BusinessAsync(factory, "Aprobación desde un documento");
        using var owner = browser;
        using var passer = FormsTestData.Client(factory);
        using var peer = FormsTestData.Client(factory);
        var passerAccount = await AccountJourney.RegisterAsync(factory, passer, Ct);
        var peerAccount = hasPeer ? await AccountJourney.RegisterAsync(factory, peer, Ct) : null;
        var passerMember = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, passerAccount.UserId, Ct);
        var peerMember = peerAccount is null ? (Guid?)null : await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, peerAccount.UserId, Ct);
        var role = await GiveDocumentApprovalRoleAsync(tenantId, passerMember, peerMember);
        await AccountJourney.AuthorizeAsync(passer, "business", Ct, tenantId);
        if (hasPeer) await AccountJourney.AuthorizeAsync(peer, "business", Ct, tenantId);

        var root = factory.Services;
        var capture = await PrepareCaptureAsync(root, tenantId, senderId,
            [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.RequestApproval) { RoleId = role, SubmitterMayDecide = mayDecide }])]);
        var saved = await AsCaptureScopeAsync(root, tenantId,
            services => services.GetRequiredService<IFormRecordService>().CaptureAsync(capture, Ct));
        Assert.True(saved.IsSuccess, saved.Error.Code);
        var recordId = saved.Value.RecordId;
        var documentId = await AttachReviewedDocumentAsync(tenantId, recordId, capture, passerAccount.UserId, senderId);
        var execution = Assert.Single(await ActionsAsync(root, tenantId, recordId));
        var delivered = await DeliverAsync(root, tenantId, new ExecuteFormAction(tenantId, execution.Id));
        Assert.True(delivered.IsSuccess, delivered.Error.Code);

        var approval = await InTenantAsync(root, tenantId, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<FormApprovalTask>().AsNoTracking().SingleOrDefaultAsync(row => row.RecordId == recordId, Ct));
        var formPath = $"{FormsTestData.Forms}/{capture.DefinitionId:D}";
        var recordPath = $"{formPath}/records/{recordId:D}";
        var detail = await ReadDocumentApprovalAsync(passer, recordPath);
        Assert.True(!detail.TryGetProperty("sourceDocument", out var source) || source.ValueKind == JsonValueKind.Null);
        var workflow = await ReadDocumentApprovalAsync(passer, recordPath + "/workflow");
        var line = Assert.Single(workflow.GetProperty("activity").EnumerateArray(), item => item.GetProperty("kind").GetString() == "DocumentPass");
        Assert.True(!line.TryGetProperty("documentId", out var link) || link.ValueKind == JsonValueKind.Null);
        Assert.Equal(documentId, (await InTenantAsync(root, tenantId, services => services.GetRequiredService<IFormDocumentReviewReader>()
            .FindAsync(documentId, Ct)))!.Id);

        var selfQueue = (await ReadDocumentApprovalAsync(passer, formPath + "/approvals")).GetProperty("items");
        Assert.Equal(mayDecide ? 1 : 0, selfQueue.GetArrayLength());
        var pendingForms = (await ReadDocumentApprovalAsync(passer, FormsTestData.Forms + "/pending")).GetProperty("items");
        Assert.Equal(mayDecide ? 1 : 0, pendingForms.GetArrayLength());
        if (!mayDecide && !hasPeer)
        {
            Assert.Null(approval);
            Assert.Equal("RoleWithoutMembers", Assert.Single(await ActionsAsync(root, tenantId, recordId)).FailureCode);
            return;
        }

        Assert.NotNull(approval);
        Assert.Equal(passerAccount.UserId, approval.PassedByUserId);
        Assert.Equal(mayDecide, workflow.GetProperty("approval").GetProperty("canDecide").GetBoolean());

        using var self = await FormsTestData.PostIdempotentAsync(passer, recordPath + "/decision",
            new { decision = "Approve", version = approval.Version });
        if (mayDecide)
        {
            Assert.Equal(HttpStatusCode.OK, self.StatusCode);
            return;
        }

        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(FormApprovalErrors.OwnRecord.Code, (await self.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        Assert.Single((await ReadDocumentApprovalAsync(peer, formPath + "/approvals")).GetProperty("items").EnumerateArray());
        using var approved = await FormsTestData.PostIdempotentAsync(peer, recordPath + "/decision", new { decision = "Approve", version = approval.Version });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
    }

    private async Task<Guid> GiveDocumentApprovalRoleAsync(Guid tenantId, Guid passer, Guid? peer)
    {
        var role = Role.Create("Revisión de documentos", null, RoleScope.Organization, null,
            [Permissions.Forms.ApprovalsDecide, Permissions.Forms.RecordsRead]).Value;
        var saved = await InTenantAsync(factory.Services, tenantId, services => services.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                db.Add(role);
                foreach (var member in new[] { passer, peer }.OfType<Guid>())
                    db.Add(RoleAssignment.Assign(member, role.Id, RoleScope.Organization, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(saved.IsSuccess);
        return role.Id;
    }

    private async Task<Guid> AttachReviewedDocumentAsync(Guid tenantId, Guid recordId, StructuredRecordCapture capture,
        Guid reviewer, Guid originalSender)
    {
        var nowUtc = capture.SubmittedAtUtc;
        var sha = new string('A', 64);
        var file = StoredFile.Create(new StoredFileData(FormDocument.FileUse, Guid.NewGuid().ToString("N"),
            null, "visita.pdf", "application/pdf", 16, sha, null, null), nowUtc);
        var document = FormDocument.Receive(file.Id, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, originalSender, null, nowUtc);
        Assert.True(document.BeginRead("[]", nowUtc));
        Assert.True(document.FinishClassified(sha, "{}", [capture.DefinitionId], null, nowUtc));
        var read = document.ChooseReadCandidate(capture.DefinitionId, capture.VersionId, nowUtc);
        Assert.NotNull(read);
        Assert.True(document.FinishExtracted(read.Value, "{}", nowUtc));
        Assert.True(document.MarkConfirmed(recordId, reviewer, nowUtc).IsSuccess);
        var saved = await InTenantAsync(factory.Services, tenantId, services => services.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(async ct =>
            {
                var record = await services.GetRequiredService<IFormRecordRepository>().LockAsync(recordId, ct);
                Assert.NotNull(record);
                record.SealDocumentSource(document.Id);
                services.GetRequiredService<ApplicationDbContext>().AddRange(file, document);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(saved.IsSuccess);
        return document.Id;
    }

    private static async Task<JsonElement> ReadDocumentApprovalAsync(HttpClient client, string route)
    {
        using var response = await client.GetAsync(route, Ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}
