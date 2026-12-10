using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormSettingsErrors
{
    public const string InvalidCode = "Forms.Settings.Invalid";
    public static readonly Error Invalid = Error.Validation(InvalidCode, "Choose a size within the allowed range.");
}
