using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordCorrectionResolver(FormRecordMutationGuard access, IFormRecordRepository records, IFormReader forms)
{
    internal async Task<Result<FormRecordCorrectionTarget>> ResolveAsync(Guid formId, Guid recordId, bool own, CancellationToken ct)
    {
        var actor = await access.AuthorizeAsync(own, lockAccount: false, ct);
        if (actor.IsFailure) return actor.Error;
        if (await records.FindAsync(recordId, ct) is not { } record) return FormRecordErrors.NotFound;
        if (FormRecordMutationGuard.CheckRecord(record, formId, actor.Value, own) is { } invalid) return invalid;
        if (await forms.FindAsync(formId, ct) is not { } form) return FormDefinitionErrors.NotFound;
        if (form.ActiveVersion is not { } active
            || await forms.FindPublishedVersionAsync(formId, active.Id, ct) is not { } version) return FormDefinitionErrors.NotPublished;
        return new FormRecordCorrectionTarget(actor.Value, record, version, own);
    }
}

internal sealed record FormRecordCorrectionTarget(Guid ActorId, FormRecord Original, FormStoredPublishedVersionRow Published, bool Own)
{
    internal StructuredRecipient Respondent => Original.RespondentKind == FormRespondentKind.Member
        ? new StructuredRecipient(StructuredRecipientKind.Member, Original.RespondentUserId, null)
        : new StructuredRecipient(StructuredRecipientKind.Contact, null, Original.RespondentContactId);

    public override string ToString() => nameof(FormRecordCorrectionTarget);
}
