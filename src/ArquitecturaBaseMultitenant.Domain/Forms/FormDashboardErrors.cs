using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores al guardar los ajustes personales del tablero de respuestas (E15); los textos están en FormsTexts.</summary>
public static class FormDashboardErrors
{
    public const string SettingsInvalidCode = "Forms.Dashboard.SettingsInvalid";

    public static Error SettingsInvalid(string field) =>
        new ValidationError(SettingsInvalidCode, "The dashboard settings aren't valid.",
            new Dictionary<string, string[]> { [field] = [SettingsInvalidCode] }, ErrorType.Validation);
}
