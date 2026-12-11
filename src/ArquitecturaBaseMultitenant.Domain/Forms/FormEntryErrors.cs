using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Conflictos al cargar en la app contra el estado actual de un formulario.</summary>
public static class FormEntryErrors
{
    public static readonly Error VersionChanged = Error.Conflict("Forms.Entry.VersionChanged", "A new version is available.");
    public static readonly Error Deactivated = Error.Conflict("Forms.Entry.Deactivated", "This form is deactivated.");
    public static readonly Error NotForEmployees = Error.Conflict("Forms.Entry.NotForEmployees", "This form is only for customers.");
    public static readonly Error QuestionNotFound = Error.NotFound("Forms.Entry.QuestionNotFound", "We couldn't find that question.");
}
