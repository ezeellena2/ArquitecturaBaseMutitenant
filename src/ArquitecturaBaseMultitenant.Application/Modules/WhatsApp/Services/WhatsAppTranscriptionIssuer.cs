using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Deja un audio entrante esperando su transcripción y, si la organización no tiene un turno vigente en la cola de
/// transcripciones, encola uno (ADR 0080, KAN-706), en la unidad de trabajo del llamador: 200 audios dejan 200 filas y un solo
/// turno. Si la transacción no se confirma, la marca queda sin turno hasta que vence y lo retoma el rescate.
/// </summary>
internal sealed class WhatsAppTranscriptionIssuer(IWhatsAppChatRepository chats, IOrganizationTurnQueue turns,
    WhatsAppModulePolicy modules, TimeProvider clock)
{
    /// <summary>Con <paramref name="audio"/> nulo, lo lee de la conversación; si no es un audio entrante sin transcribir, no hace nada.</summary>
    internal async Task ScheduleAsync(Guid organizationId, WhatsAppChatMessage? audio, Guid chatId, Guid messageId, CancellationToken ct)
    {
        if (!await modules.IsAssistantCurrentEnabledAsync(ct)) return;
        var message = audio ?? await chats.GetMessageAsync(chatId, messageId, ct);
        if (message is null || !message.AwaitTranscription(clock.GetUtcNow().UtcDateTime)) return;
        await turns.TrySendAsync(id => new TranscribeWhatsAppChatAudios(organizationId, id), TimeSpan.Zero, ct);
    }
}
