using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Administra solo la conexión opcional de la organización de la sesión.</summary>
public interface IOrganizationOpenRouterConnectionService
{
    Task<Result<OpenRouterConnectionResponse>> GetAsync(CancellationToken ct);
    Task<Result<OpenRouterConnectionTestResponse>> TestAsync(TestOpenRouterConnectionRequest request, CancellationToken ct);
    Task<Result<OpenRouterConnectionResponse>> SaveAsync(SaveOpenRouterConnectionRequest request, CancellationToken ct);
}
