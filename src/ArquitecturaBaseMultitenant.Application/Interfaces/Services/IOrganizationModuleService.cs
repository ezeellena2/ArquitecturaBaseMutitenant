using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Consulta y pedidos de la organización del acceso activo.</summary>
public interface IOrganizationModuleService
{
    Task<Result<IReadOnlyList<OrganizationModuleResponse>>> ListAsync(string? key, CancellationToken ct);
    Task<Result<ModuleRequestedResponse>> RequestAsync(string key, CancellationToken ct);
    Task<Result<ModuleTrialResponse>> StartTrialAsync(string key, StartModuleTrialRequest request, CancellationToken ct);
    Task<Result> CancelAsync(Guid id, uint? version, CancellationToken ct);
}
