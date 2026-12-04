using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>
/// La barrera de las operaciones de archivo de Formularios (C11 de E12 y exportación de respuestas de E15), en PostgreSQL y entre todas
/// las copias: una por persona y carril (<see cref="FormWorkLeaseLane.Catalogs"/> o <see cref="FormWorkLeaseLane.Records"/>) en la
/// organización activa, a lo sumo <c>Forms:CatalogFiles:MaxPerOrganization</c> a la vez en una organización y
/// <c>MaxPerInstallation</c> en toda la instalación. Se toma sin esperar a otra operación y fuera de toda transacción del servicio,
/// se suelta al descartar lo que devuelve y, si el proceso se cae, vence sola a los dos minutos.
/// </summary>
public interface IFormWorkLease
{
    /// <summary>
    /// Toma la barrera de la persona en el carril que corresponde a <paramref name="kind"/> dentro de la organización activa.
    /// </summary>
    Task<Result<IAsyncDisposable>> TryTakeAsync(Guid userId, FormWorkLeaseKind kind, CancellationToken ct);

    /// <summary>
    /// Toma la barrera de la persona en <paramref name="lane"/> dentro de la organización activa. Falla con <c>Busy</c> de ese carril
    /// si ya tiene una vigente en ese carril, y con <c>TooManyAtOnce</c> si su organización o la instalación no tienen lugar.
    /// </summary>
    Task<Result<IAsyncDisposable>> TryTakeAsync(
        Guid userId,
        FormWorkLeaseLane lane,
        FormWorkLeaseKind kind,
        CancellationToken ct);
}
