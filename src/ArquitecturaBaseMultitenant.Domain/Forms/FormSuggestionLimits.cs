namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormSuggestionLimits
{
    public const int PerForm = Common.StructuredRecordSuggestionLimits.PerRecord;
    public const int Conditions = FormDraftLogic.MaxConditions;
    public const int Mappings = FormDraft.MaxQuestions;
}
