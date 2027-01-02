using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Platform;

/// <summary>
/// Una consulta vencida, de otro operador o de otra organización se contesta igual que un caso que no existe: la respuesta no confirma nada.
/// </summary>
public static class WorkCaseErrors
{
    public const string NotFoundCode = "Platform.StuckWork.CaseNotFound";
    public const string ChangedCode = "Platform.StuckWork.CaseChanged";
    public const string NotTakenCode = "Platform.StuckWork.CaseNotTaken";
    public const string NotApplicableCode = "Platform.StuckWork.ActionNotApplicable";

    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "Case not found.");
    public static readonly Error Changed = Error.Conflict(ChangedCode, "The case changed since it was read.");
    public static readonly Error NotTaken = Error.Conflict(NotTakenCode, "The operator must take the case first.");
    public static readonly Error NotApplicable = Error.UnprocessableEntity(NotApplicableCode, "The action does not apply to this case.");
}
