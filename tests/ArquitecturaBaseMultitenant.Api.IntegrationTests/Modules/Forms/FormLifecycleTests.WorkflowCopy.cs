using System.Net;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormLifecycleTests
{
    [Fact]
    public async Task A_form_copy_seals_the_active_rules_and_pdf_as_its_first_revisions()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Copia con reglas y PDF");
        var (original, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas", "VIS", 1, StartUtc);
        const string designJson = """{"name":"Acta de visita"}""";
        var configuredRules = FormRuleSet.Seal(original, 3,
            [new FormRule(FormRuleEvent.Received, [], [new FormRuleAction(FormRuleActionKind.BuildPdf)])], ownerId, StartUtc);
        var configuredPdf = FormPdfDesignRevision.Seal(original, 4, designJson, ownerId, StartUtc);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<ApplicationDbContext>();
            var seeded = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var state = await db.Set<FormDefinitionState>().SingleAsync(row => row.DefinitionId == original, ct);
                db.Add(configuredRules);
                db.Add(configuredPdf);
                state.ActivateRules(configuredRules.Id);
                state.ActivatePdfDesign(configuredPdf.Id);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(seeded.IsSuccess);
        }

        using var response = await FormsTestData.PostIdempotentAsync(client, $"{FormsTestData.Forms}/{original}/copies",
            new { name = "Visitas 2", prefix = "VIS2" });
        var copyId = (await ReadAsync(response, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await ReadInTenantAsync(tenantId, async db =>
        {
            var copy = await db.Set<FormDefinitionState>().SingleAsync(row => row.DefinitionId == copyId, Ct);
            Assert.Null(copy.ActiveVersionId);
            Assert.Equal(0, copy.LastRecordNumber);
            var rules = await db.Set<FormRuleSet>().SingleAsync(row => row.Id == copy.ActiveRuleSetId, Ct);
            var design = await db.Set<FormPdfDesignRevision>().SingleAsync(row => row.Id == copy.ActivePdfDesignId, Ct);
            Assert.Equal(1, rules.Revision);
            Assert.Equal(1, design.Revision);
            Assert.Equal(copyId, rules.DefinitionId);
            Assert.Equal(copyId, design.DefinitionId);
            Assert.True(rules.HasSameRules([.. configuredRules.ReadRules().Select(rule => rule.ToDefinition())]));
            Assert.NotEqual(configuredRules.ReadRules()[0].Id, rules.ReadRules()[0].Id);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(designJson), JsonNode.Parse(design.DesignJson)));
            return copyId;
        });
    }
}
