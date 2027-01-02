using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>La ficha de un módulo en Plataforma y la publicación de su precio. Publicar no cambia la cobertura de ningún contrato.</summary>
public interface IModulePriceService
{
    Task<Result<PlatformModuleDetailResponse>> GetAsync(string key, ListModulePricesRequest request, CancellationToken ct);
    Task<Result<ModulePricePublishedResponse>> PublishAsync(string key, PublishModulePriceRequest request, CancellationToken ct);
}
