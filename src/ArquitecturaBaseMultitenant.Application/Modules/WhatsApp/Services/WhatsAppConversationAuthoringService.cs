using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Gestiona las propuestas de creación por WhatsApp y sus aclaraciones para mensajes y documentos vinculados.</summary>
internal sealed class WhatsAppConversationAuthoringService(WhatsAppAuthoringContextResolver context, IConversationAuthoringAgent agent,
    WhatsAppAuthoringTurnWriter writer, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppConversationAuthoringService> logger)
    : IWhatsAppConversationAuthoringService
{
    public Task<bool> TryApplyDocumentAsync(StructuredIncomingDocument incoming, CancellationToken ct) =>
        OperationLog.RunValueAsync(logger, clock, "ProposeWhatsAppDocumentAuthoring", async () =>
        {
            if (await context.HasAppliedAsync(incoming.ConversationId, incoming.MessageId, ct)) return true;
            return await context.ReadDocumentAsync(incoming, ct) is { } request && await RunAsync(request, ct);
        });

    public Task<bool> TryApplyTurnAsync(RunWhatsAppAssistantTurn message, WhatsAppPreparedConversationTurn prepared, CancellationToken ct) =>
        OperationLog.RunValueAsync(logger, clock, "ProposeWhatsAppMessageAuthoring", async () =>
        {
            if (await context.HasAppliedAsync(message.ChatId, message.MessageId, ct)) return true;
            return await context.ReadMessageAsync(message, prepared, ct) is { } request && await RunAsync(request, ct);
        });

    private async Task<bool> RunAsync(WhatsAppAuthoringRequest request, CancellationToken ct)
    {
        Task<bool> RevalidateAsync(CancellationToken token) => context.IsCurrentAsync(request, token);
        var outcome = await agent.ProposeAsync(request.Turn, request.AccountId, request.Document?.Spreadsheet, request.Previous?.Draft,
            request.ClarificationActionId is not null, RevalidateAsync, ct);
        if (outcome.IsFailure && outcome.Error.Code == ConversationAgentErrors.RetryableCode)
            throw new InvalidOperationException("The authoring turn is still being processed.");
        if (outcome.IsFailure || outcome.Value is { Draft: null, Decline: null, Clarification: null, Handoff: false }) return false;
        if (outcome.Value.Handoff && request.ClarificationActionId is not null)
        {
            // El contrato previo marcaba como pase la ambigüedad que persistía después de la primera aclaración.
            var guided = await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
                await writer.WriteUnclearAsync(request, RevalidateAsync, token), CommitPolicy.OnSuccess, ct);
            return guided.IsSuccess && guided.Value;
        }
        if (outcome.Value.Clarification is { } question && request.ClarificationActionId is null)
        {
            var asked = await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
                await writer.WriteClarificationAsync(request, question, RevalidateAsync, token), CommitPolicy.OnSuccess, ct);
            return asked.IsSuccess && asked.Value;
        }
        var culture = await context.ReadCultureAsync(request.Chat, ct);
        if (outcome.Value.Decline is { } decline)
        {
            var notice = await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
                await writer.WriteNoticeAsync(request, decline, culture, RevalidateAsync, token), CommitPolicy.OnSuccess, ct);
            return notice.IsSuccess && notice.Value;
        }
        if (outcome.Value.Draft is not { } draft) return false;
        var spreadsheet = draft.SpreadsheetAttachmentId is { } file && request.Document?.Spreadsheet?.AttachmentId == file
            ? new StructuredAuthoringSpreadsheet(request.AccountId, request.Turn.ChannelConversationId, request.Trigger.Id, file) : null;
        if (draft.Kind == StructuredAuthoringKind.CatalogImport && (draft.CatalogId is null || spreadsheet is null)) return false;
        var proposal = new StructuredAuthoringProposal(Guid.CreateVersion7(), request.Turn.TurnId, request.AccountId, request.Trigger.AtUtc,
            StructuredAuthoringChannel.WhatsApp, draft.Kind, draft.Content, draft.Draft, draft.CatalogId)
        {
            Spreadsheet = spreadsheet,
            SpreadsheetColumns = draft.SpreadsheetColumns,
            SpreadsheetHasHeaderRow = draft.SpreadsheetHasHeaderRow,
        };
        var stored = await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
            await writer.WriteAsync(request, proposal, culture, RevalidateAsync, token), CommitPolicy.OnSuccess, ct);
        return stored.IsSuccess && stored.Value;
    }
}
