using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed partial class FormRecordWriter
{
    internal async Task<Result<FormRecordPreparedWrite>> PrepareCorrectionAsync(FormVersion version, StructuredRecordCapture capture,
        IReadOnlyCollection<Guid> retainedFileFields, IReadOnlyCollection<Guid> accounts,
        IReadOnlyDictionary<(Guid FieldId, Guid ChoiceId), string> keptChoiceFields, CancellationToken ct)
    {
        var questions = version.ReadQuestions();
        var plan = FormRecordLogicPolicy.Prepare(questions, capture, FormRecord.WebChannel, retainedFileFields);
        return plan.IsSuccess
            ? await PrepareValuesAsync(plan.Value, questions, capture, FormRecord.WebChannel, accounts, keptChoiceFields, ct)
            : plan.Error;
    }
}

internal sealed record FormRecordPreparedWrite(FormRecordSealedCapture Capture, HashSet<(Guid CatalogId, Guid MemberId)> RedactedChoices,
    Guid? LocationAccountId);
