using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;
using ArquitecturaBaseMultitenant.Domain.Auditing;

namespace ArquitecturaBaseMultitenant.Application.Resources;

/// <summary>Traduce las entradas y sus cambios con los textos del núcleo y de los módulos instalados.</summary>
public static class AuditTexts
{
    internal static ResourceManager ResourceManager { get; } =
        new("ArquitecturaBaseMultitenant.Application.Resources.Audit", typeof(AuditTexts).Assembly);

    public static string Action(AuditAction action) => Get("AuditAction." + action);

    public static string Entity(string entityType, IEnumerable<IAuditTextSource> modules) =>
        Find("Entity." + entityType, modules) ?? Get("Entity." + entityType);

    public static string Actor(AuditActorKind actorKind) => Get("Actor." + actorKind);

    public static string Actor(AuditActorKind actorKind, string? name) => actorKind != AuditActorKind.Integration
        ? Actor(actorKind)
        : name is null ? Get("Actor.IntegrationGeneric") : Actor(actorKind).Replace("{0}", name, StringComparison.Ordinal);

    /// <summary>Cómo se lee el canal al lado de quién («por WhatsApp»). El nombre lo aporta su módulo; sin él queda uno genérico.</summary>
    public static string Channel(AuditChannel channel, IEnumerable<IAuditTextSource> modules) =>
        Find("Channel." + channel, modules) ?? Get("Channel.Linked");

    public static string Field(string field) => Get("Field." + field);

    /// <summary>El nombre de un campo del detalle; null si no tiene, y entonces el campo no se muestra.</summary>
    public static string? FieldOrNull(string field) =>
        ResourceManager.GetString("Field." + field, CultureInfo.CurrentUICulture);

    /// <summary>Un estado en palabras de las pantallas («Deshabilitado»); null si no tiene.</summary>
    public static string? Status(string entityType, string status) =>
        ResourceManager.GetString($"Value.{entityType}.Status.{status}", CultureInfo.CurrentUICulture);

    /// <summary>
    /// «Qué» de una entrada: <c>AuditSummary.{entidad}.{variante}</c>, después <c>.{acción}</c> y después el de la
    /// entidad. La variante nombra un cambio más preciso que la acción, como «Deshabilitó a {0}» en lugar de «Cambió
    /// los datos de {0}», o un campo solo, como «Cambió la zona de {0}». Un texto con {0} pide el nombre de lo afectado;
    /// sin nombre, se salta. Sin ningún texto, «{acción} {entidad}».
    /// </summary>
    public static string Summary(AuditAction action, string entityType, string? affectedDisplayName,
        string? variant, IEnumerable<IAuditTextSource> modules)
    {
        var named = !string.IsNullOrWhiteSpace(affectedDisplayName);
        string?[] keys =
        [
            variant is null ? null : $"AuditSummary.{entityType}.{variant}",
            $"AuditSummary.{entityType}.{action}",
            $"AuditSummary.{entityType}",
        ];
        foreach (var key in keys.OfType<string>())
        {
            if (Find(key, modules) is not { } template) continue;
            if (!template.Contains("{0}", StringComparison.Ordinal)) return template;
            if (named) return template.Replace("{0}", affectedDisplayName, StringComparison.Ordinal);
        }

        var entity = Entity(entityType, modules);
        return named
            ? $"{Action(action)} {entity} · {affectedDisplayName}"
            : $"{Action(action)} {entity}";
    }

    public static string WholeOrganization() => Get("Location.Organization");
    public static string NoRoles() => Get("Value.NoRoles");
    public static string OrganizationCreationReason() => Get("Platform.OrganizationCreationReason");
    public static string OrganizationRetryReason() => Get("Platform.OrganizationRetryReason");
    public static string PublicPageMetadataReadReason() => Get("Platform.PublicPageMetadataReadReason");
    public static string DomainMetadataReadReason() => Get("Platform.DomainMetadataReadReason");
    public static string OperatorInvitationReason() => Get("Platform.OperatorInvitationReason");
    public static string OperatorInvitationResendReason() => Get("Platform.OperatorInvitationResendReason");
    public static string OperatorInvitationRevokeReason() => Get("Platform.OperatorInvitationRevokeReason");
    public static string LegalPublicationReason() => Get("Platform.LegalPublicationReason");
    public static string PlatformAuthenticatorConfiguredReason() => Get("Platform.AuthenticatorConfiguredReason");
    public static string PlatformRecoveryCodeUsedReason() => Get("Platform.RecoveryCodeUsedReason");
    public static string PlatformReauthenticatedReason() => Get("Platform.ReauthenticatedReason");
    public static string SecurityEvent(SecurityEventType type) => Get("SecurityEvent." + type);
    /// <summary>«Qué» de un ingreso; el de un método que nombra a un módulo lo aporta ese módulo.</summary>
    public static string SignIn(ArquitecturaBaseMultitenant.Domain.Authentication.LoginAuditMethod method,
        IEnumerable<IAuditTextSource> modules)
    {
        var key = "SignIn." + method;
        return Find(key, modules) ?? Get(key);
    }
    public static string SignInFailed(string reason) => Get("SignIn.Failed").Replace("{0}", reason, StringComparison.Ordinal);
    public static string ActorRole(AuditActorKind actorKind) => Get("ActorRole." + actorKind);
    public static string PlatformTarget() => Get("Target.Platform");
    public static string UnknownAccount() => Get("Target.UnknownAccount");

    private static string? Find(string key, IEnumerable<IAuditTextSource> modules) =>
        ResourceManager.GetString(key, CultureInfo.CurrentUICulture)
        ?? modules.Select(module => module.Find(key, CultureInfo.CurrentUICulture)).FirstOrDefault(text => text is not null);

    internal static string BrandFont(string key) => Get("Value.OrganizationBrand.Font." + key);

    private static string Get(string key) => ResourceManager.GetString(key, CultureInfo.CurrentUICulture) ??
        ResourceManager.GetString("Fallback", CultureInfo.CurrentUICulture) ?? "Registro";
}
