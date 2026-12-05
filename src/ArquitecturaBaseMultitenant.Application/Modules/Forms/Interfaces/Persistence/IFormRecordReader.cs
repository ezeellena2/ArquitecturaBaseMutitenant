using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Lecturas de las respuestas de un formulario de la organización activa (E15, B4): el esquema del pedido y la planilla.</summary>
public interface IFormRecordReader
{
    /// <summary>
    /// Lo que arma el esquema de columnas, leído una vez por pedido: las versiones publicadas, los campos sellados de cada pregunta y los
    /// catálogos que usan; <c>null</c> si el formulario no existe en la organización activa.
    /// </summary>
    Task<FormRecordSchemaSourceRow?> FindSchemaSourceAsync(Guid formId, CancellationToken ct);

    /// <summary>Una página de la planilla con los filtros y el orden de <paramref name="query"/>, y los valores de sus filas.</summary>
    Task<FormRecordPageResponse> SearchAsync(FormRecordQuery query, PagedRequest page, CancellationToken ct);
}
