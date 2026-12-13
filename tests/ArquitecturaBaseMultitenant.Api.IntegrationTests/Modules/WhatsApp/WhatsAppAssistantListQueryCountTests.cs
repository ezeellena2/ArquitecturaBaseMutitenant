using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Los agentes del asistente y los formularios que puede ofrecer hacen las mismas consultas con 10 que con 100 filas
/// (<c>docs/rules/rendimiento.md</c>, punto 2).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppAssistantListQueryCountTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET /api/organization/whatsapp/assistant/agents")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/assistant/agent/form-options")]
    public async Task Assistant_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = recorder.Attach(baseHost);
        using var client = WhatsAppAttentionJourney.Client(host);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        await AssistantTestData.EnableAsync(factory, tenantId);
        await FormsTestData.EnableAsync(factory, tenantId);
        await SeedAgentsAsync(tenantId);
        await SeedOfferedFormsAsync(tenantId, owner.UserId);

        foreach (var (route, path) in new[]
                 {
                     ("GET /api/organization/whatsapp/assistant/agents", "/api/organization/whatsapp/assistant/agents"),
                     ("GET /api/organization/whatsapp/assistant/agent/form-options",
                         "/api/organization/whatsapp/assistant/agent/form-options"),
                 })
            await ConstantQueryCount.AssertAsync(recorder, route, size => ConstantQueryCount.GetPageAsync(client, path, size, Ct));
    }

    // 110 agentes además del principal, cada uno con su equipo.
    private async Task SeedAgentsAsync(Guid tenantId)
    {
        var primary = AssistantAgent.CreatePrimary();
        var copies = Enumerable.Range(0, WhatsAppQueryCountSeed.Rows)
            .Select(index => AssistantAgent.CopyFrom(primary, $"Agente {index:D3}", null)).ToArray();
        await WhatsAppQueryCountSeed.SaveAsync(factory, tenantId, (_, db) =>
        {
            db.Add(primary);
            db.AddRange(copies);
        });
        await WhatsAppQueryCountSeed.SaveAsync(factory, tenantId, (_, db) =>
        {
            foreach (var (agent, index) in copies.Select((agent, index) => (agent, index)))
            {
                var team = WhatsAppTeam.Create($"Equipo del agente {index:D3}", WhatsAppInbox.Customers, null, []);
                team.AssignAssistant(agent.Id);
                db.Add(team);
            }
        });
    }

    private Task SeedOfferedFormsAsync(Guid tenantId, Guid publisherId) =>
        WhatsAppQueryCountSeed.SaveAsync(factory, tenantId, (_, db) =>
        {
            var startUtc = WhatsAppQueryCountSeed.NowUtc(factory).AddHours(-1);
            for (var index = 0; index < WhatsAppQueryCountSeed.Rows; index++)
            {
                var definition = FormDefinition.Create($"Oferta {index:D3}", $"Q{index:D3}", FormAudience.Both, "Enviar",
                    [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Nombre", null, false, 80, null, null, null,
                        null, null, [])], []).Value;
                Assert.True(definition.SetOfferWhen("Cuando pida turno").IsSuccess);
                var state = FormDefinitionState.Create(definition.Id);
                state.LockPrefix(startUtc);
                var version = FormVersion.Seal(definition, 1, publisherId, startUtc).Value;
                var publication = FormPublication.Create(definition.Id, version.Id, publisherId, startUtc);
                Assert.True(publication.BeginPreparing().IsSuccess);
                Assert.True(publication.PublishAndActivate(state, startUtc).IsSuccess);
                db.AddRange(definition, state, version, publication);
            }
        });
}
