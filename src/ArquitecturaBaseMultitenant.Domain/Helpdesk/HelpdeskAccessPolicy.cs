using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Datos mínimos para decidir la lectura sin cargar el título, el detalle ni las capturas.</summary>
public readonly record struct HelpdeskRequestScope(Guid TenantId, Guid? AuthorId, Guid? AuthorPeriodId,
    HelpdeskVisibility Visibility, HelpdeskRequestStatus Status);

public enum HelpdeskVisibility { Private, Shared }

public enum HelpdeskRequestStatus { Received, InProgress, Resolved, Deleted }

/// <summary>Lectura de un pedido en la organización (D1 y D5). La autorización de Plataforma se controla aparte.</summary>
public sealed class HelpdeskAccessPolicy
{
    private static readonly HelpdeskAccessPolicy Denied = new(Guid.Empty, null, null, false, false);

    private readonly Guid tenantId;
    private readonly Guid? userId;
    private readonly Guid? periodId;
    private readonly bool canRequest;
    private readonly bool canReadAll;

    private HelpdeskAccessPolicy(Guid tenantId, Guid? userId, Guid? periodId, bool canRequest, bool canReadAll)
    {
        this.tenantId = tenantId;
        this.userId = userId;
        this.periodId = periodId;
        this.canRequest = canRequest;
        this.canReadAll = canReadAll;
    }

    public static HelpdeskAccessPolicy ForMember(Guid tenantId, Guid userId, Guid? periodId,
        MemberStatus membership, UserStatus account, bool canRequest, bool canReadAll) =>
        tenantId == Guid.Empty || userId == Guid.Empty || periodId is null || periodId == Guid.Empty
            || membership != MemberStatus.Active || account != UserStatus.Active
            ? Denied
            : new(tenantId, userId, periodId, canRequest, canReadAll);

    public static HelpdeskAccessPolicy ForIntegration(Guid tenantId, Guid credentialId, bool isActive, bool canReadAll) =>
        tenantId == Guid.Empty || credentialId == Guid.Empty || !isActive
            ? Denied
            : new(tenantId, null, null, false, canReadAll);

    /// <summary>Solo la cuenta y el período originales cuentan para «Míos», incluso con lectura total.</summary>
    public bool IsOwn(HelpdeskRequestScope request) =>
        canRequest && request.TenantId == tenantId && request.AuthorId == userId && request.AuthorPeriodId == periodId;

    /// <summary>Leer no permite hablar por otro. Si falta el autor original, atiende quien ve todos.</summary>
    public bool CanReply(HelpdeskRequestScope request, bool participates, bool authorActive) =>
        userId.HasValue && CanRead(request, participates) && request.Status != HelpdeskRequestStatus.Deleted
        && (CanFollow(request, participates) || (canReadAll && !authorActive));

    /// <summary>La adhesión vigente conserva la lectura al resolver, sin dar derechos de autor.</summary>
    public bool CanFollow(HelpdeskRequestScope request, bool participates) =>
        IsOwn(request) || (canRequest && request.TenantId == tenantId && participates
            && request.Visibility == HelpdeskVisibility.Shared && request.Status != HelpdeskRequestStatus.Deleted);

    /// <summary>El enlace a un pedido compartido solo habilita al compañero mientras siga abierto.</summary>
    public bool CanRead(HelpdeskRequestScope request, bool participates = false)
    {
        if (request.TenantId != tenantId) return false;
        if (canReadAll || CanFollow(request, participates)) return true;
        return canRequest && request.Visibility == HelpdeskVisibility.Shared
            && request.Status is HelpdeskRequestStatus.Received or HelpdeskRequestStatus.InProgress;
    }
}
