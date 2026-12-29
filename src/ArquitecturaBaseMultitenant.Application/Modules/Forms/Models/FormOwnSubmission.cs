using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Filtros para consultar la actividad de quien pregunta.</summary>
public sealed record FormOwnSubmissionRequest : PagedRequest
{
    public FormRecordState? State { get; init; }
}

/// <summary>Solo la identificación y el estado, sin contenido ni datos de otras personas.</summary>
public sealed record FormOwnSubmissionRow(string Form, string DisplayNumber, string State, DateTime SubmittedAtUtc);
