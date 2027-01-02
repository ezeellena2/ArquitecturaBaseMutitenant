using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Lo que muestra cada pantalla del permiso: Mi cuenta en Empresa, Mensajes en Personal y la ficha de un miembro.</summary>
public interface IWhatsAppAssistantConsentReadService
{
    Task<Result<WhatsAppAssistantConsentResponse>> GetOwnAsync(CancellationToken ct);
    Task<Result<PersonalWhatsAppAssistantConsentResponse>> GetLinkAsync(Guid linkId, CancellationToken ct);
    Task<Result<WhatsAppMemberAssistantResponse>> GetMemberAsync(Guid memberId, CancellationToken ct);
}
