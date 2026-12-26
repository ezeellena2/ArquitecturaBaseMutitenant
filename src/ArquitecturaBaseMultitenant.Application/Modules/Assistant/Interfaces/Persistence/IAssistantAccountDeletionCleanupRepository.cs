using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>Tracked deletion reads and EF cleanup in the caller's transaction and scope.</summary>
public interface IAssistantAccountDeletionCleanupRepository
{
    void RequireTransaction();
    /// <summary>Scopes with a live snapshot that cites the account, across tenants (database function).</summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsCitingAsync(Guid userId, CancellationToken ct);
    Task<IReadOnlyList<AssistantTurnWork>> ListActiveWorksAsync(Guid userId, CancellationToken ct);
    /// <summary>
    /// Toma todas las consultas de la cuenta, sin traerlas: queda una fila por cada una que hizo. Si el rescate está cerrando alguna, la espera.
    /// </summary>
    Task LockWorksAsync(Guid userId, Guid? tenantId, CancellationToken ct);
    Task LockFinanceAsync(Guid userId, Guid? tenantId, CancellationToken ct);
    /// <summary>Las consultas que se cortaron antes de cerrar su gasto. Son pocas: cada una se cierra por separado.</summary>
    Task<IReadOnlyList<AssistantFinancialOperation>> ListOpenFinancialOperationsAsync(Guid userId, Guid? tenantId, CancellationToken ct);
    /// <summary>
    /// Deja las consultas ya cerradas como <see cref="AssistantFinancialOperation.Anonymize"/>, todas juntas: quien usó el Asistente por años
    /// tiene miles, y de a una no entrarían en el plazo del aviso.
    /// </summary>
    Task AnonymizeClosedFinancialOperationsAsync(Guid userId, Guid? tenantId, Guid accountingIdentity, CancellationToken ct);
    /// <summary>Borra las que tomó <see cref="LockWorksAsync"/>.</summary>
    Task RemoveWorksAsync(Guid userId, Guid? tenantId, CancellationToken ct);
    /// <summary>Verdadero si soltó archivos que hay que sacar del almacén.</summary>
    Task<bool> RemovePrivateContentAsync(Guid userId, Guid tenantId, DateTime nowUtc, CancellationToken ct);
    /// <inheritdoc cref="RemovePrivateContentAsync"/>
    Task<bool> RemoveGlobalContentAsync(Guid userId, DateTime nowUtc, CancellationToken ct);
}
