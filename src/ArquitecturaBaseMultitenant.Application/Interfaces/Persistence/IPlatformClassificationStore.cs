using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Puerto entre Application e Infrastructure. Solo comparte referencias de conexión, nunca credenciales.
/// Almacenamiento local exclusivo de clasificación de Plataforma. Cada lectura devuelve una proyección
/// coherente del servidor por origen y operación. Los bloqueos cubren claves ausentes hasta el commit.
/// </summary>
public interface IPlatformClassificationStore
{
    Task<PlatformClassificationStorage?> ReadAsync(Guid organizationId, Guid requestId, CancellationToken ct);
    Task<PlatformClassificationStorage?> LockOperationAsync(Guid organizationId, Guid requestId, CancellationToken ct);

    // Devuelve la operación ya vinculada a la clave o null si todavía está libre. Fallar ante incertidumbre.
    Task<Guid?> LockAttemptAsync(Guid authorizationId, CancellationToken ct);
    Task LockQuotaAsync(Guid userId, DateOnly dayUtc, CancellationToken ct);
    Task LockMonthAsync(DateOnly monthUtc, CancellationToken ct);
    Task LockDayAsync(DateOnly dayUtc, CancellationToken ct);

    // Solo evidencia local del intento, con autorización contable actual. La referencia es única en Plataforma.
    Task<OpenRouterReceiptReading?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct);
    Task<Guid?> LockReferenceAsync(string reference, CancellationToken ct);

    // Misma transacción y restricciones únicas de operación, intento y referencia.
    void Set(OpenRouterUsageEntry entry, OpenRouterUsageBudget budget, PlatformClassificationQuota quota);
}
