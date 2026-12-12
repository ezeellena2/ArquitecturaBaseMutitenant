using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

[Collection(ApiTestGroup.Name)]
public sealed class AssistantAgentSettingsPersistenceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task First_save_creates_both_records_stale_knowledge_rejects_the_entire_write_and_the_other_tenant_reads_defaults()
    {
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var own = await OrganizationJourney.StageAsync(factory, owner, "Agent settings own", Ct);
        var other = await OrganizationJourney.StageAsync(factory, owner, "Agent settings other", Ct);
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(own, TenantKind.Business);
        var reader = scope.ServiceProvider.GetRequiredService<IConversationAgentReader>();
        var service = scope.ServiceProvider.GetRequiredService<IConversationAgentSettings>();

        var original = (await reader.GetAsync(Ct)).Value;
        Assert.Equal(0u, original.Version);
        Assert.Null(original.Profile);
        var fallback = Assert.Single(original.Cases);
        Assert.True(fallback.IsFallback);
        Assert.Equal(ConversationActionKind.Ignore, fallback.Action.Kind);
        Assert.Equal(2, original.Limits.Customers.FormOffersPerDay);
        Assert.Null(original.Limits.Customers.ReofferDeclinedAfterDays);
        Assert.Equal(600, original.Maximums?.MaxReplyLength);

        var none = new ConversationKnowledgeDay(ConversationBusinessDayState.Unknown, []);
        var knowledge = new ConversationAgentKnowledge(new("Taller Azul", "Mantenimiento"),
            new(ConversationBusinessLocationKind.Unknown, null, null, null), new([none, none, none, none, none, none, none], []), null, null, []);
        var profile = new ConversationAgentProfile("Agente", "", "", "", "", "", "");
        var saved = await service.SaveAsync(original with { Profile = profile, Knowledge = knowledge }, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        Assert.NotEqual(0u, saved.Value.Version);
        Assert.NotEqual(0u, saved.Value.KnowledgeVersion);

        var stale = original with
        {
            Profile = profile with { Name = "No se guarda" },
            Version = saved.Value.Version,
            Knowledge = knowledge with { Products = "No se guarda" },
            KnowledgeVersion = 0,
        };
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, (await service.SaveAsync(stale, Ct)).Error.Code);
        var kept = (await reader.GetAsync(Ct)).Value;
        Assert.Equal(profile, kept.Profile);
        Assert.Null(kept.Knowledge?.Products);

        var changed = await service.SaveAsync(kept with
        {
            Knowledge = null,
            Cases = [fallback with { Action = new(ConversationActionKind.Handoff, null, null, null) }],
        }, Ct);
        Assert.True(changed.IsSuccess, changed.Error.Code);
        var omitted = await service.SaveAsync(kept with { Knowledge = null, Version = changed.Value.Version, Cases = [] }, Ct);
        Assert.True(omitted.IsSuccess, omitted.Error.Code);
        var preserved = Assert.Single((await reader.GetAsync(Ct)).Value.Cases);
        Assert.Equal(fallback.Id, preserved.Id);
        Assert.Equal(ConversationActionKind.Handoff, preserved.Action.Kind);

        using var separate = factory.Services.CreateScope();
        separate.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(other, TenantKind.Business);
        var foreign = (await separate.ServiceProvider.GetRequiredService<IConversationAgentReader>().GetAsync(Ct)).Value;
        Assert.Equal(0u, foreign.Version);
        Assert.Null(foreign.Profile);
        Assert.Null(foreign.Knowledge);
    }
}
