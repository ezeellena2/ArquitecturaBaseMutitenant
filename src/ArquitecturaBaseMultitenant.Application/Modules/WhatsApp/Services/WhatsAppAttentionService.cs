using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAttentionService(IWhatsAppAttentionRepository settings, IWhatsAppChatRepository chats,
    WhatsAppAttendancePolicy attendance, WhatsAppLiveNoticeIssuer notices, ICurrentUser user, IPermissionService permissions,
    IUnitOfWork unitOfWork, IConversationAgentReader agent, IConversationAgentSettings agentSettings,
    TimeProvider clock, ILogger<WhatsAppAttentionService> logger) : IWhatsAppAttentionService
{
    public Task<Result<WhatsAppAttentionSettings>> GetAsync(CancellationToken ct) =>
        OperationLog.RunAsync<WhatsAppAttentionSettings>(logger, clock, "WhatsAppAttentionGet", async () =>
        {
            var rows = await settings.ListAsync(ct);
            return new WhatsAppAttentionSettings(
                WhatsAppInboxAttentionSettings.From(ForInbox(rows, WhatsAppInbox.Customers)),
                WhatsAppInboxAttentionSettings.From(ForInbox(rows, WhatsAppInbox.Internal)));
        });

    public Task<Result<WhatsAppAttentionSettings>> SaveAsync(WhatsAppAttentionSettings request, CancellationToken ct) =>
        OperationLog.RunAsync<WhatsAppAttentionSettings>(logger, clock, "WhatsAppAttentionSave", async () =>
        {
            var customers = WhatsAppInboxAttention.Validate(request.Customers.Mode, request.Customers.ReturnRule, request.Customers.IdleMinutes);
            if (customers.IsFailure) return customers.Error;
            var internals = WhatsAppInboxAttention.Validate(request.Internal.Mode, request.Internal.ReturnRule, request.Internal.IdleMinutes);
            if (internals.IsFailure) return internals.Error;
            var saved = await unitOfWork.ExecuteInTransactionAsync(inner => SaveSettingsAsync(request, inner), CommitPolicy.OnSuccess, ct);
            return saved.IsSuccess
                ? new WhatsAppAttentionSettings(WhatsAppInboxAttentionSettings.From(saved.Value.Customers),
                    WhatsAppInboxAttentionSettings.From(saved.Value.Internal))
                : saved.Error;
        });

    public Task<Result<VersionResponse>> SwitchToAssistantAsync(WhatsAppInbox inbox, Guid id, bool pinned, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "WhatsAppAttentionSwitch", async () =>
            await ChangeChatAsync(inbox, id, version, assistantMode: true, (chat, member, nowUtc) =>
            {
                if (chat.ChangeAttention(WhatsAppAttentionMode.Assistant, pinned, member, nowUtc) is { } change) chats.Add(change);
            }, ct));

    public Task<Result<ConversationAgentConfig>> GetAgentAsync(CancellationToken ct) =>
        OperationLog.RunAsync<ConversationAgentConfig>(logger, clock, "WhatsAppAgentGet", () => agent.GetAsync(ct));

    public Task<Result<ConversationAgentVersions>> SaveAgentAsync(ConversationAgentConfig config, CancellationToken ct) =>
        OperationLog.RunAsync<ConversationAgentVersions>(logger, clock, "WhatsAppAgentSave", () => agentSettings.SaveAsync(config, ct));

    public Task<Result<PagedResult<StructuredOfferFormOption>>> ListAgentFormOptionsAsync(ConversationAgentFormOptionsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<StructuredOfferFormOption>>(logger, clock, "WhatsAppAgentFormOptions",
            () => agentSettings.ListOfferFormOptionsAsync(request, ct));

    public Task<Result<ConversationAgentTestResult>> TestAgentAsync(WhatsAppInbox inbox, IReadOnlyList<string> messages, CancellationToken ct) =>
        OperationLog.RunAsync<ConversationAgentTestResult>(logger, clock, "WhatsAppAttentionTestAgent", async () =>
        {
            if (user.UserId is not { } member || Enum.IsDefined(inbox) && !await attendance.CanAttendAsync(member, inbox, ct))
                return AccessErrors.Wrong;
            var simulated = await agentSettings.TestAsync(new ConversationAgentTest(messages, (StructuredConversationInbox)inbox), ct);
            if (simulated.IsFailure || await permissions.HasPermissionAsync(member, Permissions.Forms.RecordsRead, ct)) return simulated;
            return new ConversationAgentTestResult([.. simulated.Value.Actions.Select(action => action with
            {
                Why = null,
                Used = null,
                Preview = action.Preview with { Form = action.Preview.Form is { } form ? form with { Prefill = null } : null },
            })]);
        });

    public Task<Result<VersionResponse>> PinAsync(WhatsAppInbox inbox, Guid id, bool pinned, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "WhatsAppAttentionPin", async () =>
            await ChangeChatAsync(inbox, id, version, assistantMode: false, (chat, _, _) => chat.PinAttention(pinned), ct));

    public Task<Result<VersionResponse>> ResolveAsync(WhatsAppInbox inbox, Guid id, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "WhatsAppAttentionResolve", async () =>
            await ChangeChatAsync(inbox, id, version, assistantMode: false, (chat, _, nowUtc) => chat.ResolveAttention(nowUtc), ct));

    private async Task<Result<VersionResponse>> ChangeChatAsync(WhatsAppInbox inbox, Guid id, uint version, bool assistantMode,
        Action<WhatsAppChat, Guid, DateTime> update, CancellationToken ct)
    {
        var member = user.UserId ?? throw new InvalidOperationException("An authenticated user is required.");
        var saved = await unitOfWork.ExecuteInTransactionAsync<Result<WhatsAppChat>>(async inner =>
        {
            await chats.LockAssigneesAsync([member], inner);
            if (!await attendance.CanAttendAsync(member, inbox, inner)
                || assistantMode && !await permissions.HasPermissionAsync(member, Permissions.WhatsApp.Manage, inner))
                return WhatsAppErrors.ConversationNotFound;
            if (await chats.GetForUpdateAsync(id, inbox, version, inner) is not { } chat) return WhatsAppErrors.ConversationNotFound;
            if (assistantMode && await agent.CheckCanTakeChatAsync((StructuredConversationInbox)inbox, inner) is { IsFailure: true } unavailable)
                return unavailable.Error;
            update(chat, member, clock.GetUtcNow().UtcDateTime);
            await notices.ChatAsync(chat, inner);
            return chat;
        }, CommitPolicy.OnSuccess, ct);
        return VersionResponse.Of(saved);
    }

    private async Task<Result<(WhatsAppInboxAttention Customers, WhatsAppInboxAttention Internal)>> SaveSettingsAsync(
        WhatsAppAttentionSettings request, CancellationToken ct)
    {
        var rows = await settings.ListForUpdateAsync(ct);
        var customers = ForInbox(rows, WhatsAppInbox.Customers);
        var internals = ForInbox(rows, WhatsAppInbox.Internal);
        if (customers.Version != request.Customers.Version || internals.Version != request.Internal.Version)
            return RequestErrors.ConcurrencyConflict;

        Configure(customers, request.Customers);
        Configure(internals, request.Internal);
        return (customers, internals);
    }

    private void Configure(WhatsAppInboxAttention row, WhatsAppInboxAttentionSettings request)
    {
        if (row.Configure(request.Mode, request.ReturnRule, request.IdleMinutes).IsFailure)
            throw new InvalidOperationException("The validated inbox policy is invalid.");
        if (row.Version == 0) settings.Add(row);
    }

    private static WhatsAppInboxAttention ForInbox(IReadOnlyList<WhatsAppInboxAttention> rows, WhatsAppInbox inbox) =>
        rows.SingleOrDefault(settings => settings.Inbox == inbox) ?? WhatsAppInboxAttention.Create(inbox);
}
