using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormSubmissionReportPolicy(FormRecordQueryResolver resolver) : IFormSubmissionReportPolicy
{
    public async Task<Result<FormRecordSchema>> LoadAsync(Guid formId, CancellationToken ct)
    {
        var schema = await resolver.LoadSchemaAsync(formId, ct);
        return schema is null ? FormDefinitionErrors.NotFound : schema;
    }

    public async Task<Result<FormRecordQuery>> DecideAsync(FormRecordSchema schema,
        IReadOnlyList<FormRecordConditionInput?> conditions, CancellationToken ct)
    {
        var decided = await resolver.DecideAsync(schema, new FormRecordFiltersInput(null, null, null, null, null, conditions),
            sort: null, zoneWanted: false, ct);
        return decided.IsFailure ? decided.Error : decided.Value.Query;
    }
}
