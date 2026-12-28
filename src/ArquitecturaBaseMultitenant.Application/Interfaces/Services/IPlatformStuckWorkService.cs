using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Separa la consulta del operador de los nombres técnicos del transporte.</summary>
public interface IPlatformStuckWorkService
{
    Task<Result<StuckWorkResponse>> ListAsync(CancellationToken ct);
    Task<Result<TechnicalWorkResponse>> TechnicalAsync(CancellationToken ct);
}
