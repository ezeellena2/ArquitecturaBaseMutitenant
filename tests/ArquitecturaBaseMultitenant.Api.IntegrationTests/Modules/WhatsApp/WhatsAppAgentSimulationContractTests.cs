using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppAgentSimulationContractTests(ApiFactory factory)
{
    private const string Agents = "/api/organization/whatsapp/assistant/agents";
    private const string Route = Agents + "/{id}/test";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Testing_an_inbox_obeys_its_permissions_and_hides_private_fields_from_operators_without_record_access()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Scoped<IAssistantAgentSimulation, SampleSimulation>())));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await AssistantTestData.EnableAsync(factory, tenant);
        using var created = await AccountJourney.PostAsync(owner, Agents, new { name = "Simulación de revisión" }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var configuration = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var url = $"{Agents}/{configuration.GetProperty("id").GetGuid():D}/test";
        using var restricted = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, restricted, Ct);
        await GrantAttendanceAsync(account.UserId, tenant);
        await AccountJourney.AuthorizeAsync(restricted, "business", Ct, tenant);
        var recorder = new ContractExampleRecorder("e24-agent-test.json");
        var messages = new[] { "Hola", "Quiero pedir una revisión", "Es para el taller", "Está urgente", "Gracias" };
        using (var result = await restricted.PostAsJsonAsync(url, new { inbox = "Internal", messages }, Ct))
        {
            Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
            await recorder.RecordAsync("La prueba pide atender la bandeja elegida", "POST", Route, result, Ct);
        }
        using (var result = await restricted.PostAsJsonAsync(url, new { inbox = "Customers", messages }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            var body = await recorder.RecordAsync("Prueba sin el permiso de leer respuestas", "POST", Route, result, Ct);
            var action = Assert.Single(body.GetProperty("actions").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, action.GetProperty("why").ValueKind);
            Assert.Equal(JsonValueKind.Null, action.GetProperty("used").ValueKind);
            var form = action.GetProperty("preview").GetProperty("form");
            Assert.Equal("Revisión de servicio", form.GetProperty("name").GetString());
            Assert.Equal(JsonValueKind.Null, form.GetProperty("prefill").ValueKind);
        }
        using (var result = await owner.PostAsJsonAsync(url, new { inbox = "Customers", messages }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            var body = await recorder.RecordAsync("Prueba de cinco mensajes con acceso a respuestas", "POST", Route, result, Ct);
            var action = Assert.Single(body.GetProperty("actions").EnumerateArray());
            Assert.Equal("La consulta coincide con la oferta de revisión.", action.GetProperty("why").GetString());
            Assert.Single(action.GetProperty("used").EnumerateArray());
            Assert.Single(action.GetProperty("preview").GetProperty("form").GetProperty("prefill").EnumerateArray());
        }
        using (var result = await owner.PostAsJsonAsync(url, new { inbox = "Customers", messages = messages.Append("Un sexto mensaje") }, Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
            await recorder.RecordAsync("La prueba admite hasta cinco mensajes", "POST", Route, result, Ct);
        }
        recorder.Publish();
    }

    private async Task GrantAttendanceAsync(Guid userId, Guid tenantId)
    {
        var member = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, userId, Ct);
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var role = Role.Create("Probar atención", null, RoleScope.Organization, null,
                [Permissions.WhatsApp.Manage, Permissions.WhatsApp.Customers]).Value;
            services.GetRequiredService<ApplicationDbContext>().AddRange(role, RoleAssignment.Assign(member, role.Id, role.Scope, null, null).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private sealed class SampleSimulation : IAssistantAgentSimulation
    {
        public Task<Result<ConversationAgentTestResult>> SimulateAsync(ConversationAgentConfig config, ConversationAgentTest request,
            CancellationToken ct)
        {
            var form = Guid.CreateVersion7();
            var field = Guid.CreateVersion7();
            var preview = new ConversationOfferedFormPreview(form, "Revisión de servicio",
                [new(field, "Motivo", JsonSerializer.SerializeToElement("Revisión de prueba"))]);
            return Task.FromResult<Result<ConversationAgentTestResult>>(new ConversationAgentTestResult(
                [new(Guid.CreateVersion7(), "La consulta coincide con la oferta de revisión.", [new(form, field, "Motivo")],
                    new(ConversationActionKind.OfferForm, null, null, preview))]));
        }
    }
}
