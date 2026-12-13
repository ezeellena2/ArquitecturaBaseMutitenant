using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppSuggestionService(WhatsAppFormIssuer forms, WhatsAppSuggestionWriter suggestions,
    WhatsAppLiveNoticeIssuer notices, IFeatureService features, WhatsAppDocumentActionPolicy documents, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<WhatsAppSuggestionService> logger) : IWhatsAppSuggestionService
{
    public Task<Result<SendWhatsAppFormResponse>> SendAsync(WhatsAppInbox inbox, Guid chatId, Guid suggestionId,
        IReadOnlyList<Guid>? fieldIds, CancellationToken ct) =>
        OperationLog.RunAsync<SendWhatsAppFormResponse>(logger, clock, "SendWhatsAppFormSuggestion", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<SendWhatsAppFormResponse>>(async token =>
            {
                var chat = await forms.LockForAttendanceAsync(inbox, chatId, token);
                if (chat.IsFailure) return chat.Error;
                var now = clock.GetUtcNow().UtcDateTime;
                var suggestion = await LockOperatorSuggestionAsync(chat.Value, suggestionId, now, token);
                if (suggestion.IsFailure) return suggestion.Error;
                var verified = await forms.VerifyAttendanceLockedAsync(chat.Value, token);
                return verified.IsFailure ? verified.Error : await suggestions.IssueOperatorAsync(verified.Value, suggestion.Value, fieldIds, now, token);
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> DismissAsync(WhatsAppInbox inbox, Guid chatId, Guid suggestionId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "DismissWhatsAppFormSuggestion", () => unitOfWork.ExecuteInTransactionAsync<Result>(async token =>
        {
            var chat = await forms.LockForAttendanceAsync(inbox, chatId, token);
            if (chat.IsFailure) return chat.Error;
            var now = clock.GetUtcNow().UtcDateTime;
            var found = await LockOperatorSuggestionAsync(chat.Value, suggestionId, now, token);
            if (found.IsFailure) return found.Error;
            var recipientKind = inbox == WhatsAppInbox.Customers ? StructuredRecipientKind.Contact : StructuredRecipientKind.Member;
            var dismissed = await suggestions.DismissOperatorAsync(found.Value, recipientKind, now, token);
            if (dismissed.IsFailure) return dismissed.Error;
            await notices.OrganizationAsync([chatId], token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct));

    private async Task<Result<WhatsAppLockedSuggestion>> LockOperatorSuggestionAsync(WhatsAppChat chat, Guid suggestionId, DateTime nowUtc,
        CancellationToken ct)
    {
        var found = await suggestions.LockAsync(chat.Id, suggestionId, StructuredSuggestionMode.Always, nowUtc, ct,
            includeAssistant: !await features.IsEnabledAsync("assistant", ct));
        if (found.IsFailure) return found;
        if (found.Value.Payload.SourceDocument is not null && !await documents.CanReadAsync(chat.Inbox, ct))
            return WhatsAppErrors.ConversationNotFound;
        return chat.TakenAtUtc > found.Value.Action.DecidedAtUtc ? WhatsAppErrors.SuggestionConversationChanged : found;
    }
}
