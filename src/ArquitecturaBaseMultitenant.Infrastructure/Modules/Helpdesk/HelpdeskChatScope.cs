using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>El receptor conserva su transacción. El ámbito nuevo valida la identidad antes de leer la pertenencia privada.</summary>
internal sealed class HelpdeskChatScope(TenantJobRunner tenants) : IHelpdeskChatScope
{
    public Task<Result<Guid>> ReadPeriodAsync(Guid tenantId,
        Func<ILinkedAccountScope, CancellationToken, Task<Result<Guid>>> read, CancellationToken ct) =>
        tenants.RunInScopeAsync(tenantId, (services, token) =>
            read(services.GetRequiredService<ILinkedAccountScope>(), token), ct);
}
