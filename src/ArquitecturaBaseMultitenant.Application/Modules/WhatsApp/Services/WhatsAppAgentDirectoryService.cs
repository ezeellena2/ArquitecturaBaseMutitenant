using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAgentDirectoryService(IConversationAgentReader agents, IConversationAgentCreationService creation,
    IConversationAgentSettings settings, IWhatsAppTeamReader teams, WhatsAppAgentDetailResolver detail, WhatsAppAttendancePolicy attendance,
    ICurrentUser actor, IPermissionService permissions, TimeProvider clock, ILogger<WhatsAppAgentDirectoryService> logger) : IWhatsAppAgentDirectoryService
{
    public Task<Result<PagedResult<WhatsAppAgentListItemResponse>>> ListAsync(ConversationAgentListRequest query, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<WhatsAppAgentListItemResponse>>(logger, clock, "WhatsAppAgentList", async () =>
        {
            var primary = await settings.EnsurePrimaryAsync(ct);
            if (primary.IsFailure) return primary.Error;
            var page = await agents.ListAsync(query, ct);
            if (page.IsFailure) return page.Error;
            var assignments = page.Value.Items.Count == 0 ? [] :
                await teams.ListAssistantAssignmentsAsync([.. page.Value.Items.Select(agent => agent.Id)], ct);
            var byAgent = assignments.ToDictionary(row => row.AssistantId);
            return page.Value.Map(agent => new WhatsAppAgentListItemResponse(agent.Id, agent.Name, agent.IsPrimary, agent.IsActive,
                byAgent.GetValueOrDefault(agent.Id)?.Count ?? 0, byAgent.GetValueOrDefault(agent.Id)?.Teams ?? []));
        });

    public Task<Result<WhatsAppAgentFilterCountsResponse>> CountAsync(string? search, CancellationToken ct) =>
        OperationLog.RunAsync<WhatsAppAgentFilterCountsResponse>(logger, clock, "WhatsAppAgentCounts", async () =>
        {
            var result = await agents.CountAsync(search, ct);
            return result.IsFailure ? result.Error : new WhatsAppAgentFilterCountsResponse(result.Value.All, result.Value.Active, result.Value.Inactive);
        });

    public Task<Result<ConversationAgentVersions>> SaveAsync(Guid id, ConversationAgentConfig config, CancellationToken ct) =>
        OperationLog.RunAsync<ConversationAgentVersions>(logger, clock, "WhatsAppAgentSave", () => settings.SaveAsync(id, config, ct));

    public Task<Result<VersionResponse>> SetActiveAsync(Guid id, bool active, uint? version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "WhatsAppAgentSetActive", async () => version is { } expected
            ? await settings.SetActiveAsync(id, active, expected, ct)
            : FieldErrors.Validation("version", ValidationTexts.Required));

    public Task<Result<WhatsAppAgentDetailResponse>> GetAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<WhatsAppAgentDetailResponse>(logger, clock, "WhatsAppAgentDetail", () => detail.ReadAsync(id, ct));

    public Task<Result<IdempotentReplayResponse<WhatsAppAgentDetailResponse>>> CreateAsync(string? name, CancellationToken ct) =>
        OperationLog.RunAsync<IdempotentReplayResponse<WhatsAppAgentDetailResponse>>(logger, clock, "WhatsAppAgentCreate", async () =>
        {
            var created = await creation.CreateBoundAsync(name, ct);
            if (created.IsFailure) return created.Error;
            var read = await detail.ReadAsync(created.Value.Id, ct);
            return read.IsFailure ? read.Error : WhatsAppAgentDetailResolver.Created(read.Value);
        });

    public Task<Result<ConversationAgentTestResult>> TestAsync(Guid id, WhatsAppInbox inbox, IReadOnlyList<string> messages, CancellationToken ct) =>
        OperationLog.RunAsync<ConversationAgentTestResult>(logger, clock, "WhatsAppAgentTest", async () =>
        {
            if (actor.UserId is not { } member || Enum.IsDefined(inbox) && !await attendance.CanAttendAsync(member, inbox, ct))
                return AccessErrors.Wrong;
            var simulated = await settings.TestAsync(id, new ConversationAgentTest(messages, (StructuredConversationInbox)inbox), ct);
            if (simulated.IsFailure || await permissions.HasPermissionAsync(member, Permissions.Forms.RecordsRead, ct)) return simulated;
            return new ConversationAgentTestResult([.. simulated.Value.Actions.Select(action => action with
            {
                Why = null,
                Used = null,
                Preview = action.Preview with { Form = action.Preview.Form is { } form ? form with { Prefill = null } : null },
            })]);
        });
}
