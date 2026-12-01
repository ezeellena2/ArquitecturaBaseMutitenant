using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Puerto neutral del núcleo: el nombre y el correo principal de los operadores de Plataforma pedidos, en lote, para una
/// página ya autorizada. Solo figura un operador activo: ni una persona, ni un operador con la invitación sin aceptar,
/// suspendido o con la baja pedida o empezada. Es también lo que decide quién puede integrar un equipo de Plataforma, así lo
/// que se muestra y lo que se valida es lo mismo (KAN-61).
/// </summary>
public interface IPlatformOperatorDisplayReader
{
    Task<IReadOnlyList<PlatformOperatorDisplayRow>> ListAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
