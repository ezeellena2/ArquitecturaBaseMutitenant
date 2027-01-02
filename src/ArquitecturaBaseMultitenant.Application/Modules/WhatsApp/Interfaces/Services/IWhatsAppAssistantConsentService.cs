using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Permite o corta desde la sesión de la aplicación. Un administrador solo puede cortar.</summary>
public interface IWhatsAppAssistantConsentService
{
    Task<Result> UpdatePhoneAsync(UpdateWhatsAppAssistantPhoneRequest request, CancellationToken ct);
    Task<Result> UpdateLinkAsync(Guid linkId, UpdateWhatsAppAssistantLinkRequest request, CancellationToken ct);
    Task<Result> SetPhoneAsync(Guid phoneId, bool allowed, string? noticeVersion, CancellationToken ct);
    Task<Result> SetLinkAsync(Guid linkId, bool allowed, string? noticeVersion, CancellationToken ct);
    Task<Result> RevokeMemberAsync(Guid memberId, CancellationToken ct);
}
