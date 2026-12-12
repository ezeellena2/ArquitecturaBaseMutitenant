using ArquitecturaBaseMultitenant.Application.Models.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Datos mínimos de miembros activos de la organización para entregar un aviso.</summary>
public interface IMemberNoticeReader
{
    Task<IReadOnlyList<MemberNoticeRow>> ListNoticeRecipientsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);
    Task<IReadOnlyList<MemberNoticeRow>> ListRoleNoticeRecipientsAsync(Guid roleId, Guid? afterUserId, int limit, CancellationToken ct);
    Task<bool> HasActiveRoleHolderWithPermissionAsync(Guid roleId, string permission, IReadOnlyCollection<Guid> excludedUsers,
        CancellationToken ct);
}
