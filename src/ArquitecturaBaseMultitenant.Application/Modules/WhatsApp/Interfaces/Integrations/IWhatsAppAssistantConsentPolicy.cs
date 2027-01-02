using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>
/// Comprueba dentro de la transacción que la cuenta conserva el período y teléfono de Internos, los dos módulos,
/// la habilitación de la organización, los permisos y que el aviso de IA que leyó sea el vigente.
/// </summary>
public interface IWhatsAppAssistantConsentPolicy
{
    /// <summary>Si la organización se lo ofrece hoy a esa cuenta, aunque todavía no lo haya permitido.</summary>
    Task<bool> IsOfferedAsync(Guid organizationId, Guid userId, CancellationToken ct);

    Task<Result> CheckAsync(Guid organizationId, Guid userId, Guid periodId, Guid phoneId, string noticeVersion, CancellationToken ct);

    /// <summary>«Permitir» acepta también el aviso, en la misma transacción. Se llama después de <see cref="CheckAsync"/>.</summary>
    Task AcceptNoticeAsync(Guid userId, Access access, string noticeVersion, CancellationToken ct);

    /// <summary>El aviso vigente para mostrarlo; null sin el módulo Asistente.</summary>
    string? NoticeVersion { get; }
}
