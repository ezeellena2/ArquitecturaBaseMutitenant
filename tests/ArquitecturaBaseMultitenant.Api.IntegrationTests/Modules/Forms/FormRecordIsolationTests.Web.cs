using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task Web_capture_shares_the_sequence_seals_companies_and_uses_server_time_and_a_key_scoped_to_the_member()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Carga desde la web");
        using var ownedClient = client;
        using var secondClient = FormsTestData.Client(factory);
        var second = await AccountJourney.RegisterAsync(factory, secondClient, Ct);
        var secondMember = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, second.UserId, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, secondMember, Permissions.Forms.RecordsCreate);
        var companyId = await OrganizationJourney.CreateCompanyAsync(client, "Estancia Vieja", Ct);
        var (formId, versionId, questions) = await CreateAndActivateFormAsync(client, tenantId, ownerId,
            "Visita técnica", "VST", FormAudience.Both, [new { type = "ShortText", label = "Nota", required = true }]);
        var field = questions[0].GetProperty("fieldId").GetGuid();
        var receivedUtc = new DateTime(2026, 12, 3, 19, 0, 0, DateTimeKind.Utc);
        var issuedUtc = receivedUtc.AddDays(1);
        var idempotencyKey = Guid.CreateVersion7();
        var capture = new StructuredRecordCapture($"whatsapp:{Guid.CreateVersion7():D}", formId, versionId,
            StructuredRecipient.Member(ownerId), receivedUtc, [new StructuredCapturedValue(field, Text: "Revisado")]);

        var external = await CaptureInScopeAsync(tenantId, capture);
        Assert.Equal(1, external.Value.Number);

        var first = await WriteWebInScopeAsync(tenantId, capture, idempotencyKey, issuedUtc);
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);
        var retry = await WriteWebInScopeAsync(tenantId, capture, idempotencyKey, issuedUtc.AddHours(1));
        Assert.Equal(first.Value.Snapshot.RecordId, retry.Value.Snapshot.RecordId);
        var byAnotherMember = await WriteWebInScopeAsync(tenantId, capture with { Respondent = StructuredRecipient.Member(second.UserId) },
            idempotencyKey, issuedUtc);
        Assert.NotEqual(first.Value.Snapshot.RecordId, byAnotherMember.Value.Snapshot.RecordId);
        var unauthorized = await WriteWebInScopeAsync(tenantId, capture with { Respondent = StructuredRecipient.Member(Guid.NewGuid()) },
            idempotencyKey, issuedUtc);
        Assert.Equal(FormRecordErrors.NotAllowedCode, unauthorized.Error.Code);

        using var deactivated = await client.PostAsync($"{FormsTestData.Forms}/{formId}/deactivation", content: null, Ct);
        deactivated.EnsureSuccessStatusCode();
        var closed = await WriteWebInScopeAsync(tenantId, capture, Guid.CreateVersion7(), issuedUtc);
        Assert.Equal(FormEntryErrors.Deactivated.Code, closed.Error.Code);
        var prior = await WriteWebInScopeAsync(tenantId, capture, idempotencyKey, issuedUtc.AddHours(2));
        Assert.Equal(first.Value.Snapshot.RecordId, prior.Value.Snapshot.RecordId);
        var historical = await CaptureInScopeAsync(tenantId, capture with { SourceKey = $"whatsapp:{Guid.CreateVersion7():D}" });
        Assert.Equal(4, historical.Value.Number);

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var stored = await db.Set<FormRecord>().AsNoTracking().Where(record => record.DefinitionId == formId)
            .OrderBy(record => record.Number).ToArrayAsync(Ct);
        Assert.Collection(stored,
            whatsApp => Assert.Equal((1, "whatsapp", receivedUtc), (whatsApp.Number, whatsApp.Channel, whatsApp.SubmittedAtUtc)),
            web =>
            {
                Assert.Equal((2, "web", issuedUtc), (web.Number, web.Channel, web.SubmittedAtUtc));
                Assert.Equal($"web:{ownerId:N}:{idempotencyKey:N}", web.SourceKey);
                Assert.Equal(ownerId, web.RespondentUserId);
                Assert.Contains(companyId, web.RespondentCompanyIds);
            },
            other => Assert.Equal((3, $"web:{second.UserId:N}:{idempotencyKey:N}", second.UserId),
                (other.Number, other.SourceKey, other.RespondentUserId!.Value)),
            whatsApp => Assert.Equal((4, "whatsapp", receivedUtc), (whatsApp.Number, whatsApp.Channel, whatsApp.SubmittedAtUtc)));
    }

    private async Task<Result<FormRecordWriteOutcome>> WriteWebInScopeAsync(Guid tenantId, StructuredRecordCapture capture,
        Guid key, DateTime nowUtc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var writer = scope.ServiceProvider.GetRequiredService<FormRecordWriter>();
        return await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
            ct => writer.WriteAsync(new FormRecordWriteRequest(capture, key), nowUtc, ct), CommitPolicy.OnSuccess, Ct);
    }
}
