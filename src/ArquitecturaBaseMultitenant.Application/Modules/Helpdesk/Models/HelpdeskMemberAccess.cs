using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Identidad de la membresía activa y permisos vigentes en el momento de la comprobación.</summary>
public sealed record HelpdeskMemberAccess(Guid TenantId, Guid UserId, Guid PeriodId, bool CanRequest, bool CanReadAll, bool CanDelete = false)
{
    public HelpdeskAccessPolicy Policy => HelpdeskAccessPolicy.ForMember(TenantId, UserId, PeriodId,
        MemberStatus.Active, UserStatus.Active, CanRequest, CanReadAll);

    /// <summary>Lo que permite una membresía ya comprobada. Nulo si no alcanza para ver ningún pedido.</summary>
    internal static HelpdeskMemberAccess? From(Guid tenantId, Guid userId, Guid periodId, IReadOnlyCollection<string> granted)
    {
        var canRequest = granted.Contains(Permissions.Helpdesk.Request);
        var canReadAll = granted.Contains(Permissions.Helpdesk.ReadAll);
        return canRequest || canReadAll
            ? new(tenantId, userId, periodId, canRequest, canReadAll, granted.Contains(Permissions.Helpdesk.Delete)) : null;
    }

    public bool SamePeriod(HelpdeskMemberAccess? other) =>
        other is not null && other.TenantId == TenantId && other.UserId == UserId && other.PeriodId == PeriodId;
}

/// <summary>Una integración no tiene cuenta, período ni pedidos propios. Nunca se inventa una membresía para ella.</summary>
public sealed record HelpdeskReadAccess(Guid TenantId, HelpdeskMemberAccess? Member, Guid? CredentialId, bool CanReadAll)
{
    public HelpdeskAccessPolicy Policy => Member?.Policy
        ?? HelpdeskAccessPolicy.ForIntegration(TenantId, CredentialId.GetValueOrDefault(), isActive: true, canReadAll: CanReadAll);

    internal bool SameActor(HelpdeskReadAccess other) => TenantId == other.TenantId
        && CredentialId == other.CredentialId && (Member?.SamePeriod(other.Member) ?? other.Member is null);
}

/// <summary>Los nombres se asocian a sus cuentas para borrar las referencias guardadas cuando se inicia una baja.</summary>
public sealed record HelpdeskChannelPage(HelpdeskRequestPageResponse Page, IReadOnlyDictionary<Guid, string>? Authors,
    int ClosedRetentionDays, int InactiveRetentionDays, bool HistoryMayBeIncomplete)
{
    public override string ToString() => nameof(HelpdeskChannelPage);
}

/// <summary>Primera consulta de un enlace. No trae datos del pedido antes de autorizarlo.</summary>
public sealed record HelpdeskRequestAccessRow(HelpdeskRequestScope Scope, bool Participates = false);

/// <summary>Datos de la página y alcance para aplicar D1 antes de nombrar al autor y entregar la fila.</summary>
public sealed record HelpdeskRequestPageRow(CursorResult<HelpdeskRequestRow> Page, int BoundedCount, int Unseen = 0);

public sealed record HelpdeskRequestRow(HelpdeskRequestListItemResponse Item, HelpdeskRequestScope Scope, bool Participates = false)
{
    public override string ToString() => nameof(HelpdeskRequestRow);
}
