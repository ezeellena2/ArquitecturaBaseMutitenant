using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Escritura y bloqueo de numeración de respuestas de formularios dentro de la UoW de captura (E14, §6.7 y B9).</summary>
public interface IFormRecordRepository
{
    Task<FormDefinitionState?> LockStateAsync(Guid definitionId, CancellationToken ct);

    Task<FormRecord?> GetBySourceKeyAsync(string sourceKey, CancellationToken ct);

    Task<FormRecord?> FindAsync(Guid recordId, CancellationToken ct);

    Task<FormRecord?> LockAsync(Guid recordId, CancellationToken ct);

    /// <summary>Actualiza la fila bloqueada antes de insertar su reemplazo con el mismo número vigente.</summary>
    Task SupersedeAsync(FormRecord original, DateTime atUtc, CancellationToken ct);

    Task<IReadOnlyList<FormRecordValue>> ListValuesByRecordIdAsync(Guid recordId, CancellationToken ct);
    Task<IReadOnlyList<FormRecordRowValue>> ListRowValuesByRecordIdAsync(Guid recordId, CancellationToken ct);

    Task<FormVersion?> GetVersionAsync(Guid versionId, CancellationToken ct);

    Task<FormDefinition?> GetDefinitionAsync(Guid definitionId, CancellationToken ct);

    void Add(FormRecord record);

    void AddValues(IReadOnlyCollection<FormRecordValue> values);
    void AddRowValues(IReadOnlyCollection<FormRecordRowValue> values);

    Task AddCatalogFieldsAsync(IReadOnlyCollection<FormRecordCatalogField> fields, CancellationToken ct);
}
