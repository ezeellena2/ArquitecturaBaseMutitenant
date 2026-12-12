using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppTeamAssistantAssignmentTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Assignment_is_private_and_survives_deactivation_until_explicitly_cleared()
    {
        var tenant = await OrganizationAsync("Equipos con asistente");
        var outside = await OrganizationAsync("Equipos de otra organización");
        using var own = Enter(tenant);
        using var foreign = Enter(outside);
        var teams = own.ServiceProvider.GetRequiredService<IOrganizationWhatsAppTeamService>();
        var settings = own.ServiceProvider.GetRequiredService<IConversationAgentSettings>();
        var reader = own.ServiceProvider.GetRequiredService<IConversationAgentReader>();
        var otherTeams = foreign.ServiceProvider.GetRequiredService<IOrganizationWhatsAppTeamService>();
        var otherSettings = foreign.ServiceProvider.GetRequiredService<IConversationAgentSettings>();
        var agent = (await settings.CreateAsync("Ventas", Ct)).Value;
        var otherAgent = (await otherSettings.CreateAsync("Ventas", Ct)).Value;
        var team = (await teams.CreateAsync(new("Clientes", WhatsAppInbox.Customers, [], null), Ct)).Value;
        var otherTeam = (await otherTeams.CreateAsync(new("Clientes", WhatsAppInbox.Customers, [], null), Ct)).Value;
        var error = Assert.IsType<ValidationError>((await teams.AssignAssistantAsync(team.Id, otherAgent.Id, team.Version, Ct)).Error);
        Assert.Equal(WhatsAppErrors.TeamAssistantUnavailableCode, error.Code);
        Assert.Equal("assistantId", Assert.Single(error.Errors).Key);
        Assert.Equal(WhatsAppErrors.TeamNotFoundCode, (await teams.AssignAssistantAsync(otherTeam.Id, agent.Id, otherTeam.Version, Ct)).Error.Code);

        var assigned = (await teams.AssignAssistantAsync(team.Id, agent.Id, team.Version, Ct)).Value;
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => teams.AssignAssistantAsync(team.Id, null, team.Version, Ct));
        var agentVersion = (await reader.GetAsync(agent.Id, Ct)).Value.Version;
        Assert.True((await settings.SetActiveAsync(agent.Id, false, agentVersion, Ct)).IsSuccess);
        var current = (await teams.GetAsync(team.Id, Ct)).Value;
        Assert.Equal(agent.Id, current.AssistantId);
        Assert.Equal("Ventas", current.AssistantName);
        Assert.Equal(WhatsAppErrors.TeamAssistantUnavailableCode,
            (await teams.AssignAssistantAsync(team.Id, agent.Id, assigned.Version, Ct)).Error.Code);
        Assert.True((await teams.AssignAssistantAsync(team.Id, null, assigned.Version, Ct)).IsSuccess);
        Assert.Null((await teams.GetAsync(team.Id, Ct)).Value.AssistantId);
    }

    [Fact]
    public async Task Assignment_concurrent_with_deactivation_waits_for_the_agent_and_rejects_the_inactive_selection()
    {
        var tenantId = await OrganizationAsync("Baja concurrente del asistente");
        var hold = new CommitHold(context => context.ChangeTracker.Entries<AssistantAgent>()
            .Any(entry => !entry.Entity.IsActive));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var retiring = Enter(tenantId, host.Services);
        using var assigning = Enter(tenantId, host.Services);
        var settings = retiring.ServiceProvider.GetRequiredService<IConversationAgentSettings>();
        var agents = retiring.ServiceProvider.GetRequiredService<IConversationAgentReader>();
        var teams = assigning.ServiceProvider.GetRequiredService<IOrganizationWhatsAppTeamService>();
        var agent = (await settings.CreateAsync("Equipo comercial", Ct)).Value;
        var team = (await teams.CreateAsync(new("Ventas", WhatsAppInbox.Customers, [], null), Ct)).Value;
        var version = (await agents.GetAsync(agent.Id, Ct)).Value.Version;

        var (deactivated, assigned) = await hold.RaceAsync(host.Services,
            () => settings.SetActiveAsync(agent.Id, false, version, Ct),
            () => teams.AssignAssistantAsync(team.Id, agent.Id, team.Version, Ct), Ct);

        Assert.True(hold.SecondWaited);
        Assert.True((await deactivated).IsSuccess);
        Assert.Equal(WhatsAppErrors.TeamAssistantUnavailableCode, (await assigned).Error.Code);
        Assert.Null((await teams.GetAsync(team.Id, Ct)).Value.AssistantId);
    }

    [Fact]
    public async Task Assigned_teams_have_a_bounded_preview_and_an_exact_count_for_only_the_requested_agents()
    {
        var tenant = await OrganizationAsync("Previa de equipos");
        using var scope = Enter(tenant);
        var teams = scope.ServiceProvider.GetRequiredService<IOrganizationWhatsAppTeamService>();
        var settings = scope.ServiceProvider.GetRequiredService<IConversationAgentSettings>();
        var first = (await settings.CreateAsync("Ventas", Ct)).Value;
        var second = (await settings.CreateAsync("Soporte", Ct)).Value;
        foreach (var name in new[] { "Zona Norte", "Centro", "Zona Sur", "Barrio Este" })
        {
            var team = (await teams.CreateAsync(new(name, WhatsAppInbox.Customers, [], null), Ct)).Value;
            Assert.True((await teams.AssignAssistantAsync(team.Id, first.Id, team.Version, Ct)).IsSuccess);
        }
        var omitted = (await teams.CreateAsync(new("Recepción", WhatsAppInbox.Internal, [], null), Ct)).Value;
        Assert.True((await teams.AssignAssistantAsync(omitted.Id, second.Id, omitted.Version, Ct)).IsSuccess);

        var reader = scope.ServiceProvider.GetRequiredService<IWhatsAppTeamReader>();
        var assignment = Assert.Single(await reader.ListAssistantAssignmentsAsync([first.Id], Ct));
        Assert.Equal(first.Id, assignment.AssistantId);
        Assert.Equal(4, assignment.Count);
        Assert.Equal(["Barrio Este", "Centro", "Zona Norte"], assignment.Teams.Select(team => team.Name));
    }

    private async Task<Guid> OrganizationAsync(string name)
    {
        using var client = WhatsAppAttentionJourney.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        return await OrganizationJourney.StageAsync(factory, owner, name, Ct);
    }

    private IServiceScope Enter(Guid tenantId, IServiceProvider? services = null)
    {
        var scope = (services ?? factory.Services).CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        return scope;
    }
}
