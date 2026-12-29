using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

/// <summary>Lista lo que puede pedirse, sin usar un proveedor y sin abrir una organización desde Plataforma.</summary>
public interface IAssistantCapabilityCatalogService
{
    Task<Result<AssistantCapabilitiesResponse>> ListAsync(bool all, CancellationToken cancellationToken);
    Task<Result<AssistantCapabilitiesResponse>> ListPlatformAsync(CancellationToken cancellationToken);
}
