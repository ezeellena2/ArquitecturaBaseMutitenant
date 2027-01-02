using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>La pregunta de un empleado desde el WhatsApp interno: decidir si es para su Asistente, hacerla y entregar la respuesta.</summary>
public interface IWhatsAppPersonQuestionService : IQueuedMessageConsumer<AskWhatsAppPersonQuestion>,
    IQueuedMessageConsumer<DeliverWhatsAppPersonAnswer>, IQueuedMessageConsumer<ResumeWhatsAppPersonQuestion>
{
    /// <summary>True si la ráfaga quedó atendida. False si sigue con quien contesta hoy, haya recibido o no un aviso.</summary>
    Task<bool> TryTakeBurstAsync(WhatsAppChat chat, RunWhatsAppAssistantTurn burst, CancellationToken ct);
}
