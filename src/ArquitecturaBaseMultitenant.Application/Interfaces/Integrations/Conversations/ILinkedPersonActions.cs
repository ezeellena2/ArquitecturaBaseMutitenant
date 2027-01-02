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
    /// <summary>La instalación ya puede ofrecer y confirmar cambios desde un canal (ADR 0060).</summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Guarda la propuesta una sola vez, con la misma clave de intento que usaría la aplicación. Repetirlo devuelve que ya estaba
    /// hecho. Lo que exige pantalla no se guarda. <paramref name="channelAllowed"/> se mira justo antes de guardar: el vínculo y el chat
    /// son del canal. Con otro guardado en curso devuelve <c>RequestErrors.InProgress</c>: se reintenta.
    /// </summary>
    Task<Result<LinkedPersonActionResult>> ConfirmAsync(Guid proposalId, Func<CancellationToken, Task<bool>> channelAllowed, CancellationToken ct);

    /// <summary>Dice si ya está hecha o si todavía se puede confirmar, sin guardar nada.</summary>
    Task<Result<LinkedPersonActionResult>> ReviewAsync(Guid proposalId, CancellationToken ct);
}
