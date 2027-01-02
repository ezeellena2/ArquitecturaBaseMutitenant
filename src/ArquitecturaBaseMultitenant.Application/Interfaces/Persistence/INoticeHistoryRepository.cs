using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Notifications;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Solo dentro de la transacción del productor y en la organización del contexto.</summary>
public interface INoticeHistoryRepository
{
    /// <summary>Bloquea la membresía frente a su retiro y relee período, estado y plazo vigente de Plataforma.</summary>
    Task<(MemberPeriodRow? Member, int RetentionDays)> LockAsync(Guid tenantId, Guid userId, CancellationToken ct);

    /// <summary>Revalida cuenta y período. Una fila por organización, período, tipo y hecho, incluso sin confirmar todavía.</summary>
    Task<bool> TryAddAsync(Guid tenantId, Guid userId, NoticeEntry entry, CancellationToken ct);

    /// <summary>La novedad bloqueada para marcarla o guardarla. Null si no es de ese período o ya se borró.</summary>
    Task<NoticeEntry?> GetForUpdateAsync(Guid periodId, Guid entryId, CancellationToken ct);
}
