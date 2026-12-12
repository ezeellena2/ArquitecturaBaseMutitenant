using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAssistantActionReadService(IWhatsAppAssistantActionRepository actions, WhatsAppAttendancePolicy attendance,
    ICurrentUser user, TimeProvider clock, ILogger<WhatsAppAssistantActionReadService> logger) : IWhatsAppAssistantActionReadService
{
    public Task<Result<WhatsAppAssistantActionView>> GetAsync(WhatsAppInbox inbox, Guid chatId, Guid actionId, CancellationToken ct) =>
        OperationLog.RunAsync<WhatsAppAssistantActionView>(logger, clock, "WhatsAppAssistantActionRead", async () =>
        {
            if (user.UserId is not { } member || !await attendance.CanAttendAsync(member, inbox, ct))
                return WhatsAppAssistantActionErrors.NotFound;
            if (await actions.FindAsync(inbox, chatId, actionId, ct) is not { } action ||
                !Enum.TryParse<ConversationActionKind>(action.Kind, out var kind) || !Enum.IsDefined(kind))
                return WhatsAppAssistantActionErrors.NotFound;

            var content = WhatsAppAssistantActionDetails.Read(action.Details);
            return new WhatsAppAssistantActionView(content?.CaseName, kind, content?.Why, content?.Used ?? [], content?.Text,
                action.DecidedAtUtc);
        });
}
