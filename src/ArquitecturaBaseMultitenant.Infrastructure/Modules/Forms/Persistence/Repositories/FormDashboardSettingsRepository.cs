using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

/// <summary>Prepara el guardado de los ajustes del tablero de una cuenta dentro de la UoW del servicio (E15, B9).</summary>
internal sealed class FormDashboardSettingsRepository(ApplicationDbContext context, ITenantContext tenantContext)
    : IFormDashboardSettingsRepository
{
    public Task LockAsync(Guid userId, Guid formId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.AcquireAdvisoryLocksAsync(
            [AdvisoryLockKeys.For(tenantId, "forms-dashboard-settings", FormattableString.Invariant($"{userId:N}:{formId:N}"))], ct);
    }

    public Task<FormDashboardSettings?> GetAsync(Guid userId, Guid formId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormDashboardSettings>()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.UserId == userId && row.DefinitionId == formId, ct);
    }

    public void Add(FormDashboardSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _ = RequireTenant();
        context.Set<FormDashboardSettings>().Add(settings);
    }

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}
