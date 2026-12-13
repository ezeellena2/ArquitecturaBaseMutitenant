using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Prepara una planilla vigente de una cuenta vinculada para decidir el carril del turno.</summary>
internal sealed class WhatsAppAuthoringInputResolver(WhatsAppFormDocumentSource documents, IWhatsAppChatRepository chats,
    IWhatsAppConversationLinkRepository links, IActiveMemberPhoneReader members, IStoredFileReader files, IFileStore storage,
    ILinkedChannelCapabilityReadOnlyScope linkedScope, TimeProvider clock)
{
    internal async Task<Result<WhatsAppPreparedAuthoringInput?>> PrepareAsync(StructuredIncomingDocument incoming, CancellationToken ct)
    {
        if (await documents.FindLatestCaseInputAsync(incoming, ct) is not { } trigger || string.IsNullOrWhiteSpace(trigger.Text)
            || await FindLinkedAccountAsync(incoming, ct) is not { } owner)
            return Result.Success<WhatsAppPreparedAuthoringInput?>(null);

        var file = await files.FindActiveAsync(WhatsAppChatMediaPolicy.Use, incoming.FileId, ct);
        if (file is null || file.MediaType != FileMediaTypes.ExcelOpenXml) return Result.Success<WhatsAppPreparedAuthoringInput?>(null);
        var access = await ReadAccessAsync(owner, ct);
        if (access is null) return Result.Success<WhatsAppPreparedAuthoringInput?>(null);
        if (!access.CanUseSpreadsheet) return new WhatsAppPreparedAuthoringInput(incoming, trigger, owner, null);

        await using var input = await storage.OpenReadAsync(file.StorageKey, ct);
        if (input is null) return WhatsAppErrors.ChatFileNotFound;
        var sample = await linkedScope.RunForLinkedAccountAsync<IStructuredAuthoring, StructuredAuthoringSpreadsheetSample>(owner,
            (authoring, token) => authoring.ReadSpreadsheetAsync("whatsapp.xlsx", input, token), ct);
        if (sample.IsFailure) return sample.Error;
        var prepared = new WhatsAppPreparedAuthoringInput(incoming, trigger, owner, new(incoming.FileId, sample.Value));
        return await IsCurrentAsync(prepared, ct) ? prepared : Result.Success<WhatsAppPreparedAuthoringInput?>(null);
    }

    internal async Task<bool> IsCurrentAsync(WhatsAppPreparedAuthoringInput prepared, CancellationToken ct) =>
        await FindLinkedAccountAsync(prepared.Source, ct) == prepared.AccountId
        && await documents.FindLatestCaseInputAsync(prepared.Source, ct) == prepared.Trigger;

    private Task<Guid?> FindLinkedAccountAsync(StructuredIncomingDocument incoming, CancellationToken ct) =>
        incoming.ChannelId is { } channelId
            ? FindLinkedAccountAsync(incoming.ConversationId, channelId, incoming.ReceivedAtUtc, ct)
            : Task.FromResult<Guid?>(null);

    internal async Task<Guid?> FindLinkedAccountAsync(Guid conversationId, Guid channelId, DateTime receivedAtUtc, CancellationToken ct)
    {
        if (await chats.FindForAssistantTurnAsync(conversationId, ct) is not
            { AttentionMode: WhatsAppAttentionMode.Assistant, AssistantTeamMenuOutboxId: null } chat
            || chat.ChannelId != channelId || !chat.IsWindowOpen(clock.GetUtcNow().UtcDateTime))
            return null;

        var phone = PhoneNumber.Create(chat.WaId);
        if (phone.IsFailure || await members.FindMemberUserIdAsync(phone.Value, ct) is not { } owner) return null;
        return await links.IsLinkedAsync(chat.Id, owner, receivedAtUtc, ct) ? owner : null;
    }

    internal async Task<bool> CanAskAsync(Guid owner, CancellationToken ct) => await ReadAccessAsync(owner, ct) is not null;

    private async Task<AuthoringAccess?> ReadAccessAsync(Guid owner, CancellationToken ct)
    {
        var granted = await linkedScope.RunForLinkedAccountAsync<IPermissionService, AuthoringAccess?>(owner, async (permissions, token) =>
        {
            if (!await permissions.HasPermissionAsync(owner, Permissions.Assistant.Use, token)) return Result.Success<AuthoringAccess?>(null);
            return new AuthoringAccess(await permissions.HasPermissionAsync(owner, Permissions.Forms.CatalogsManage, token)
                || await permissions.HasPermissionAsync(owner, Permissions.Forms.Manage, token));
        }, ct);
        return granted.IsSuccess ? granted.Value : null;
    }

    private sealed record AuthoringAccess(bool CanUseSpreadsheet);
}

internal sealed record WhatsAppPreparedAuthoringInput(StructuredIncomingDocument Source, ConversationTurnMessage Trigger, Guid AccountId,
    StructuredAuthoringSpreadsheetInput? Spreadsheet);
