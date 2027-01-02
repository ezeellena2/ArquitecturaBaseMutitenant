using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

/// <summary>
/// El Asistente dice si la organización activa ofrece preguntar desde el canal a esa cuenta y qué le falta para permitirlo.
/// Recibe la cuenta porque también decide desde su espacio Personal. El canal comprueba antes a quién pertenece la sesión.
/// </summary>
public interface IEmployeeAssistantConsent
{
    /// <summary>La versión vigente del aviso de IA, que la pantalla muestra antes de «Permitir».</summary>
    string NoticeVersion { get; }

    /// <summary>
    /// Si la instalación y la organización del alcance lo tienen prendido, sin mirar a nadie. Sirve en un trabajo de la cola, que entra a la
    /// organización sin decir su clase y ahí no puede resolver permisos. No autoriza nada.
    /// </summary>
    Task<bool> IsEnabledAsync(CancellationToken ct);

    Task<bool> IsOfferedAsync(Guid userId, CancellationToken ct);

    /// <summary>Además de ofrecerse, no puede tener documentos legales pendientes y el aviso que leyó tiene que ser el vigente.</summary>
    Task<Result> CheckAsync(Guid userId, string noticeVersion, CancellationToken ct);

    /// <summary>
    /// Deja aceptado el aviso en la transacción de quien llama, con el mismo toque que permite el canal. Quien llama ya lo comprobó
    /// con <see cref="CheckAsync"/>. No depende del espacio activo, porque en Personal el Asistente puede no estar disponible.
    /// </summary>
    Task AcceptNoticeAsync(Guid userId, Access access, string noticeVersion, CancellationToken ct);
}
