using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormAutoLoadPolicy
{
    internal const int RequiredCleanConfirmations = 20;

    internal static bool HasCleanHistory(IReadOnlyList<bool> latestConfirmationsWereCorrected) =>
        latestConfirmationsWereCorrected.Count == RequiredCleanConfirmations
        && latestConfirmationsWereCorrected.All(corrected => !corrected);

    internal static bool CanEnable(FormReading? reading, IReadOnlyList<FormDraftQuestion> questions)
    {
        if (reading is null || questions.Any(question => question.Rows is { MinRows: > 0 })) return false;
        var mapped = reading.Fields.Where(field => !StructuredChatPrefillData.IsChatData(field.Data)).Select(field => field.FieldId).ToHashSet();
        return questions.All(question => !RequiresAnswer(question) || mapped.Contains(question.FieldId)
            || question.FieldId == reading.AttachmentFieldId && question.MinFiles is 1);
    }

    internal static bool HasValidProposal(FormDocument document, FormReading reading, IReadOnlyList<FormDraftQuestion> questions)
    {
        var proposal = FormDocumentRecordValuePolicy.Read(document.Proposed);
        if (proposal.Any(field => field.Status == FormFixedValidationStatus.Review)) return false;
        var supplied = proposal.Where(field => field is { Status: FormFixedValidationStatus.Valid, Value: not null })
            .Select(field => field.FieldId).ToHashSet();
        return supplied.Count != 0 && questions.All(question => !RequiresAnswer(question) || supplied.Contains(question.FieldId)
            || question.FieldId == reading.AttachmentFieldId && question.MinFiles is 1);
    }

    private static bool RequiresAnswer(FormDraftQuestion question) => question.RowsOf is null && question.Required
        && question.Type is not (FormQuestionType.Calculation or FormQuestionType.Rows);
}
