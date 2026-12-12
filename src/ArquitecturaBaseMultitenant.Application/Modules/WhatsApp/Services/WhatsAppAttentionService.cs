using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAttentionService(IWhatsAppAttentionRepository settings, IWhatsAppChatRepository chats,
    WhatsAppAttendancePolicy attendance, WhatsAppLiveNoticeIssuer notices, ICurrentUser user, IPermissionService permissions,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppAttentionService> logger) : IWhatsAppAttentionService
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
            await ChangeChatAsync(inbox, id, version, requireManage: true, (chat, member, nowUtc) =>
            {
                if (chat.ChangeAttention(WhatsAppAttentionMode.Assistant, pinned, member, nowUtc) is { } change) chats.Add(change);
            }, ct));

    public Task<Result<VersionResponse>> PinAsync(WhatsAppInbox inbox, Guid id, bool pinned, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "WhatsAppAttentionPin", async () =>
            await ChangeChatAsync(inbox, id, version, requireManage: false, (chat, _, _) => chat.PinAttention(pinned), ct));

    public Task<Result<VersionResponse>> ResolveAsync(WhatsAppInbox inbox, Guid id, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "WhatsAppAttentionResolve", async () =>
            await ChangeChatAsync(inbox, id, version, requireManage: false, (chat, _, nowUtc) => chat.ResolveAttention(nowUtc), ct));

    private async Task<Result<VersionResponse>> ChangeChatAsync(WhatsAppInbox inbox, Guid id, uint version, bool requireManage,
        Action<WhatsAppChat, Guid, DateTime> update, CancellationToken ct)
    {
        var member = user.UserId ?? throw new InvalidOperationException("An authenticated user is required.");
        var saved = await unitOfWork.ExecuteInTransactionAsync<Result<WhatsAppChat>>(async inner =>
        {
            await chats.LockAssigneesAsync([member], inner);
            if (!await attendance.CanAttendAsync(member, inbox, inner)
                || requireManage && !await permissions.HasPermissionAsync(member, Permissions.WhatsApp.Manage, inner))
                return WhatsAppErrors.ConversationNotFound;
            if (await chats.GetForUpdateAsync(id, inbox, version, inner) is not { } chat) return WhatsAppErrors.ConversationNotFound;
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
