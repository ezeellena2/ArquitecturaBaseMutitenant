using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Authorization;

public static class RoleErrors
{
    public const string NameRequiredCode = "Roles.Role.NameRequired";
    public const string NameTooLongCode = "Roles.Role.NameTooLong";
    public const string DescriptionTooLongCode = "Roles.Role.DescriptionTooLong";
    public const string InvalidScopeCode = "Roles.Role.InvalidScope";
    public const string CompanyRequiredCode = "Roles.Role.CompanyRequired";
    public const string CompanyNotAllowedCode = "Roles.Role.CompanyNotAllowed";
    public const string PermissionNotFoundCode = "Roles.Role.PermissionNotFound";
    public const string PermissionScopeInvalidCode = "Roles.Role.PermissionScopeInvalid";
    public const string SystemRoleCannotChangeCode = "Roles.Role.SystemRoleCannotChange";
    public const string SystemRoleNameReservedCode = "Roles.Role.SystemRoleNameReserved";
    public const string NotFoundCode = "Roles.Role.NotFound";
    public const string AlreadyExistsCode = "Roles.Role.AlreadyExists";
    public const string HasUsersCode = "Roles.Role.HasUsers";
    public const string ScopeChangeHasUsersCode = "Roles.Role.ScopeChangeHasUsers";
    public const string HasModuleAssignmentsCode = "Roles.Role.HasModuleAssignments";
    public const string PermissionsNotHeldCode = "Roles.Role.PermissionsNotHeld";
    /// <summary>Quitar un permiso que sigue incluido por otro que queda (260): solo vuelve al asistente como dato, nunca como HTTP.</summary>
    public const string PermissionIncludedCode = "Roles.Role.PermissionIncluded";
    /// <summary>El nombre que escribió el asistente es de más de un rol: solo vuelve al asistente como dato, nunca como HTTP.</summary>
    public const string AmbiguousCode = "Roles.Role.Ambiguous";

    public const string UserCountKey = "userCount";

    public static readonly Error NameRequired = Error.Validation(NameRequiredCode, "A role name is required.");
    public static readonly Error NameTooLong = Error.Validation(NameTooLongCode, "The role name is too long.");
    public static readonly Error DescriptionTooLong = Error.Validation(DescriptionTooLongCode, "The role description is too long.");
    public static readonly Error InvalidScope = Error.Validation(InvalidScopeCode, "The role scope is invalid.");
    public static readonly Error CompanyRequired = Error.Validation(CompanyRequiredCode, "A company is required for this role scope.");
    public static readonly Error CompanyNotAllowed = Error.Validation(CompanyNotAllowedCode, "A company is not allowed for this role scope.");
    public static readonly Error PermissionNotFound = Error.Validation(PermissionNotFoundCode, "A permission is not in the catalog.");
    public static readonly Error PermissionScopeInvalid = Error.Validation(PermissionScopeInvalidCode, "A permission is not available for this role scope.");
    public static readonly Error SystemRoleCannotChange = Error.Forbidden(SystemRoleCannotChangeCode, "System roles cannot be changed.");
    public static readonly Error SystemRoleNameReserved = Error.Conflict(SystemRoleNameReservedCode, "The name is reserved for a system role.");
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "The role was not found.");
    public static readonly Error AlreadyExists = Error.Conflict(AlreadyExistsCode, "A role with that name already exists.");
    public static readonly Error Ambiguous = Error.Validation(AmbiguousCode, "More than one role matches.");

    /// <summary>ADR 0061: nadie da ni quita en un rol un permiso que no tiene en ese alcance.</summary>
    public static readonly Error PermissionsNotHeld = Error.Forbidden(PermissionsNotHeldCode, "You cannot give or take away permissions you do not have.");
    public static readonly Error HasModuleAssignments = Error.Conflict(HasModuleAssignmentsCode,
        "The role still has assignments in a module and cannot be deleted or moved.");

    public static Error HasUsers(int userCount) => Error.Conflict(HasUsersCode,
        "The role still has users assigned.", new Dictionary<string, object?> { [UserCountKey] = userCount });

    /// <summary>Como al borrarlo: con personas asignadas, el rol no cambia dónde vale (decisión D2).</summary>
    public static Error ScopeChangeHasUsers(int userCount) => Error.Conflict(ScopeChangeHasUsersCode,
        "The role still has users assigned and cannot change its scope.",
        new Dictionary<string, object?> { [UserCountKey] = userCount });
}
