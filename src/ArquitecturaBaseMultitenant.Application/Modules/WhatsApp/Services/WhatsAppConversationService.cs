using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Las bandejas Clientes e Internos de la organización del claim (ADR 0038). Un chat se toma bajo el lock de su fila: si
/// otra persona lo tomó antes, el segundo recibe TakenByOther y su mensaje no sale. Responder un chat sin tomar lo toma.
/// Las notas nunca salen a Meta. Pasar a un equipo lo deja sin tomar en ese equipo; pasar a una persona, tomado por ella.
/// </summary>
internal sealed class WhatsAppConversationService(WhatsAppConversationEditor editor, WhatsAppTransferOptionsBuilder options,
    WhatsAppConversationResponseBuilder responses, IWhatsAppAssistantTurnReader assistant, IFeatureService features,
    WhatsAppDocumentActionPolicy documents, IUnitOfWork unitOfWork, IRequestValidator validator, TimeProvider clock,
    ILogger<WhatsAppConversationService> logger)
    : IWhatsAppConversationService, IWhatsAppUntakenService
{
    public Task<Result<WhatsAppConversationListResponse>> ListAsync(WhatsAppInbox? inbox, WhatsAppConversationListRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppConversationListResponse>(logger, clock, "WhatsAppConversationList", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await responses.ListAsync(Box(inbox), request, cancellationToken);
        });

    public Task<Result<WhatsAppConversationResponse>> GetAsync(WhatsAppInbox? inbox, Guid id, WhatsAppConversationMessagesRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppConversationResponse>(logger, clock, "WhatsAppConversationGet", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var box = Box(inbox);
            var conversation = await responses.ConversationOrNotFoundAsync(box, id, request, cancellationToken);
            if (conversation.IsFailure) return conversation;

            var assistantEnabled = await features.IsEnabledAsync("assistant", cancellationToken);
            var draft = assistantEnabled && conversation.Value.Conversation.AttentionMode == WhatsAppAttentionMode.Person
                ? await assistant.FindDraftAsync(box, id, cancellationToken) : null;
            var suggestions = await assistant.ListFormSuggestionsAsync(box, id, WhatsAppFormSuggestionKind.Operator,
                clock.GetUtcNow().UtcDateTime - WhatsAppChatBase.Window, cancellationToken, includeAssistant: !assistantEnabled,
                includeDocuments: await documents.CanReadAsync(box, cancellationToken));
            return conversation.Value with { AssistantDraft = draft, Suggestions = suggestions.Count == 0 ? null : suggestions };
        });

    public Task<Result<WhatsAppConversationRowResponse>> TakeAsync(WhatsAppInbox? inbox, Guid id, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppConversationRowResponse>(logger, clock, "WhatsAppConversationTake", async () =>
        {
            var box = Box(inbox);
            var saved = await unitOfWork.ExecuteInTransactionAsync(ct => editor.TakeAsync(box, id, ct), CommitPolicy.OnSuccess, cancellationToken);
            return saved.IsFailure ? saved.Error : await responses.RowOrNotFoundAsync(box, id, cancellationToken);
        });

    public Task<Result<WhatsAppChatMessageResponse>> SendAsync(WhatsAppInbox? inbox, Guid id, SendWhatsAppMessageRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppChatMessageResponse>(logger, clock, "WhatsAppConversationSend", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await unitOfWork.ExecuteInTransactionAsync(ct => editor.SendAsync(Box(inbox), id, request, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<WhatsAppChatMessageResponse>> AddNoteAsync(WhatsAppInbox? inbox, Guid id, AddWhatsAppNoteRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppChatMessageResponse>(logger, clock, "WhatsAppConversationAddNote", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await unitOfWork.ExecuteInTransactionAsync(ct => editor.AddNoteAsync(Box(inbox), id, request, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<WhatsAppConversationRowResponse>> TransferAsync(WhatsAppInbox? inbox, Guid id, TransferWhatsAppConversationRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppConversationRowResponse>(logger, clock, "WhatsAppConversationTransfer", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var box = Box(inbox);
            var saved = await unitOfWork.ExecuteInTransactionAsync(ct => editor.TransferAsync(box, id, request, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            return saved.IsFailure ? saved.Error : await responses.RowOrNotFoundAsync(box, id, cancellationToken);
        });

    public Task<Result<PagedResult<WhatsAppTemplateOptionResponse>>> ListTemplateOptionsAsync(WhatsAppInbox? inbox, Guid id,
        WhatsAppTemplateOptionListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppTemplateOptionResponse>>(logger, clock, "WhatsAppConversationListTemplateOptions", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await responses.TemplateOptionsOrNotFoundAsync(Box(inbox), id, request, cancellationToken);
        });

    /// <summary>Una plantilla aprobada en la cuenta del número, en cualquier momento: la toma quien la manda y queda en la conversación con sus valores.</summary>
    public Task<Result<WhatsAppChatMessageResponse>> SendTemplateAsync(WhatsAppInbox? inbox, Guid id, SendWhatsAppTemplateRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppChatMessageResponse>(logger, clock, "WhatsAppConversationSendTemplate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await unitOfWork.ExecuteInTransactionAsync(ct => editor.SendTemplateAsync(Box(inbox), id, request, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<PagedResult<WhatsAppTransferTeamResponse>>> ListTransferTeamsAsync(WhatsAppInbox? inbox, Guid id,
        WhatsAppTransferOptionListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppTransferTeamResponse>>(logger, clock, "WhatsAppConversationListTransferTeams", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await options.TeamsAsync(Box(inbox), id, request, cancellationToken);
        });

    public Task<Result<PagedResult<WhatsAppTransferPersonResponse>>> ListTransferPeopleAsync(WhatsAppInbox? inbox, Guid id,
        WhatsAppTransferOptionListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppTransferPersonResponse>>(logger, clock, "WhatsAppConversationListTransferPeople", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await options.PeopleAsync(Box(inbox), id, request, cancellationToken);
        });

    public Task<Result<WhatsAppUntakenResponse>> GetUntakenAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppUntakenResponse>(logger, clock, "WhatsAppConversationGetUntaken", async () =>
            await responses.UntakenAsync(cancellationToken));

    public Task<Result<PagedResult<WhatsAppReferenceResponse>>> ListInboxTeamsAsync(WhatsAppInbox? inbox, WhatsAppInboxTeamListRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppReferenceResponse>>(logger, clock, "WhatsAppConversationInboxTeams", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await options.InboxTeamsAsync(Box(inbox), request, cancellationToken);
        });

    /// <summary>
    /// Marca como revisado un envío «Sin confirmar» (ADR 0066 §2), con quién y cuándo, bajo el lock de la conversación: lo hace
    /// cualquiera que puede enviar en la bandeja, sin tomarla. Revisar dos veces devuelve la primera revisión; no reenvía.
    /// </summary>
    public Task<Result<WhatsAppChatMessageResponse>> ReviewAsync(WhatsAppInbox? inbox, Guid id, Guid messageId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppChatMessageResponse>(logger, clock, "WhatsAppConversationReview", async () =>
        {
            var box = Box(inbox);
            var saved = await unitOfWork.ExecuteInTransactionAsync(ct => editor.ReviewAsync(box, id, messageId, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            return saved.IsFailure ? saved.Error : await responses.MessageOrNotFoundAsync(box, id, messageId, cancellationToken);
        });

    private static WhatsAppInbox Box(WhatsAppInbox? inbox) => inbox ?? throw new InvalidOperationException("The organization inbox is required.");
}
