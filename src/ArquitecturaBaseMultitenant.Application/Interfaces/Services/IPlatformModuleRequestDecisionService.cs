using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Decisiones de Plataforma con el alcance, motivo y versión del pedido.</summary>
public interface IPlatformModuleRequestDecisionService
{
    Task<Result<VersionResponse>> ApproveAsync(Guid id, ApproveModuleRequest request, CancellationToken ct);
    Task<Result<VersionResponse>> RejectAsync(Guid id, RejectModuleRequest request, CancellationToken ct);
}
