using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// Lee en la organización del vínculo sin mover el espacio de la persona ni compartir su transacción. Quien llama ya comprobó
/// que el vínculo o la membresía son de la cuenta de la sesión.
/// </summary>
internal sealed class WhatsAppAssistantOrganizationScope(IServiceScopeFactory scopes)
{
    internal async Task<T> ReadAsync<T>(Guid organizationId, Func<IServiceProvider, Task<T>> read)
    {
        await using var scope = scopes.CreateAsyncScope();
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId, TenantKind.Business);
        return await read(scope.ServiceProvider);
    }
}
