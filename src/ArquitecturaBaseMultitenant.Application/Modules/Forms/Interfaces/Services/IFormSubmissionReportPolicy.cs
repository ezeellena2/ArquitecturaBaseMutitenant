using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>Resuelve el formulario y sus condiciones con la misma política que la planilla.</summary>
public interface IFormSubmissionReportPolicy
{
    Task<Result<FormRecordSchema>> LoadAsync(Guid formId, CancellationToken ct);

    Task<Result<FormRecordQuery>> DecideAsync(FormRecordSchema schema, IReadOnlyList<FormRecordConditionInput?> conditions,
        CancellationToken ct);
}
