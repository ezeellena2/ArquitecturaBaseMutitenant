using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Admite en su propia UoW una consulta interactiva a Meta por organización y minuto sobre <c>platform.FormMetaCallCounters</c>
/// antes de llamar al canal fuera de transacción (E14, §3, §12 y B5/B7).
/// </summary>
public interface IFormMetaCallQuotaService
{
    Task<Result> AdmitAsync(CancellationToken cancellationToken);
}
