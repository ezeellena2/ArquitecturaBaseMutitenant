using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>
/// Prepara los cambios de los datos de las personas (E16) dentro de la transacción del servicio llamador. Definir un dato va bajo
/// los bloqueos de la precisión 6, que <see cref="LockForDefinitionAsync"/> toma antes de leer.
/// </summary>
public interface IFormPersonDataRepository
{
    /// <summary>
    /// Toma, siempre en este orden y cada uno en su llamada, el bloqueo de las definiciones de la organización, el del dato (si ya
    /// existe) y el de su fuente (el del catálogo, el mismo que toma quien lo guarda o lo da de baja). Va antes de leer los datos,
    /// el dato y su fuente: dos altas a la vez cuentan los activos de a una, y quien carga valores, que bloquea los datos antes que
    /// sus fuentes, espera al que cambia el dato.
    /// </summary>
    Task LockForDefinitionAsync(Guid? personDataId, Guid? sourceCatalogId, CancellationToken ct);

    /// <summary>Todos los datos de la organización activa, también los dados de baja, sin seguimiento: los lee el dominio después del bloqueo.</summary>
    Task<IReadOnlyList<FormPersonDataDefinition>> ListAllAsync(CancellationToken ct);

    /// <summary>
    /// El dato, seguido para escribir; compara la versión al confirmar (409). Se lee después del bloqueo, y el servicio compara la
    /// versión antes de sus reglas.
    /// </summary>
    Task<FormPersonDataDefinition?> GetByIdAsync(Guid personDataId, uint expectedVersion, CancellationToken ct);

    /// <summary>Las filas de valores de las personas que tienen el dato, seguidas: para borrarlo al cambiar su tipo o su fuente.</summary>
    Task<IReadOnlyList<FormPersonDataValues>> ListValuesWithAsync(Guid personDataId, CancellationToken ct);

    void Add(FormPersonDataDefinition definition);
}
