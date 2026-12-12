using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAssistantTurnPolicy(WhatsAppModulePolicy modules)
{
    internal async Task<bool> CanRunAsync(CancellationToken ct) =>
        await modules.IsCurrentEnabledAsync(ct) && await modules.IsAssistantCurrentEnabledAsync(ct);

    internal static bool IsCurrent(WhatsAppChat chat, RunWhatsAppAssistantTurn message) =>
        chat.AssistantTeamMenuOutboxId is null && chat.IsAssistantBurstCurrent(message.MessageId, message.DueAtUtc, message.Manual);
}
