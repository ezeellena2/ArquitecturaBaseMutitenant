using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>
/// Comprueba dentro de la transacción que la cuenta conserva el período y teléfono de Internos, los dos módulos,
/// la habilitación de la organización, los permisos y la aceptación de la versión vigente del aviso de IA.
/// </summary>
public interface IWhatsAppAssistantConsentPolicy
{
    Task<Result> CheckAsync(Guid organizationId, Guid userId, Guid periodId, Guid phoneId, string noticeVersion, CancellationToken ct);
}
