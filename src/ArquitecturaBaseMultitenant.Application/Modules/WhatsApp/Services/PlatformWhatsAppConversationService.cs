using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Las consultas al número de Plataforma (ADR 0038, precisión del 03/10), con las mismas reglas que las bandejas de la
/// organización: tomar bajo lock, responder dentro de las 24 horas, notas que no salen y pasar a un equipo de operadores o a
/// un operador. La cuenta del número va solo a quien puede ver cuentas.
/// </summary>
internal sealed class PlatformWhatsAppConversationService(WhatsAppConversationEditor editor, WhatsAppTransferOptionsBuilder options,
    WhatsAppConversationResponseBuilder responses, IUnitOfWork unitOfWork, IRequestValidator validator, TimeProvider clock,
    ILogger<PlatformWhatsAppConversationService> logger)
    : IPlatformWhatsAppConversationService
{
    public Task<Result<WhatsAppConversationListResponse>> ListAsync(WhatsAppInbox? inbox, WhatsAppConversationListRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppConversationListResponse>(logger, clock, "PlatformWhatsAppConversationList", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await responses.ListAsync(null, request, cancellationToken);
        });

    public Task<Result<WhatsAppConversationResponse>> GetAsync(WhatsAppInbox? inbox, Guid id, WhatsAppConversationMessagesRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppConversationResponse>(logger, clock, "PlatformWhatsAppConversationGet", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await responses.ConversationOrNotFoundAsync(null, id, request, cancellationToken);
        });

    public Task<Result<WhatsAppConversationRowResponse>> TakeAsync(WhatsAppInbox? inbox, Guid id, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppConversationRowResponse>(logger, clock, "PlatformWhatsAppConversationTake", async () =>
        {
            var saved = await unitOfWork.ExecuteInTransactionAsync(ct => editor.TakeAsync(null, id, ct), CommitPolicy.OnSuccess, cancellationToken);
            return saved.IsFailure ? saved.Error : await responses.RowOrNotFoundAsync(null, id, cancellationToken);
        });

    public Task<Result<WhatsAppChatMessageResponse>> SendAsync(WhatsAppInbox? inbox, Guid id, SendWhatsAppMessageRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppChatMessageResponse>(logger, clock, "PlatformWhatsAppConversationSend", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await unitOfWork.ExecuteInTransactionAsync(ct => editor.SendAsync(null, id, request, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<WhatsAppChatMessageResponse>> AddNoteAsync(WhatsAppInbox? inbox, Guid id, AddWhatsAppNoteRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppChatMessageResponse>(logger, clock, "PlatformWhatsAppConversationAddNote", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await unitOfWork.ExecuteInTransactionAsync(ct => editor.AddNoteAsync(null, id, request, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<WhatsAppConversationRowResponse>> TransferAsync(WhatsAppInbox? inbox, Guid id, TransferWhatsAppConversationRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppConversationRowResponse>(logger, clock, "PlatformWhatsAppConversationTransfer", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync(ct => editor.TransferAsync(null, id, request, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            return saved.IsFailure ? saved.Error : await responses.RowOrNotFoundAsync(null, id, cancellationToken);
        });

    public Task<Result<PagedResult<WhatsAppTemplateOptionResponse>>> ListTemplateOptionsAsync(WhatsAppInbox? inbox, Guid id,
        WhatsAppTemplateOptionListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppTemplateOptionResponse>>(logger, clock, "PlatformWhatsAppConversationListTemplateOptions", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await responses.TemplateOptionsOrNotFoundAsync(null, id, request, cancellationToken);
        });

    /// <summary>Una plantilla «Para consultas» aprobada en la cuenta del número de Plataforma, en cualquier momento.</summary>
    public Task<Result<WhatsAppChatMessageResponse>> SendTemplateAsync(WhatsAppInbox? inbox, Guid id, SendWhatsAppTemplateRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppChatMessageResponse>(logger, clock, "PlatformWhatsAppConversationSendTemplate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await unitOfWork.ExecuteInTransactionAsync(ct => editor.SendTemplateAsync(null, id, request, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<PagedResult<WhatsAppTransferTeamResponse>>> ListTransferTeamsAsync(WhatsAppInbox? inbox, Guid id,
        WhatsAppTransferOptionListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppTransferTeamResponse>>(logger, clock, "PlatformWhatsAppConversationListTransferTeams", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await options.TeamsAsync(null, id, request, cancellationToken);
        });

    public Task<Result<PagedResult<WhatsAppTransferPersonResponse>>> ListTransferPeopleAsync(WhatsAppInbox? inbox, Guid id,
        WhatsAppTransferOptionListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppTransferPersonResponse>>(logger, clock, "PlatformWhatsAppConversationListTransferPeople", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await options.PeopleAsync(null, id, request, cancellationToken);
        });

    public Task<Result<PagedResult<WhatsAppReferenceResponse>>> ListInboxTeamsAsync(WhatsAppInbox? inbox, WhatsAppInboxTeamListRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppReferenceResponse>>(logger, clock, "PlatformWhatsAppConversationInboxTeams", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await options.InboxTeamsAsync(null, request, cancellationToken);
        });

    /// <summary>
    /// Marca como revisado un envío «Sin confirmar» (ADR 0066 §2), con quién y cuándo, bajo el lock de la conversación: lo hace
    /// cualquiera que puede enviar en la bandeja, sin tomarla. Revisar dos veces devuelve la primera revisión; no reenvía.
    /// </summary>
    public Task<Result<WhatsAppChatMessageResponse>> ReviewAsync(WhatsAppInbox? inbox, Guid id, Guid messageId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppChatMessageResponse>(logger, clock, "PlatformWhatsAppConversationReview", async () =>
        {
            var saved = await unitOfWork.ExecuteInTransactionAsync(ct => editor.ReviewAsync(null, id, messageId, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            return saved.IsFailure ? saved.Error : await responses.MessageOrNotFoundAsync(null, id, messageId, cancellationToken);
        });
}
