namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormTemplateLimits
{
    public const int Format = 1;
    public const int Description = 300;
    public const int CategoryName = 40;
    public const int Catalogs = FormDraft.MaxQuestions;
    public const int ManualItems = 200;
    public const int Changes = 2 * (FormDraft.MaxQuestions + Catalogs + FormRuleSet.MaxRules);
}
