using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Respuestas propias, con la misma visibilidad que la planilla de cada formulario.</summary>
public interface IFormOwnSubmissionReader
{
    Task<PagedResult<FormOwnSubmissionRow>> ListAsync(Guid userId, FormOwnSubmissionRequest request, CancellationToken ct);
}
