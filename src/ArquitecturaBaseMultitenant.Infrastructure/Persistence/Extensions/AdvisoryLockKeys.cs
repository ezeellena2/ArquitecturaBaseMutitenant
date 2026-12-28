using System.Globalization;
using ArquitecturaBaseMultitenant.Domain.Authentication;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;

/// <summary>Claves estables de locks tenant y del seed global entre réplicas de la Api.</summary>
internal static class AdvisoryLockKeys
{
    public const string ReferenceDataSeed = "p:ref:seed";
    public const string Seed = "seed:database";

    /// <summary>
    /// Serializa los cambios de un operador de Plataforma y de sus permisos (cambiarlos, quitarlo, suspenderlo, empezar su
    /// baja o restablecer su autenticador) con lo que decide por los permisos vigentes de un operador, que lee después de
    /// tomarlo. También protege al último operador que administra operadores.
    /// </summary>
    public const string PlatformOperators = "global:platform-operators";

    /// <summary>Serializa la numeración de las versiones de un tipo de documento legal.</summary>
    public static string LegalDocument(ArquitecturaBaseMultitenant.Domain.Legal.LegalDocumentKind kind) =>
        "global:legal-document:" + kind;

    public static string Account(Guid userId)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user ID is required.", nameof(userId));
        return "u:" + userId.ToString("N", CultureInfo.InvariantCulture) + ":lock:account";
    }

    public static string ExternalGoogleSubject(string subject) => "google:subject:" + subject;

    public static string ExternalPhone(string phone) => "phone:identity:" + phone;

    public static string ExternalGoogleEmail(string email) => "google:email:" + email;

    public static string TenantDomain(string domain)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);
        return "global:tenant-domain:" + domain;
    }

    public static string ModuleOffer(string key) => "global:module-offer:" + key;

    public static string TenantState(Guid tenantId) => For(tenantId, "platform-administration", "state");

    /// <summary>Un lock por organización y módulo: dos altas a la vez, aun con distinto origen, no dejan dos filas (ADR 0069).</summary>
    public static string TenantFeature(Guid tenantId, string key) => For(tenantId, "feature", key);

    public static string PersonalSpace(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A personal space lock requires a user ID.", nameof(userId));
        }

        return "u:" + userId.ToString("N", CultureInfo.InvariantCulture) + ":lock:personal-space";
    }

    /// <summary>Un lock global por destino normalizado, compartido entre propósitos de ingreso.</summary>
    public static string LoginCode(LoginCodeDestination destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return "login-code:" + destination.Value;
    }

    /// <summary>El mismo lock para el correo o el teléfono de una invitación: el ingreso y la invitación no se cruzan.</summary>
    public static string LoginCode(ArquitecturaBaseMultitenant.Domain.Invitations.InvitationIdentity destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return "login-code:" + destination.Value;
    }

    public static string For(Guid tenantId, string resource, Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("A lock requires a non-empty resource ID.", nameof(id));
        }

        return For(tenantId, resource, id.ToString("N", CultureInfo.InvariantCulture));
    }

    public static string For(Guid tenantId, string resource, string id)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A lock requires a non-empty tenant ID.", nameof(tenantId));
        }

        if (string.IsNullOrWhiteSpace(resource))
        {
            throw new ArgumentException("A lock requires a resource name.", nameof(resource));
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("A lock requires a resource ID.", nameof(id));
        }

        return "t:" + tenantId.ToString("N", CultureInfo.InvariantCulture) + ":lock:" + resource + ":" + id;
    }
}
