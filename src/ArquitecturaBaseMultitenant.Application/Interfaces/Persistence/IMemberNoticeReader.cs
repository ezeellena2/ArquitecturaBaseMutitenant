using ArquitecturaBaseMultitenant.Application.Models.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Datos mínimos de miembros activos de la organización para entregar un aviso.</summary>
public interface IMemberNoticeReader
{
    /// <summary>Nombre y zona para un documento de quien integró la organización, también si ya no es miembro activo.</summary>
    Task<MemberDocumentPreferencesRow?> FindDocumentPreferencesAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<MemberNoticeRow>> ListNoticeRecipientsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);
    Task<IReadOnlyList<MemberNoticeRow>> ListNoticeRecipientsAsync(IReadOnlyCollection<Guid> userIds, Guid? organizationRoleId, CancellationToken ct);
    /// <summary>Una consulta por decisión. Solo cuentas y miembros activos con el permiso en toda la organización.</summary>
    Task<IReadOnlyList<MemberNoticeContactRow>> ListNoticeContactsAsync(string permission, CancellationToken ct);
    /// <summary>Solo identificadores de miembros activos con el permiso o que participan desde el mismo período.</summary>
    Task<IReadOnlyList<Guid>> ListLiveNoticeRecipientsAsync(string permission, Guid? participantId, Guid? participantPeriodId,
        Guid? afterUserId, int limit, CancellationToken ct);
    Task<IReadOnlyList<MemberNoticeRow>> ListRoleNoticeRecipientsAsync(Guid roleId, Guid? afterUserId, int limit, CancellationToken ct);
    Task<bool> HasActiveRoleHolderWithPermissionAsync(Guid roleId, string permission, IReadOnlyCollection<Guid> excludedUsers,
        CancellationToken ct);
}
