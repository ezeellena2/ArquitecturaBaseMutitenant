using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>
/// Comparte entre copias lo que se supo de Jira durante dos minutos, también si no respondió: abrir Nuevo pedido no puede
/// esperarlo cada vez. Volver a probar la conexión cambia la versión y se consulta de nuevo. La entrega no usa este dato.
/// </summary>
internal sealed class HelpdeskClassificationIssueReader(SharedCache cache, IJiraConnectionRepository connections)
    : IHelpdeskClassificationIssueReader
{
    private static readonly TimeSpan Expiration = TimeSpan.FromMinutes(2);

    public async Task<HelpdeskClassificationIssue?> FindAsync(CancellationToken ct)
    {
        if (await connections.FindAsync(ct) is not { LastTestSucceeded: true, Version: > 0 } current) return null;
        var key = CacheKeys.Platform(FormattableString.Invariant($"helpdesk:classification:{current.Version}"));
        return await cache.GetOrLoadAsync(new CacheEntry(key, [], Expiration), current.Version,
            static (services, _, token) => services.GetRequiredService<HelpdeskPlatformJiraClient>().FindClassificationIssueAsync(token),
            ct);
    }
}
