using System.Security.Claims;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormSuggestionWorkflowTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_suggestion_preserves_its_origin_rejects_a_cycle_and_indexes_incoming_links_per_organization()
    {
        var (owner, organization, userId) = await FormsTestData.BusinessAsync(factory, "Sugerencias de service");
        using var client = owner;
        var (foreign, foreignOrganization, foreignUser) = await FormsTestData.BusinessAsync(factory, "Otra organización de sugerencias");
        using var outsider = foreign;
        var now = TimeProvider.System.GetUtcNow().UtcDateTime;
        var (first, from, _) = await FormsTestData.SeedPublishedFormAsync(factory, organization, userId, "Diagnóstico", "DIA", 0, now);
        var (second, to, _) = await FormsTestData.SeedPublishedFormAsync(factory, organization, userId, "Reparación", "REP", 0, now);
        var (third, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, organization, userId, "Comprobante", "COM", 0, now);
        var edge = new FormSuggestion(Guid.CreateVersion7(), second, FormSuggestionMode.Always, [new(from, "contains", ["motor"])], [new(from, to)]);

        await InOrganizationAsync(organization, userId, async services =>
        {
            var editor = services.GetRequiredService<IFormSuggestionService>();
            var saved = await editor.SaveAsync(first, 0, [edge], Ct);
            Assert.True(saved.IsSuccess, saved.Error.Code);
            Assert.Equal(1, saved.Value.Revision);
            Assert.True((await editor.SaveAsync(second, 0, [edge with { Id = Guid.CreateVersion7(), DestinationId = third, Conditions = [], Mappings = [] }], Ct)).IsSuccess);
            var cycle = await editor.SaveAsync(third, 0, [edge with { DestinationId = first, Conditions = [], Mappings = [] }], Ct);
            Assert.Equal("Forms.Suggestions.Invalid", cycle.Error.Code);
            Assert.Equal(edge.Id, Assert.Single((await editor.GetRevisionAsync(first, 1, Ct)).Value.Suggestions).Id);

            var db = services.GetRequiredService<ApplicationDbContext>();
            var states = await db.Set<FormDefinitionState>().AsNoTracking().Where(row => row.DefinitionId == first || row.DefinitionId == second)
                .ToDictionaryAsync(row => row.DefinitionId, row => row.ActiveVersionId!.Value, Ct);
            var records = services.GetRequiredService<IFormRecordService>();
            var initial = await records.CaptureAsync(new($"whatsapp:{Guid.CreateVersion7():D}", first, states[first], StructuredRecipient.Member(userId),
                now, [new(from, Text: "Revisar el motor")]), Ct);
            Assert.True(initial.IsSuccess, initial.Error.Code);
            var offered = Assert.Single(initial.Value.Suggestions);
            Assert.Equal(second, offered.DefinitionId);
            Assert.Equal(new StructuredCapturedValue(to, Text: "Revisar el motor"), Assert.Single(offered.Prefill));

            var following = await records.CaptureAsync(new($"whatsapp:{Guid.CreateVersion7():D}", second, states[second], StructuredRecipient.Member(userId),
                now.AddMinutes(1), [new(to, Text: "Motor reemplazado")])
            { SuggestedByRecordId = initial.Value.RecordId }, Ct);
            Assert.True(following.IsSuccess, following.Error.Code);
            var read = services.GetRequiredService<IFormRecordQueryService>();
            var detail = await read.GetRecordAsync(first, initial.Value.RecordId, Ct);
            var next = Assert.Single(detail.Value.Chain!);
            Assert.Equal(following.Value.RecordId, next.RecordId);
            Assert.Equal(FormRecordChainRelation.Next, next.Relation);
            var secondDetail = await read.GetRecordAsync(second, following.Value.RecordId, Ct);
            Assert.Equal(FormRecordChainRelation.Previous, Assert.Single(secondDetail.Value.Chain!).Relation);

            var forms = services.GetRequiredService<IFormDefinitionService>();
            var unitOfWork = services.GetRequiredService<IUnitOfWork>();
            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var original = await db.Set<FormDefinition>().SingleAsync(form => form.Id == first, token);
                Assert.True(original.SetOfferWhen("Cuando se pide un diagnóstico").IsSuccess);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            var copy = await forms.CopyAsync(new CopyFormRequest(first, "Otro diagnóstico", "DIB"), Ct);
            Assert.True(copy.IsSuccess, copy.Error.Code);
            Assert.Equal("Cuando se pide un diagnóstico", copy.Value.OfferWhen);
            Assert.Equal(edge.Id, Assert.Single((await editor.GetRevisionAsync(copy.Value.Id, 1, Ct)).Value.Suggestions).Id);
            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var state = await db.Set<FormDefinitionState>().SingleAsync(form => form.DefinitionId == second, token);
                return state.Deactivate(userId, now);
            }, CommitPolicy.OnSuccess, Ct);
            Assert.Equal(FormSuggestionDestinationState.Deactivated, Assert.Single((await editor.GetAsync(first, Ct)).Value.SelectedDestinations).State);
            Assert.Equal(1, (await forms.GetLifecycleAsync(second, Ct)).Value.IncomingSuggestions);
        });

        await InOrganizationAsync(foreignOrganization, foreignUser, async services =>
        {
            var editor = services.GetRequiredService<IFormSuggestionService>();
            Assert.Equal(FormDefinitionErrors.NotFound.Code, (await editor.GetAsync(first, Ct)).Error.Code);
            var db = services.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT 1 FROM tenant."FormSuggestionTargets" WHERE "DestinationDefinitionId" = {second}) AS "Value"
                """).SingleAsync(Ct));
        });
    }

    private async Task InOrganizationAsync(Guid tenantId, Guid userId, Func<IServiceProvider, Task> use)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim("sub", userId.ToString("D")), new Claim("access", "business"), new Claim("tenant_id", tenantId.ToString("D")),
            ], "test")),
        };
        try
        {
            using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            await use(services);
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }
}
