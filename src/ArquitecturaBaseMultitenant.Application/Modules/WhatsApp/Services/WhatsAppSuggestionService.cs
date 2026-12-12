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
    WhatsAppLiveNoticeIssuer notices, IFeatureService features, IUnitOfWork unitOfWork, TimeProvider clock,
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
                var suggestion = await LockOperatorSuggestionAsync(chatId, suggestionId, now, token);
                if (suggestion.IsFailure) return suggestion.Error;
                if (chat.Value.TakenAtUtc > suggestion.Value.Action.DecidedAtUtc) return WhatsAppErrors.SuggestionConversationChanged;
                var verified = await forms.VerifyAttendanceLockedAsync(chat.Value, token);
                return verified.IsFailure ? verified.Error : await suggestions.IssueOperatorAsync(verified.Value, suggestion.Value, fieldIds, now, token);
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> DismissAsync(WhatsAppInbox inbox, Guid chatId, Guid suggestionId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "DismissWhatsAppFormSuggestion", () => unitOfWork.ExecuteInTransactionAsync<Result>(async token =>
        {
            var chat = await forms.LockForAttendanceAsync(inbox, chatId, token);
            if (chat.IsFailure) return chat.Error;
            var now = clock.GetUtcNow().UtcDateTime;
            var found = await LockOperatorSuggestionAsync(chatId, suggestionId, now, token);
            if (found.IsFailure) return found.Error;
            found.Value.Action.TryConsolidate(now);
            await notices.OrganizationAsync([chatId], token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct));

    private async Task<Result<WhatsAppLockedSuggestion>> LockOperatorSuggestionAsync(Guid chatId, Guid suggestionId, DateTime nowUtc, CancellationToken ct) =>
        await suggestions.LockAsync(chatId, suggestionId, StructuredSuggestionMode.Always, nowUtc, ct,
            includeAssistant: !await features.IsEnabledAsync("assistant", ct));
}
