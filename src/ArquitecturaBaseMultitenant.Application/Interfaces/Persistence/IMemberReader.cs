using ArquitecturaBaseMultitenant.Application.Models.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Proyecta membresías privadas del tenant activo sin salir de su alcance RLS.</summary>
public interface IMemberReader
{
    Task<Guid?> FindUserIdAsync(Guid memberId, CancellationToken cancellationToken);

    /// <summary>Vínculos a cuentas de los miembros pedidos, incluidos los que ya salieron de la organización.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> ListUserIdsByMemberIdAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken);

    /// <summary>Estado y vínculo a cuenta de las membresías citadas, para ocultar o anonimizar bajas de invitaciones.</summary>
    Task<IReadOnlyList<MemberSubjectStateRow>> ListSubjectStatesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken);

    Task<MemberRow?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<MemberRow>> ListCurrentTenantAsync(CancellationToken cancellationToken);
}
