using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>
/// Persistencia de versiones selladas, publicaciones, descubrimiento en <c>platform.FormPublicationWorks</c> y contadores por
/// organización en <c>platform.FormMetaCallCounters</c> (E14, B5).
/// </summary>
public interface IFormPublicationRepository
{
    Task<FormPublicationWorkRow?> FindReadyAsync(Guid publicationId, DateTime nowUtc, CancellationToken ct);

    Task<IReadOnlyList<RecoveryPosition>> ListRescuableAsync(DateTime nowUtc, DateTime readyBeforeUtc, RecoveryPosition? after, int take, CancellationToken ct);

    Task<Guid?> LastOpenWorkIdAsync(DateTime activatedAtUtc, CancellationToken ct);

    Task<IReadOnlyList<FormPublicationOpenWorkRow>> ListOpenWorkPageAsync(DateTime activatedAtUtc, Guid after, Guid through,
        int take, CancellationToken ct);

    Task<FormPublicationWork?> ClaimWorkAsync(Guid publicationId, DateTime nowUtc, CancellationToken ct);

    Task<FormPublicationWork?> GetWorkForUpdateAsync(Guid publicationId, CancellationToken ct);

    /// <summary>Renueva el lease que vence en <paramref name="leaseExpiresAtUtc"/>; devuelve el nuevo vencimiento o <c>null</c> si ya no es de quien llama.</summary>
    Task<DateTime?> RenewWorkAsync(Guid publicationId, DateTime leaseExpiresAtUtc, DateTime nowUtc, CancellationToken ct);

    Task<FormDefinitionState?> LockStateAsync(Guid formId, CancellationToken ct);

    Task<FormDefinition?> GetDefinitionSnapshotAsync(Guid formId, CancellationToken ct);

    Task<FormVersion?> GetVersionAsync(Guid formId, Guid versionId, CancellationToken ct);

    Task<int> GetLastVersionNumberAsync(Guid formId, CancellationToken ct);

    Task<Guid?> FindOpenIdAsync(Guid formId, CancellationToken ct);

    Task<FormPublication?> GetByIdAsync(Guid formId, Guid publicationId, CancellationToken ct);

    Task<Guid?> FindFormIdByPublicationIdAsync(Guid publicationId, CancellationToken ct);

    void AddVersion(FormVersion version);

    void Add(FormPublication publication);

    void AddWork(FormPublicationWork work);

    Task<bool> TryIncrementMetaCallCounterAsync(Guid tenantId, DateTime minuteUtc, DateTime cleanupBeforeUtc, int limit, CancellationToken ct);
}
