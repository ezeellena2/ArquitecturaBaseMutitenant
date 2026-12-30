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

    /// <summary>
    /// Las filas de valores de las personas que tienen el dato, seguidas y con su bloqueo de fila (<c>FOR UPDATE</c>): para borrarlo
    /// al cambiar su tipo o su fuente sin un 409 si otra persona guarda otro dato de una de ellas en paralelo, que espera y después ve
    /// la versión nueva.
    /// </summary>
    Task<IReadOnlyList<FormPersonDataValues>> ListValuesWithAsync(Guid personDataId, CancellationToken ct);

    void Add(FormPersonDataDefinition definition);

    /// <summary>
    /// Cargar valores (B4): toma el bloqueo de los datos que nombra el cambio (el mismo que toma quien los define) y después el de la
    /// persona, cada uno en su llamada (precisión 6). Va antes de leer la persona, los datos y su fila: dos guardados de la misma
    /// persona van de a uno, y nadie carga un valor mientras su dato cambia de tipo o de fuente.
    /// </summary>
    Task LockForValuesAsync(IReadOnlyCollection<Guid> personDataIds, Guid memberId, CancellationToken ct);

    /// <summary>
    /// Guardar el borrador de un formulario (B7): toma el bloqueo de los datos que nombran sus filtros según quien lo recibe, el mismo
    /// que toma quien los define, antes de los catálogos de sus preguntas (precisión 6). Así nadie le cambia el tipo o la fuente a uno
    /// de esos datos, ni lo da de baja, mientras el borrador lo valida y lo guarda: el que llega segundo ve el uso o el cambio.
    /// </summary>
    Task LockDataAsync(IReadOnlyCollection<Guid> personDataIds, CancellationToken ct);

    /// <summary>
    /// El bloqueo de las fuentes de los valores de catálogo, el de cada catálogo, que también toma quien lo guarda: va después del de
    /// la persona (precisión 6), así una opción no se da de baja ni se borra mientras se elige.
    /// </summary>
    Task LockSourcesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct);

    /// <summary>
    /// La fila de valores de la persona, seguida para escribir, o <c>null</c> si todavía no tiene. Con
    /// <paramref name="expectedVersion"/> compara la versión al confirmar (409); el servicio la compara antes, también sin cambios.
    /// </summary>
    Task<FormPersonDataValues?> GetValuesAsync(Guid memberId, uint? expectedVersion, CancellationToken ct);

    /// <summary>Tras bloquear datos, miembro y fuentes, retiene la fila actual hasta que se acredite su escritura.</summary>
    Task<FormPersonDataValues?> LockValuesAsync(Guid memberId, CancellationToken ct);

    /// <summary>La primera fila de valores de una persona; dos primeras a la vez chocan en <c>UniqueKeys.FormPersonDataMember</c>.</summary>
    void AddValues(FormPersonDataValues values);

    /// <summary>
    /// Fin de la membresía (B5): toma el bloqueo de la persona, el mismo que toma quien guarda sus valores, antes de leer y borrar su
    /// fila. Así un guardado en paralelo termina antes o, después, ya no la encuentra en la organización.
    /// </summary>
    Task LockMemberAsync(Guid memberId, CancellationToken ct);

    /// <summary>Borra la fila de valores de una persona en la UoW del llamador, para que quede en la auditoría.</summary>
    void RemoveValues(FormPersonDataValues values);
}
