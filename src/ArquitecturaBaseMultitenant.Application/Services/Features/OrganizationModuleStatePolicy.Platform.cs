using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Acciones de la bandeja y la ficha, según el estado y el permiso individual del operador.</summary>
internal static partial class OrganizationModuleStatePolicy
{
    internal static IReadOnlyList<string> SheetActions(bool manage, TenantStatus status, bool on)
    {
        if (!manage) return [];
        if (status != TenantStatus.Active) return on ? ["disable"] : [];
        return on ? ["changeDate", "disable"] : ["enable"];
    }

    internal static IReadOnlyList<string> Decisions(bool manage, ModuleRequestState state, TenantStatus status, bool offered)
    {
        if (!manage || state != ModuleRequestState.Pending || status == TenantStatus.Closed) return [];
        return offered && status == TenantStatus.Active ? ["approve", "reject"] : ["reject"];
    }
}
