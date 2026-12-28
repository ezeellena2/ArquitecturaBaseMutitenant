using ArquitecturaBaseMultitenant.Application.Models.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Proyecta membresías privadas del tenant activo sin salir de su alcance RLS.</summary>
public interface IMemberReader
{
    const int MaxPeriodsPerQuery = 500;

    /// <summary>Períodos abiertos de esta organización, incluidos los suspendidos. Hasta 500 por consulta.</summary>
    Task<IReadOnlyList<MemberPeriodRow>> ListByPeriodIdsAsync(IReadOnlyCollection<Guid> periodIds, CancellationToken cancellationToken);

    Task<Guid?> FindUserIdAsync(Guid memberId, CancellationToken cancellationToken);

    /// <summary>Vínculos a cuentas de los miembros pedidos, incluidos los que ya salieron de la organización.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> ListUserIdsByMemberIdAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken);

    /// <summary>Cómo quedaron las membresías citadas: si la persona se dio de baja o solo terminó su invitación. La que falta no está más.</summary>
    Task<IReadOnlyList<MemberSubjectStateRow>> ListSubjectStatesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken);

    Task<MemberRow?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<MemberRow>> ListCurrentTenantAsync(CancellationToken cancellationToken);
}
