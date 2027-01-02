using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Declaración y resolución de alta, baja y asignación a equipos de los asistentes de WhatsApp.</summary>
internal sealed partial class WhatsAppAgentActionSource
{
    internal const string CreateKey = "assistants.create@1";
    internal const string RemoveKey = "assistants.remove@1";
    internal const string AssignKey = "whatsappteams.assistant.edit@1";
    internal const string CreateRoute = "POST api/organization/whatsapp/assistant/agents";
    internal const string RemoveRoute = "POST api/organization/whatsapp/assistant/agents/{id}/deactivation";
    internal const string AssignRoute = "PUT api/organization/whatsapp/teams/{id}/assistant";
    internal const string AssistantField = "assistantId";
    private const string PrincipalOption = "primary";
    private static AssistantActionTarget AgentTarget => new("GET api/organization/whatsapp/assistant/agents/{id}");

    private static AssistantActionDefinition[] DeclareManagementActions() =>
    [
        new()
        {
            Id = "assistants.create", HasView = true, Version = 1, Kind = AssistantActionKind.Create, Module = WhatsAppFeature.Key,
            AlsoRequires = [AssistantModule],
            Requirement = AssistantActionRequirement.Organization(Permissions.WhatsApp.Manage),
            SaveRoute = CreateRoute, Confirmation = AssistantActionConfirmation.Dialog, ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization, Screen = "business.whatsapp.assistants",
            Fields = [new() { Name = "name", Type = AssistantActionFieldType.Text, MaxLength = TextLimits.OrganizationName, Required = true }],
        },
        new()
        {
            Id = "assistants.remove", HasView = true, Version = 1, Kind = AssistantActionKind.Other, Module = WhatsAppFeature.Key,
            AlsoRequires = [AssistantModule],
            Requirement = AssistantActionRequirement.Organization(Permissions.WhatsApp.Manage),
            Target = AgentTarget, SaveRoute = RemoveRoute, Confirmation = AssistantActionConfirmation.RemoveConfirmation,
            ConfirmIn = AssistantActionConfirmIn.Screen, Exposure = CapabilityExposure.Organization,
            Screen = "business.whatsapp.assistants",
        },
        new()
        {
            Id = "whatsappteams.assistant.edit", HasView = true, Version = 1, Kind = AssistantActionKind.Edit, Module = WhatsAppFeature.Key,
            AlsoRequires = [AssistantModule],
            Requirement = AssistantActionRequirement.Organization(Permissions.WhatsApp.Manage),
            Target = new("GET api/organization/whatsapp/teams/{id}"),
            SaveRoute = AssignRoute, Confirmation = AssistantActionConfirmation.Dialog, ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization, Screen = "business.whatsapp.teams",
            Fields = [new() { Name = AssistantField, Type = AssistantActionFieldType.Choice }],
        },
    ];

    private async Task<Result<AssistantActionResolution>> ResolveManagementAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (draft.Action.Key == CreateKey)
        {
            if (draft.Values is not [{ Field: "name" } input] || !draft.Action.Fields[0].Accepts(input.Value)
                || string.IsNullOrWhiteSpace(input.Value.GetString())) return Invalid("name");
            return new AssistantActionResolution(draft.Action, null, null, [new("name", input.Value, null, null)]);
        }

        if (draft.Action.Key == RemoveKey)
        {
            if (draft.Values.Count != 0 || await FindAgentAsync(draft, ct) is not { Identity: { IsPrimary: false, IsActive: true } identity } current)
                return Invalid("target");
            return new AssistantActionResolution(draft.Action, identity.Id, current.Version, []);
        }

        if (draft.Action.Key != AssignKey || draft.Values is not [{ Field: AssistantField } option]) return Invalid(AssistantField);
        if (await FindTeamAsync(draft, ct) is not { } team) return Invalid("target");
        if (await AgentOptionAsync(option.Value, draft.RequireExactReferences, ct) is not { } selected) return Invalid(AssistantField);
        return new AssistantActionResolution(draft.Action, team.Id, team.Version,
            [new(AssistantField, option.Value, JsonSerializer.SerializeToElement(selected.Id), selected.Doubt)]);
    }

    private async Task<Result<AssistantActionReview>> ReviewManagementAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        if (resolution.Action.Key == CreateKey)
            return new AssistantActionReview(null, resolution.Values.Select(value => new AssistantActionValueView(value.Field, value.Written, null, null)).ToArray());
        if (resolution.Action.Key == RemoveKey)
            return await FindAgentAsync(resolution.TargetId, ct) is { Identity: { IsPrimary: false, IsActive: true } identity } agentConfig
                ? new AssistantActionReview(new(identity.Id, identity.Name, agentConfig.Version), []) : TenantErrors.NotFound;
        if (teams is null || resolution.TargetId is not { } teamId || await teams.FindOrganizationAsync(teamId, ct) is not { } team)
            return TenantErrors.NotFound;
        var value = resolution.Values.Single();
        var label = await AssignedLabelAsync(value.Resolved, ct);
        if (label is null) return TenantErrors.NotFound;
        return new AssistantActionReview(new(team.Id, team.Name, team.Version),
            [new(AssistantField, value.Resolved ?? value.Written, label, value.Doubt)]);
    }

    private async Task<Result<AssistantActionSaveRequest>> PrepareManagementAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken ct)
    {
        if (resolution.Action.Key == CreateKey)
            return new AssistantActionSaveRequest(new CreateAgentActionRequest(resolution.Values.Single().Written.GetString()!));

        var review = await ReviewManagementAsync(resolution, ct);
        if (review.IsFailure || review.Value.Target is not { } target) return TenantErrors.NotFound;
        var checkedVersion = expectedVersion ?? resolution.BaseVersion;
        if (writing && checkedVersion != target.Version) return RequestErrors.ConcurrencyConflict;
        return resolution.Action.Key == RemoveKey
            ? new AssistantActionSaveRequest(new DeactivateAgentActionRequest(target.Id, target.Version))
            : new AssistantActionSaveRequest(new AssignTeamAgentActionRequest(target.Id,
                AssistantActionInputs.IdOf(resolution.Values.Single().Resolved), target.Version));
    }

    private async Task<ConversationAgentConfig?> FindAgentAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (agent is null) return null;
        if (ReadTargetId(draft) is { } id) return await FindAgentAsync(id, ct);
        if (draft.RequireExactReferences || !AssistantActionInputs.IsWritten(draft.Target)) return null;
        var matches = await agent.ListAsync(new ConversationAgentListRequest
        { Search = AssistantActionInputs.SearchOf(draft.Target), PageSize = AssistantActionLimits.Candidates }, ct);
        var candidate = AssistantActionInputs.Match(matches.Items, row => [row.Name], draft.Target, requireExact: true);
        return candidate is { } selected ? await FindAgentAsync(selected.Item.Id, ct) : null;
    }

    private async Task<ConversationAgentConfig?> FindAgentAsync(Guid? id, CancellationToken ct) =>
        agent is not null && id is { } target ? (await agent.ReadAsync(target, ct))?.Configuration : null;

    private async Task<WhatsAppTeamRow?> FindTeamAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (teams is null) return null;
        if (ReadTargetId(draft) is { } id) return await teams.FindOrganizationAsync(id, ct);
        if (draft.RequireExactReferences || !AssistantActionInputs.IsWritten(draft.Target)) return null;
        var page = await teams.ListOrganizationAsync(null, new WhatsAppTeamListRequest
        { Search = AssistantActionInputs.SearchOf(draft.Target), PageSize = AssistantActionLimits.Candidates }, ct);
        return AssistantActionInputs.Match(page.Items, row => [row.Name], draft.Target, requireExact: true)?.Item;
    }

    private async Task<Result<PagedResult<AssistantActionChoiceRow>>> ListAssignmentOptionsAsync(AssistantActionChoiceRequest request, CancellationToken ct)
    {
        if (OrganizationId is null || agent is null) return ConversationAgentErrors.Unavailable;
        var page = await agent.ListAsync(new ConversationAgentListRequest
        { Status = ConversationAgentStatus.Active, Page = request.Page, PageSize = AssistantActionLimits.ChoicesPerPage, Search = request.Search }, ct);
        return page.Map(row => new AssistantActionChoiceRow(row.Id.ToString("D"), row.Name));
    }

    private sealed record AssignmentOption(Guid? Id, string? Doubt);

    private async Task<AssignmentOption?> AgentOptionAsync(JsonElement value, bool exact, CancellationToken ct)
    {
        if (value.ValueKind != JsonValueKind.String || !AssistantActionInputs.IsWritten(value.GetString())) return null;
        var written = value.GetString()!;
        if (written == PrincipalOption || !exact && AssistantActionInputs.Same(written, PrincipalLabel)) return new(null, null);
        if (AssistantActionInputs.IdOf(value) is { } id)
            return await FindAgentAsync(id, ct) is { Identity.IsActive: true } ? new(id, null) : null;
        if (agent is null || exact) return null;

        var page = await agent.ListAsync(new ConversationAgentListRequest
        { Status = ConversationAgentStatus.Active, PageSize = AssistantActionLimits.Candidates, Search = AssistantActionInputs.SearchOf(written) }, ct);
        return AssistantActionInputs.Match(page.Items, row => [row.Name], written) is { } match ? new(match.Item.Id, match.Doubt) : null;
    }

    private async Task<string?> AssignedLabelAsync(JsonElement? value, CancellationToken ct)
    {
        if (value is { ValueKind: JsonValueKind.Null }) return PrincipalLabel;
        return await FindAgentAsync(AssistantActionInputs.IdOf(value), ct) is { Identity: { IsActive: true } identity } ? identity.Name : null;
    }

    private static Guid? ReadTargetId(AssistantActionDraft draft) =>
        draft.TargetId ?? (Guid.TryParse(draft.Target, out var id) ? id : null);

    private static string PrincipalLabel => WhatsAppConfigurationActionPolicy.Label(AssignKey, "Option." + PrincipalOption);
}
