using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Tenancy;

/// <summary>
/// Centraliza los errores de acceso por el estado de una organización y los cambios de estado no
/// permitidos. Cada código conserva el motivo para la API y las traducciones.
/// </summary>
public static class TenantErrors
{
    public const string NotFoundCode = "Tenancy.Tenant.NotFound";
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "The organization was not found.");
    public const string AmbiguousCode = "Tenancy.Tenant.Ambiguous";
    /// <summary>Un nombre escrito coincide con varias: no se elige ninguna.</summary>
    public static readonly Error Ambiguous = Error.Validation(AmbiguousCode, "That name matches more than one organization.");
    public const string SuspendedCode = "Tenancy.Tenant.Suspended";
    public const string PendingApprovalCode = "Tenancy.Tenant.PendingApproval";
    public const string ProvisioningCode = "Tenancy.Tenant.Provisioning";
    public const string ClosedCode = "Tenancy.Tenant.Closed";
    public const string InvalidTransitionCode = "Tenancy.Tenant.InvalidTransition";
    public const string ProvisioningConflictCode = "Tenancy.Tenant.ProvisioningConflict";
    public const string NameRequiredCode = "Tenancy.Tenant.NameRequired";
    public const string NameTooLongCode = "Tenancy.Tenant.NameTooLong";
    public const string MaintenanceCode = "Tenancy.Tenant.Maintenance";
    public const string ReloadRequiredCode = "Tenancy.Tenant.ReloadRequired";
    public const string DataUnavailableCode = "Tenancy.Tenant.DataUnavailable";

    public static readonly Error Suspended = Error.Forbidden(SuspendedCode, "The organization is suspended.");
    public static readonly Error PendingApproval = Error.Forbidden(PendingApprovalCode, "The organization is awaiting approval.");
    public static readonly Error Provisioning = Error.Forbidden(ProvisioningCode, "The organization is being provisioned.");
    public static readonly Error Closed = Error.Forbidden(ClosedCode, "The organization is closed.");
    public static readonly Error InvalidTransition = Error.Conflict(InvalidTransitionCode, "The organization cannot change to that state.");
    public static readonly Error ProvisioningConflict = Error.Conflict(ProvisioningConflictCode,
        "The organization already exists with different provisioning data.");
    public static readonly Error NameRequired = Error.Validation(NameRequiredCode, "An organization name is required.");
    public static readonly Error NameTooLong = Error.Validation(NameTooLongCode, "The organization name is too long.");

    /// <summary>
    /// Sus datos se están moviendo (ADR 0081). Llega antes de ejecutar: este pedido no hizo nada. Su texto no lo dice, porque uno anterior
    /// pudo guardarse y perder la respuesta, y la persona lo cargaría otra vez.
    /// </summary>
    public static readonly Error Maintenance = Error.ServiceUnavailable(MaintenanceCode, "The organization is under maintenance.");

    /// <summary>La sesión entró antes del último mantenimiento: lo que leyó es de antes y tiene que volver a entrar. Este pedido no hizo nada.</summary>
    public static readonly Error ReloadRequired = Error.ServiceUnavailable(ReloadRequiredCode,
        "The organization was under maintenance after this session started.");

    /// <summary>La base de la organización no responde. Puede pasar a la mitad: el resultado de una escritura queda sin confirmar.</summary>
    public static readonly Error DataUnavailable = Error.ServiceUnavailable(DataUnavailableCode, "The organization data is unavailable.");
}
