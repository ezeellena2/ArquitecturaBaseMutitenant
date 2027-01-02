using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Respuestas propias, con la misma visibilidad que la planilla de cada formulario.</summary>
public interface IFormOwnSubmissionReader
{
    Task<PagedResult<FormOwnSubmissionRow>> ListAsync(Guid userId, FormOwnSubmissionRequest request, CancellationToken ct);

    /// <summary>De esos formularios, los que siguen publicados: son los de «Mis respuestas».</summary>
    Task<IReadOnlyCollection<Guid>> ListVisibleFormsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct);

    /// <summary>De esas respuestas, las propias que todavía se pueden abrir.</summary>
    Task<IReadOnlyCollection<Guid>> ListPresentAsync(Guid userId, IReadOnlyCollection<Guid> recordIds, CancellationToken ct);
}
