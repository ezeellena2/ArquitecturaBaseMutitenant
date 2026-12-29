using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Consulta el catálogo del servidor para la organización actual sin autenticar ni usar la credencial elegida.</summary>
internal sealed class IntegrationToolsService(IntegrationCredentialScopeGuard scope, IIntegrationCredentialReader credentials,
    IntegrationCapabilityCaller caller, IIntegrationToolCatalog catalog, IPublicOrigin origin, TimeProvider clock,
    ILogger<IntegrationToolsService> logger) : IIntegrationToolsService
{
    public Task<Result<IntegrationToolsResponse>> ListAsync(Guid? credentialId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<IntegrationToolsResponse>(logger, clock, "ListIntegrationTools", async () =>
        {
            var entered = await scope.EnterForReadAsync(null, manages: true, cancellationToken);
            if (entered.IsFailure) return entered.Error;
            IntegrationCapabilityCaller.Discovery? discovery = null;
            DateTime? lastUsedAtUtc = null;
            if (credentialId is { } id)
            {
                var row = await credentials.FindByIdAsync(id, clock.GetUtcNow().UtcDateTime, cancellationToken);
                if (row is null) return IntegrationCredentialErrors.NotFound;
                lastUsedAtUtc = row.LastUsedAtUtc;
                if (row.Status == IntegrationCredentialStatus.Active)
                    discovery = await caller.ForDiscoveryAsync(id, cancellationToken);
            }

            var tools = await catalog.DescribeAsync(discovery, credentialId.HasValue, cancellationToken);
            if (credentialId is { } selected && discovery is not null)
            {
                // Una baja, un vencimiento o un cambio de permisos invalida el alcance proyectado.
                // Conservamos la descripción administrativa sin mostrar permisos que ya no tiene.
                var latest = await caller.ForDiscoveryAsync(selected, cancellationToken);
                if (!discovery.StillMatches(latest))
                    tools = tools.Select(tool => tool with { Visible = false }).ToArray();
            }
            var current = await scope.EnterForReadAsync(null, manages: true, cancellationToken);
            if (current.IsFailure) return current.Error;
            return new IntegrationToolsResponse(origin.Absolute("/mcp"), lastUsedAtUtc, tools);
        });
}
