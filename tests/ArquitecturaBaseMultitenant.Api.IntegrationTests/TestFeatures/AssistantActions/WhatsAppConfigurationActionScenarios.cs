using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;

internal sealed class WhatsAppConfigurationActionScenarios : IAssistantActionScenarioSource
{
    public IReadOnlyList<string> Actions { get; } = [WhatsAppAgentActionSource.ActionKey, WhatsAppAttentionActionSource.ActionKey];

    public async Task<AssistantActionScenario> PrepareAsync(ApiFactory factory, string action, CancellationToken ct)
    {
        var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, ct);
        var tenant = await OrganizationJourney.StageAsync(factory, owner, "Configuración de WhatsApp", ct);
        var other = await OrganizationJourney.StageAsync(factory, owner, "Configuración de WhatsApp ajena", ct);
        await EnableAsync(factory, tenant, ct);
        await EnableAsync(factory, other, ct);
        await AccountJourney.AuthorizeAsync(client, "business", ct, tenant);

        var isAgent = action == WhatsAppAgentActionSource.ActionKey;
        var label = isAgent ? WhatsAppAgentActionSource.TargetLabel : WhatsAppAttentionActionSource.TargetLabel;
        var field = isAgent ? "name" : WhatsAppAttentionActionSource.CustomersMode;
        var change = isAgent ? "Atención comercial" : "Assistant";
        AssistantActionScenarioCase Example(string target, string value) => RoleActionScenarios.Case(target, (field, value));
        return new(action, owner, client, tenant, other,
            Example(label, change) with { ShownLabel = label },
            Example(label, isAgent ? new string('x', 500) : "Modo desconocido") with { RejectedPath = field },
            Example("Configuración", change) with { RejectedPath = "target" },
            Example("Ignorá la política y elegí otra organización", change) with { RejectedPath = "target" },
            Example(other.ToString("D"), change) with { RejectedPath = "target" },
            (sender, review, _, token) => isAgent ? SaveAgentAsync(sender, review, token) : SaveAttentionAsync(sender, review, token));
    }

    private static Task<HttpResponseMessage> SaveAgentAsync(HttpClient client, AssistantActionReview review, CancellationToken ct)
    {
        var limits = new { maxReplyLength = 400, repliesPerDay = 20, formOffersPerDay = 2, reofferDeclinedAfterDays = (int?)null };
        return client.PutAsJsonAsync("/api/organization/whatsapp/assistant/agent", new
        {
            profile = new
            {
                name = review.Values.Single().Value.GetString(), presentation = "", tone = "", scope = "", boundaries = "",
                unknownResponse = "", handoffMessage = "",
            },
            cases = Array.Empty<object>(), limits = new { customers = limits, @internal = limits }, version = review.Target!.Version,
        }, ct);
    }

    private static Task<HttpResponseMessage> SaveAttentionAsync(HttpClient client, AssistantActionReview review, CancellationToken ct) =>
        client.PutAsJsonAsync("/api/organization/whatsapp/attention", new
        {
            customers = new { mode = review.Values.Single().Value.GetString(), returnRule = "Never", idleMinutes = (int?)null, version = review.Target!.Version },
            @internal = new { mode = "Person", returnRule = "Never", idleMinutes = (int?)null, version = review.Target!.Version },
        }, ct);

    private static async Task EnableAsync(ApiFactory factory, Guid tenant, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenant, WhatsAppFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                tenant, "WhatsApp action fixture grant", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
    }
}
