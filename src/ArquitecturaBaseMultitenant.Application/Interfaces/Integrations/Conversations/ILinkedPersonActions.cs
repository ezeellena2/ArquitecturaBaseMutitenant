using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

/// <summary>
/// El canal confirma una propuesta de la persona vinculada. Se llama dentro de su alcance (<c>ILinkedAccountScope</c>), sin una
/// transacción abierta y después de comprobar el vínculo y el chat, que son del canal. Lo implementa el Asistente: sin él, el canal
/// no ofrece confirmar.
/// </summary>
public interface ILinkedPersonActions
{
    /// <summary>
    /// Guarda la propuesta una sola vez, con la misma clave de intento que usaría la aplicación. Repetirlo devuelve que ya estaba
    /// hecho. Lo que exige pantalla no se guarda.
    /// </summary>
    Task<Result<LinkedPersonActionResult>> ConfirmAsync(Guid proposalId, CancellationToken ct);
}
