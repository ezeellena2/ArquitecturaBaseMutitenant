using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Features;

/// <summary>Rechazos al empezar la prueba gratis de un módulo.</summary>
public static class ModuleTrialErrors
{
    public const string NotAllowedCode = "Features.Trial.NotAllowed";
    public const string AlreadyUsedCode = "Features.Trial.AlreadyUsed";

    public static readonly Error NotAllowed = Error.Conflict(NotAllowedCode, "This module cannot be tried now.");
    public static readonly Error AlreadyUsed = Error.Conflict(AlreadyUsedCode, "The organization already tried this module.");
}
