using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Revalida el vínculo y los permisos antes de guardar la propuesta o la respuesta de creación del turno.</summary>
internal sealed class WhatsAppAuthoringTurnWriter(IWhatsAppChatRepository chats, IWhatsAppConversationLinkRepository links,
    IWhatsAppAssistantActionRepository actions, WhatsAppAuthoringProposalWriter writer, WhatsAppAuthoringNoticeWriter notices,
    WhatsAppGuidanceWriter guidance, IPermissionService permissions, IFeatureService features, TimeProvider clock)
{
    internal Task<bool> WriteAsync(WhatsAppAuthoringRequest request, StructuredAuthoringProposal proposal,
        CultureProfile culture, Func<CancellationToken, Task<bool>> isCurrent, CancellationToken ct) =>
        WriteCoreAsync(request, isCurrent, async (chat, token) =>
            await permissions.HasPermissionAsync(request.AccountId, ManagementPermission(proposal.Kind), token)
            && await writer.WriteAsync(chat, request.Turn, proposal, culture, clock.GetUtcNow().UtcDateTime, token), ct);

    internal Task<bool> WriteNoticeAsync(WhatsAppAuthoringRequest request, StructuredAuthoringDecline decline,
        CultureProfile culture, Func<CancellationToken, Task<bool>> isCurrent, CancellationToken ct) =>
        WriteCoreAsync(request, isCurrent, async (chat, token) =>
            await IsDeclineCurrentAsync(request.AccountId, decline, token)
            && await notices.WriteAsync(chat, request.Turn, decline, culture, token), ct);

    internal Task<bool> WriteClarificationAsync(WhatsAppAuthoringRequest request, string question,
        Func<CancellationToken, Task<bool>> isCurrent, CancellationToken ct) =>
        WriteCoreAsync(request, isCurrent, async (chat, token) =>
            await CanClarifyAsync(request.AccountId, token)
            && await notices.WriteClarificationAsync(chat, request.Turn, request.AccountId, question, token), ct);

    internal Task<bool> WriteUnclearAsync(WhatsAppAuthoringRequest request,
        Func<CancellationToken, Task<bool>> isCurrent, CancellationToken ct) =>
        WriteCoreAsync(request, isCurrent, async (chat, token) =>
        {
            if (!await CanClarifyAsync(request.AccountId, token) || request.ClarificationActionId is not { } id
                || await actions.FindAsync(chat.Inbox, chat.Id, id, token) is not
                { Kind: WhatsAppAuthoringNoticeWriter.ClarificationKind, State: WhatsAppAssistantActionState.Applied } clarification
                || WhatsAppAssistantActionDetails.Read(clarification.Details)?.AuthoringQuestionFor != request.AccountId) return false;
            var response = await guidance.WriteFailureAsync(chat, request.Turn.TurnId, WhatsAppGuidanceFailure.Authoring,
                clock.GetUtcNow().UtcDateTime, token);
            return response.IsSuccess;
        }, ct);

    private async Task<bool> CanClarifyAsync(Guid owner, CancellationToken ct) =>
        await permissions.HasPermissionAsync(owner, Permissions.Forms.Manage, ct)
        || await permissions.HasPermissionAsync(owner, Permissions.Forms.CatalogsManage, ct);

    private async Task<bool> WriteCoreAsync(WhatsAppAuthoringRequest request, Func<CancellationToken, Task<bool>> isCurrent,
        Func<WhatsAppChat, CancellationToken, Task<bool>> write, CancellationToken ct)
    {
        var turn = request.Turn;
        if (await chats.GetByIdForUpdateAsync(turn.ChannelConversationId, ct) is not { } chat) return false;
        if (await actions.HasAppliedTurnAsync(chat.Id, turn.TurnId, ct)) return true;
        if (await links.GetByChatAsync(chat.Id, ct) is not { State: WhatsAppConversationLinkState.Linked } link
            || link.AccountId != request.AccountId || link.LinkedAtUtc > request.Trigger.AtUtc || !await isCurrent(ct)) return false;

        if (!await features.IsEnabledAsync("forms", ct)
            || !await permissions.HasPermissionAsync(request.AccountId, Permissions.Assistant.Use, ct)
            || !await write(chat, ct)) return false;
        if (request.Burst is { } burst) chat.CompleteAssistantBurst(burst.MessageId, burst.DueAtUtc);
        return true;
    }

    private async Task<bool> IsDeclineCurrentAsync(Guid owner, StructuredAuthoringDecline decline, CancellationToken ct) =>
        decline.Reason == StructuredAuthoringDeclineReason.Permission
            ? !await permissions.HasPermissionAsync(owner, ManagementPermission(decline.Kind), ct)
            : await permissions.HasPermissionAsync(owner, decline.Kind == StructuredAuthoringKind.Form
                ? Permissions.Forms.Read : Permissions.Forms.CatalogsRead, ct);

    private static string ManagementPermission(StructuredAuthoringKind kind) =>
        kind == StructuredAuthoringKind.Form ? Permissions.Forms.Manage : Permissions.Forms.CatalogsManage;
}
