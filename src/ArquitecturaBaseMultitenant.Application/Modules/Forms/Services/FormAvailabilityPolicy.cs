using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// El único filtro de disponibilidad de un formulario (E17, B2): se ofrece, se manda y se encuentra solo con una versión activa y
/// sin baja. Lo borrado ni llega hasta acá, porque el filtro <c>SoftDelete</c> lo saca de toda lectura. Decide en memoria; el mismo
/// filtro en SQL es privado de los readers (<c>FormAvailabilityQueryFilters</c>), porque Application no expone expresiones, y una
/// prueba compara los dos. Toda etapa que ofrezca formularios usa este par, nunca una condición propia. Dar de baja no toca lo que
/// ya se mandó: un envío abierto se sigue respondiendo con su versión, y la respuesta se guarda con su número.
/// </summary>
internal static class FormAvailabilityPolicy
{
    /// <summary>Si el formulario se puede ofrecer: tiene versión activa y no está dado de baja.</summary>
    public static bool IsAvailable(Guid? activeVersionId, DateTime? deactivatedAtUtc) =>
        activeVersionId is not null && deactivatedAtUtc is null;

    /// <summary>Lo mismo, con la fila de estado del formulario.</summary>
    public static bool IsAvailable(FormDefinitionState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return IsAvailable(state.ActiveVersionId, state.DeactivatedAtUtc);
    }
}
