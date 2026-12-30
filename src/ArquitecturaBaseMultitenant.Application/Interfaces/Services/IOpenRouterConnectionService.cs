using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Administración de la conexión general de Plataforma, independiente de los módulos que la usan.</summary>
public interface IOpenRouterConnectionService
{
    Task<Result<OpenRouterConnectionResponse>> GetAsync(CancellationToken ct);
    Task<Result<OpenRouterConnectionTestResponse>> TestAsync(TestOpenRouterConnectionRequest request, CancellationToken ct);
    Task<Result<OpenRouterConnectionResponse>> SaveAsync(SaveOpenRouterConnectionRequest request, CancellationToken ct);
}
