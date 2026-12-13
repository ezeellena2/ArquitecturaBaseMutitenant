using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Opera exclusivamente sobre la tabla de adjuntos del alcance activo.</summary>
public interface IWhatsAppChatFileRepository
{
    void Add(WhatsAppChatFileBase link);
    Task<WhatsAppChatMediaSource?> FindMediaAsync(Guid linkId, CancellationToken ct);
    /// <summary>La fila del vínculo bloqueada con <c>FOR UPDATE</c>, con los valores de la base aunque ya estuviera cargada.</summary>
    Task<WhatsAppChatFileBase?> FindForUpdateAsync(Guid linkId, CancellationToken ct);
    void PersistClearedFileName(WhatsAppChatFileBase file);
    Task<(int Count, IReadOnlyList<Guid> FileIds)> RemoveExpiredAsync(DateTime beforeUtc, int limit, CancellationToken ct);

    /// <summary>
    /// Reclama el vínculo pendiente vencido más viejo con <c>FOR UPDATE SKIP LOCKED</c> y lo reserva hasta
    /// <paramref name="claimedUntilUtc"/> (ADR 0080 §2).
    /// </summary>
    Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct);

    /// <summary>La próxima vez más cercana de los vínculos pendientes, o null si no queda ninguno.</summary>
    Task<DateTime?> FindNextDueAtUtcAsync(CancellationToken ct);
}
