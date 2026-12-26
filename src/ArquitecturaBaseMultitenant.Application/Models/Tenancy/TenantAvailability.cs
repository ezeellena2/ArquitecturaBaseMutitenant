using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Models.Tenancy;

/// <summary>
/// Si se puede trabajar ahora con los datos de una organización y desde cuándo valen los que tiene una pantalla abierta.
/// </summary>
/// <param name="State">El estado de este momento.</param>
/// <param name="Revision">
/// Sube cada vez que sus datos terminan de moverse; 0 si nunca se movieron. Una sesión que entró con otra tiene que volver a
/// entrar: lo que leyó es de antes, y la versión de una fila (<c>xmin</c>) puede coincidir por azar con la nueva. No dice dónde
/// están los datos.
/// </param>
public sealed record TenantAvailability(TenantAvailabilityState State, int Revision)
{
    /// <summary>Una organización cuyos datos nunca se movieron y responden.</summary>
    public static readonly TenantAvailability Always = new(TenantAvailabilityState.Available, 0);

    /// <summary>El error de lo que no puede seguir ahora, o <c>null</c> si puede.</summary>
    public Error? Rejection => State switch
    {
        TenantAvailabilityState.Available => null,
        TenantAvailabilityState.Maintenance => TenantErrors.Maintenance,
        _ => TenantErrors.DataUnavailable,
    };

    /// <summary>Lo mismo para una sesión, que además tiene que haber entrado después del último mantenimiento.</summary>
    public Error? RejectionFor(int sessionRevision) =>
        Rejection ?? (sessionRevision == Revision ? null : TenantErrors.ReloadRequired);
}
