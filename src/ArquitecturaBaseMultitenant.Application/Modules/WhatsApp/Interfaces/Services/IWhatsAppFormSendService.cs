using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Lista y manda formularios publicados desde una conversación de Clientes o Internos de la organización (E14, §6.6 y B8).</summary>
public interface IWhatsAppFormSendService
{
    Task<Result<WhatsAppSendableFormsResponse>> ListFormsAsync(
        WhatsAppInbox inbox,
        Guid conversationId,
        WhatsAppSendableFormListRequest request,
        CancellationToken cancellationToken);

    Task<Result<SendWhatsAppFormResponse>> SendFormAsync(
        WhatsAppInbox inbox,
        Guid conversationId,
        SendWhatsAppFormRequest request,
        CancellationToken cancellationToken);
}
