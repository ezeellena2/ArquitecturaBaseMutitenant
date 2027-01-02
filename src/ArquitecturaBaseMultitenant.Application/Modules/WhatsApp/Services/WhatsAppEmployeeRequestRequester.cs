using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Lo que un empleado puede pedir desde Internos antes de que conteste quien atiende: preguntarle a su Asistente o armar algo.</summary>
internal sealed class WhatsAppEmployeeRequestRequester(IWhatsAppPersonQuestionService questions, IWhatsAppConversationAuthoringService authoring)
{
    internal Task<bool> TryAskAsync(WhatsAppChat chat, RunWhatsAppAssistantTurn burst, CancellationToken ct) => questions.TryTakeBurstAsync(chat, burst, ct);

    internal Task<bool> TryAuthorAsync(RunWhatsAppAssistantTurn burst, WhatsAppPreparedConversationTurn turn, CancellationToken ct) =>
        authoring.TryApplyTurnAsync(burst, turn, ct);
}
