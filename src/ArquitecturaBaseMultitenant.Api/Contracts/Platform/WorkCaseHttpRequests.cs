using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Platform;

/// <summary>La organización va en el cuerpo y solo al abrir. Después se usa la referencia firmada.</summary>
public sealed record OpenWorkScopeHttpRequest(WorkScopeKind? Kind, Guid? TenantId, WorkScopeReason? Reason)
{
    public OpenWorkScopeRequest ToModel() => new(Kind, TenantId, Reason);
}

/// <summary>La versión que vio el operador. Con otra, alguien cambió el caso mientras tanto.</summary>
public sealed record FollowWorkCaseHttpRequest(int? Version, string? Reason)
{
    public FollowWorkCaseRequest ToModel() => new(Version, Reason);
    public override string ToString() => nameof(FollowWorkCaseHttpRequest);
}

/// <summary>El motivo cuenta qué prueba se encontró y queda solo en Auditoría.</summary>
public sealed record ReconcileWorkCaseHttpRequest(int? Version, WorkCaseOutcome? Outcome, string? Reason)
{
    public ReconcileWorkCaseRequest ToModel() => new(Version, Outcome, Reason);
    public override string ToString() => nameof(ReconcileWorkCaseHttpRequest);
}

/// <summary>Sin la vista previa no hay pedido: es lo que fija qué archivos se confirmaron.</summary>
public sealed record RecoverWorkCaseHttpRequest(string? Preview, string? Reason)
{
    public RecoverWorkCaseRequest ToModel() => new(Preview, Reason);
    public override string ToString() => nameof(RecoverWorkCaseHttpRequest);
}
