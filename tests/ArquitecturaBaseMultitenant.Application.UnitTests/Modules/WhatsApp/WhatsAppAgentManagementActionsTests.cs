using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAgentManagementActionsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_editor_targets_the_named_agent_and_never_falls_back_to_the_primary()
    {
        var primary = Agent("Principal", true);
        var secondary = Agent("Ventas", false);
        var source = new WhatsAppAgentActionSource(new BusinessTenant(), new Agents(primary, secondary), new AcceptConfiguration());
        var edit = source.Definitions.Single(action => action.Key == "assistant.agent.edit@2");
        Assert.DoesNotContain(source.Definitions, action => action.Key == "assistant.agent.edit@1");
        var values = new[] { new AssistantActionInput("name", JsonSerializer.SerializeToElement("Ventas minoristas")) };
        var resolved = await source.ResolveAsync(new(edit, "Ventas", values), Ct);
        Assert.True(resolved.IsSuccess, resolved.Error.Code);
        Assert.Equal(secondary.Identity!.Id, resolved.Value.TargetId);
        var request = await ((IAssistantActionSaveSource)source).ValidateAsync(resolved.Value, 7, Ct);
        Assert.True(request.IsSuccess, request.Error.Code);
        Assert.Equal(secondary.Identity.Id, Assert.IsType<SaveAgentActionRequest>(request.Value.Request).Id);

        var foreign = await source.ResolveAsync(new(edit, Guid.NewGuid().ToString("D"), values) { RequireExactReferences = true }, Ct);
        Assert.True(foreign.IsFailure);
    }

    [Fact]
    public async Task A_disabled_or_primary_agent_is_never_a_deactivation_target()
    {
        var primary = Agent("Principal", true);
        var active = Agent("Ventas", false);
        var inactive = Agent("Obras", false, active: false);
        var source = new WhatsAppAgentActionSource(new BusinessTenant(), new Agents(primary, active, inactive));
        var remove = source.Definitions.Single(action => action.Key == "assistants.remove@1");
        Assert.True((await source.ResolveAsync(new(remove, primary.Identity!.Id.ToString("D"), []), Ct)).IsFailure);
        Assert.True((await source.ResolveAsync(new(remove, inactive.Identity!.Id.ToString("D"), []), Ct)).IsFailure);
        var resolved = await source.ResolveAsync(new(remove, active.Identity!.Id.ToString("D"), []), Ct);
        Assert.True(resolved.IsSuccess, resolved.Error.Code);
        var conflict = await ((IAssistantActionSaveSource)source).ValidateAsync(resolved.Value, 6, Ct);
        Assert.True(conflict.IsFailure);
        var prepared = await ((IAssistantActionSaveSource)source).ValidateAsync(resolved.Value, 7, Ct);
        Assert.Equal(active.Identity.Id, Assert.IsType<DeactivateAgentActionRequest>(prepared.Value.Request).Id);
    }

    [Fact]
    public async Task The_create_proposal_requires_a_name_and_has_no_existing_target()
    {
        var source = new WhatsAppAgentActionSource(new BusinessTenant());
        var create = source.Definitions.Single(action => action.Key == "assistants.create@1");
        Assert.True((await source.ResolveAsync(new(create, null, [new("name", JsonSerializer.SerializeToElement(" "))]), Ct)).IsFailure);
        var resolved = await source.ResolveAsync(new(create, null, [new("name", JsonSerializer.SerializeToElement("Ventas"))]), Ct);
        Assert.True(resolved.IsSuccess, resolved.Error.Code);
        Assert.Null(resolved.Value.TargetId);
        var prepared = await ((IAssistantActionSaveSource)source).ValidateAsync(resolved.Value, null, Ct);
        Assert.Equal("Ventas", Assert.IsType<CreateAgentActionRequest>(prepared.Value.Request).Name);
    }

    private static ConversationAgentConfig Agent(string name, bool primary, bool active = true)
    {
        var caps = new ConversationAgentInboxLimits(400, 20, 2, null);
        return new(null, [], new(caps, caps), 7, null, null) { Identity = new(Guid.NewGuid(), name, primary, active) };
    }

    private sealed class Agents(params ConversationAgentConfig[] configurations) : IConversationAgentActionReader
    {
        public Task<ConversationAgentActionRow?> ReadAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(configurations.SingleOrDefault(config => config.Identity!.Id == id) is { } found
                ? new ConversationAgentActionRow(found) : null);

        public Task<PagedResult<ConversationAgentActionTargetRow>> ListAsync(ConversationAgentListRequest request, CancellationToken ct)
        {
            var all = configurations.Select(value => value.Identity!)
                .Select(value => new ConversationAgentActionTargetRow(value.Id, value.Name, value.IsPrimary, value.IsActive)).ToArray();
            return Task.FromResult(PagedResult.Slice(all, request));
        }
    }

    private sealed class AcceptConfiguration : IConversationAgentConfigurationPolicy
    {
        public Error? Validate(ConversationAgentConfig request) => null;
    }

    private sealed class BusinessTenant : ITenantContext
    {
        public Guid? TenantId => RequiredTenantId;
        public Guid RequiredTenantId { get; } = Guid.NewGuid();
        public TenantKind? TenantKind => Domain.Tenancy.TenantKind.Business;
    }
}
