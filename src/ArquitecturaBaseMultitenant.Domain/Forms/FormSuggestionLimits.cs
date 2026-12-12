namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormSuggestionLimits
{
    public const int PerForm = 20;
    public const int Conditions = FormDraftLogic.MaxConditions;
    public const int Mappings = FormDraft.MaxQuestions;
}
