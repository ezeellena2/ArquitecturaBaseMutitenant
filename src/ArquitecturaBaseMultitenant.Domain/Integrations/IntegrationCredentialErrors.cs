using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Integrations;

public static class IntegrationCredentialErrors
{
    public const string NotFoundCode = "Integrations.Credential.NotFound";
    public const string NameTakenCode = "Integrations.Credential.NameTaken";
    public const string AlreadyRevokedCode = "Integrations.Credential.AlreadyRevoked";
    public const string OwnerRoleNotAllowedCode = "Integrations.Credential.OwnerRoleNotAllowed";
    public const string InvalidCode = "Integrations.Credential.Invalid";
    public const string ModuleDisabledCode = "Integrations.ModuleDisabled";
    public const string SecretAlreadyIssuedCode = "Integrations.Credential.SecretAlreadyIssued";

    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "The integration was not found.");
    public static readonly Error NameTaken = Error.Conflict(NameTakenCode, "An active integration has this name.");
    public static readonly Error AlreadyRevoked = Error.Conflict(AlreadyRevokedCode, "This integration was already revoked.");
    public static readonly Error OwnerRoleNotAllowed = Error.UnprocessableEntity(OwnerRoleNotAllowedCode,
        "An integration cannot have the Owner role.");
    public static readonly Error Invalid = Error.Unauthorized(InvalidCode, "The integration credential is invalid.");
    public static readonly Error ModuleDisabled = Error.Conflict(ModuleDisabledCode,
        "The Integrations module is turned off for this organization.");
    public static readonly Error SecretAlreadyIssued = Error.Conflict(SecretAlreadyIssuedCode,
        "The secret has already been shown. If you did not save it, generate a new one.");
}
