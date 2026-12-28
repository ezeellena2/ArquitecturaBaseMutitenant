using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Features;

/// <summary>Errores del pedido y su decisión. El catálogo usa TenantFeatureErrors para claves que no se pueden ver.</summary>
public static class ModuleRequestErrors
{
    public const string NotFoundCode = "Features.Request.NotFound";
    public const string NotAllowedCode = "Features.Request.NotAllowed";
    public const string AlreadyPendingCode = "Features.Request.AlreadyPending";
    public const string AlreadyOnCode = "Features.Request.AlreadyOn";
    public const string NotPendingCode = "Features.Request.NotPending";
    public const string ExpiryInPastCode = "Features.Request.ExpiryInPast";
    public const string ExpiryShortensCode = "Features.Request.ExpiryShortens";
    public const string OrganizationUnavailableCode = "Features.Organization.Unavailable";

    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "The module request was not found.");
    public static readonly Error NotAllowed = Error.Conflict(NotAllowedCode, "This module is no longer offered.");
    public static readonly Error AlreadyPending = Error.Conflict(AlreadyPendingCode, "There is already a pending request for this module.");
    public static readonly Error AlreadyOn = Error.Conflict(AlreadyOnCode, "This module is already active without an end date.");
    public static readonly Error NotPending = Error.Conflict(NotPendingCode, "The request has already been resolved or canceled.");
    public static readonly ValidationError ExpiryInPast = new(ExpiryInPastCode, "Choose today or a later date.",
        new Dictionary<string, string[]> { ["expiresOn"] = [ExpiryInPastCode] });
    /// <summary>La aplicación incluye el último día vigente en el mensaje, en el idioma del operador.</summary>
    public static ValidationError ExpiryShortens(string messageWithCurrentDate) =>
        new(ExpiryShortensCode, "The new term cannot shorten the current one.",
            new Dictionary<string, string[]> { ["expiresOn"] = [messageWithCurrentDate] });
    public static readonly Error OrganizationUnavailable = Error.Conflict(OrganizationUnavailableCode, "The organization is suspended or closed.");
}
