using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

/// <summary>La opción de pago es explícita. El valor predeterminado no elige una cuenta.</summary>
public enum OpenRouterOwner { Unspecified, Platform, Organization }

/// <summary>Finalidad del módulo y modelo del catálogo. El consumidor no recibe ni suministra credenciales.</summary>
public sealed record OpenRouterUsageRequest(string Purpose, string Model, OpenRouterOwner Owner,
    PlatformClassificationAuthorization? Classification = null)
{
    public override string ToString() => nameof(OpenRouterUsageRequest);
}

/// <summary>Vínculo del alta con los topes configurados en Plataforma. Mantenerlo fuera del mensaje.</summary>
public sealed record PlatformClassificationAuthorization(Guid OrganizationId, Guid RequestId, Guid AuthorizationId,
    Money? MonthlyClassificationBudget, Money? DailyClassificationBudget)
{
    public const string Purpose = "helpdesk.classification";
    public override string ToString() => nameof(PlatformClassificationAuthorization);
}

/// <summary>Identidad de la sesión verificada por el módulo que invoca el modelo.</summary>
public sealed record OpenRouterUsageActor(Guid UserId, Access Access, Guid? OrganizationId, Guid? PeriodId, string Channel)
{
    public override string ToString() => nameof(OpenRouterUsageActor);
}

/// <summary>La organización que usa la conexión sigue identificada aunque la clave sea de Plataforma.</summary>
public sealed record OpenRouterUsageAccount(Guid? OrganizationId, OpenRouterOwner Owner)
{
    public override string ToString() => nameof(OpenRouterUsageAccount);
}

/// <summary>Referencia a la credencial de inferencia. Una conexión de Plataforma no pertenece a una organización.</summary>
public sealed record OpenRouterUsageConnection(Guid Id, Guid? OrganizationId, uint Version, bool CanInfer)
{
    public override string ToString() => nameof(OpenRouterUsageConnection);
}

/// <summary>Decisión de cupo y presupuesto de la cuenta para esta persona. Un dato desconocido no habilita el uso.</summary>
public sealed record OpenRouterUsageLimits(OpenRouterUsageAccount Account, Guid UserId, uint Version,
    bool DailyQuotaAvailable, bool BudgetAvailable)
{
    public override string ToString() => nameof(OpenRouterUsageLimits);
}

/// <summary>Solo el servidor construye esta lectura actual. Administrar la conexión no da permiso para usar el módulo.</summary>
public sealed record OpenRouterUsageScope(OpenRouterUsageActor Actor, OpenRouterUsageRequest Allowed,
    bool OperationAllowed, bool ChannelAllowed, bool OwnerAllowed, OpenRouterUsageConnection? Connection,
    OpenRouterUsageLimits? Limits)
{
    public override string ToString() => nameof(OpenRouterUsageScope);
}

/// <summary>Referencia inmutable para atribuir lo ya consumido, incluso si la respuesta se debe descartar.</summary>
public sealed record OpenRouterUsageBinding(OpenRouterUsageActor Actor, OpenRouterUsageRequest Request,
    OpenRouterUsageAccount Account, Guid ConnectionId, uint ConnectionVersion, uint LimitsVersion)
{
    public override string ToString() => nameof(OpenRouterUsageBinding);
}

/// <summary>Vínculo de clasificación recuperado por pedido, sin credenciales ni datos del contenido.</summary>
internal sealed record PlatformClassificationRow(OpenRouterUsageBinding Binding)
{
    public override string ToString() => nameof(PlatformClassificationRow);
}
