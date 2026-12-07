using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Escritura de definiciones de formularios y su fila de estado dentro de la UoW del caso de uso (E14, B3).</summary>
public interface IFormDefinitionRepository
{
    Task LockPrefixAsync(CancellationToken ct);

    Task<FormDefinition?> GetByIdAsync(Guid formId, uint expectedVersion, CancellationToken ct);

    /// <summary>
    /// El estado del formulario con su fila bloqueada hasta el final de la transacción, para decidir sobre el prefijo sin que una
    /// publicación lo fije en el medio. Va primero, antes de los catálogos y el prefijo, como al publicar y al capturar.
    /// </summary>
    Task<FormDefinitionState?> LockStateAsync(Guid formId, CancellationToken ct);

    void Add(FormDefinition definition);

    void AddState(FormDefinitionState state);

    void MarkUpdated(FormDefinition definition);

    /// <summary>Borra la definición; el interceptor lo vuelve lógico (E17, <c>ISoftDeletable</c>) y conserva su fila de estado.</summary>
    void Remove(FormDefinition definition);

    /// <summary>Escribe únicamente <c>ModifiedAtUtc</c> (y <c>ModifiedBy</c>) para comparar <c>xmin</c> sin auditar cambios (concurrencia.md).</summary>
    void Touch(FormDefinition definition);
}
