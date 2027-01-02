using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.ReferenceData;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpenIddict.EntityFrameworkCore.Models;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba que cada entidad persistida tenga su clase de datos, esquema y filtro de aislamiento. Detecta
/// modelos que dejarían datos fuera de la protección prevista.
/// </summary>
public sealed class DataClassificationTests
{
    private const string ClosedBrowserSessionType = "ArquitecturaBaseMultitenant.Domain.Authentication.ClosedBrowserSession";

    private static readonly IReadOnlyDictionary<Type, string> ContributedGlobals =
        PersistenceModelContributors.GlobalEntities(PersistenceModelContributors.Discover());
    // Excepciones globales explícitas de E2. Cada tipo nuevo se clasifica o se agrega con su motivo.
    private static readonly HashSet<string> GlobalTypes =
    [
        typeof(DataProtectionKey).FullName!,
        typeof(ApplicationUser).FullName!,
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.AccessIndex.UserTenantAccess",
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.AccessIndex.LoginInvitation", // Índice técnico mínimo para OTP de invitación; sólo triggers escriben.
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.AccessIndex.MemberAccessRole", // Rol sistémico reservado; sólo triggers tienen acceso, no el runtime.
        typeof(LoginMethod).FullName!,
        typeof(LoginCode).FullName!,
        typeof(AccountDeletionCancelTicket).FullName!, // Comprobante global de cuenta, ligado a usuario y acción.
        typeof(ConsumerDataRetention).FullName!, // Sólo claves de fila/partes, motivo técnico, vencimiento y finalización; sin copia personal.
        typeof(LoginAudit).FullName!,
        typeof(PlatformAuthenticator).FullName!, // Segundo factor del operador (E9): clave protegida, global como su cuenta.
        typeof(PlatformRecoveryCode).FullName!, // Sólo hashes con clave de los códigos de recuperación del operador.
        typeof(PlatformFactorChallenge).FullName!, // Desafío pendiente ligado al navegador, anterior a cualquier sesión.
        typeof(PlatformSession).FullName!, // Evidencia del segundo factor de una sesión de Plataforma.
        ClosedBrowserSessionType, // Hash de la cookie de una sesión cerrada con «Salir» (KAN-739), sin cuenta.
        typeof(PlatformFactorOperation).FullName!, // Vínculo durable de idempotencia de las operaciones del factor.
        typeof(PlatformDurableIdempotencyBinding).FullName!, // Vínculo común de idempotencia durable sin organización (ADR 0077 §3, KAN-457).
        typeof(ArquitecturaBaseMultitenant.Domain.Files.PlatformStoredFile).FullName!, // Archivos cuyo dueño es Plataforma (ADR 0075).
        typeof(NotificationRead).FullName!, // Qué avisos de la campana abrió cada cuenta: global y por cuenta, como sus métodos.
        typeof(Tenant).FullName!,
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.TenantCounters", // Agregados globales técnicos mantenidos por triggers; no contiene filas privadas.
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.PendingTenantOwner", // Contacto global del Dueño invitado por Plataforma; un trigger lo borra cuando la invitación deja de estar pendiente.
        typeof(ReservedTenantSlug).FullName!, // Reservas globales que impiden colisiones de dominios entre organizaciones.
        typeof(ModuleTrial).FullName!, // Pruebas usadas por organización: registro comercial de Plataforma.
        typeof(ModulePrice).FullName!, // Precios del catálogo, iguales para todas.
        typeof(TenantLimitOverride).FullName!, // Excepciones que da Plataforma, leídas con la organización del contexto.
        typeof(ModuleRequest).FullName!, // Pedidos por organización con lectura global de Plataforma.
        typeof(TenantDomain).FullName!, // Verificación de dominios global, administrada desde cada organización.
        typeof(PlatformSettings).FullName!,
        typeof(PlatformJiraConnection).FullName!, // Una cuenta técnica de Plataforma independiente de Soporte.
        typeof(PlatformOpenRouterCredential).FullName!, // Conexión general protegida y exclusiva de Plataforma.
        typeof(ModuleOffer).FullName!, // Decisión global de Plataforma para todo el catálogo.
        typeof(TenantFeature).FullName!, // Habilitaciones administradas globalmente por Plataforma.
        typeof(PlatformPermissionAssignment).FullName!, // Autorización global de operadores, independiente de una organización.
        typeof(AccountRecoveryRequest).FullName!, // «Recuperar mi cuenta»: pedido público global, anterior a cualquier sesión u organización.
        typeof(AccountRecoveryNotice).FullName!, // Marca técnica global del aviso, dependiente del pedido; no cambia su versión.
        typeof(ScheduledJobRun).FullName!, // Historial técnico del calendario global de Plataforma.
        typeof(SecurityEvent).FullName!,
        typeof(OutboxMessage).FullName!,
        typeof(LegalDocument).FullName!,
        typeof(LegalDocumentContent).FullName!,
        typeof(LegalAcceptance).FullName!,
        typeof(DataExport).FullName!, // La solicitud y su archivo pertenecen a la cuenta, incluso desde Empresa.
        typeof(IdentityUserClaim<Guid>).FullName!,
        typeof(IdentityUserLogin<Guid>).FullName!,
        typeof(IdentityUserToken<Guid>).FullName!,
        typeof(OpenIddictEntityFrameworkCoreApplication<Guid>).FullName!,
        typeof(OpenIddictEntityFrameworkCoreAuthorization<Guid>).FullName!,
        typeof(OpenIddictEntityFrameworkCoreScope<Guid>).FullName!,
        typeof(OpenIddictEntityFrameworkCoreToken<Guid>).FullName!,
        "ArquitecturaBaseMultitenant.Infrastructure.Idempotency.IdempotencyKey",
        "ArquitecturaBaseMultitenant.Infrastructure.Caching.CacheTagVersion", // Generación de cada etiqueta de caché (ADR 0052): alcance y versión, sin datos de negocio.
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.PlatformClassificationOffer", // Tarifa y comprobante de Plataforma, sin contenido.
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.PlatformClassificationOperation", // Cargo de Plataforma, sin texto del pedido.
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.PlatformClassificationPeriod", // Acumulados de Plataforma por día y mes UTC.
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.RateLimitCounter", // Contador durable de una cuota (E9): clave técnica y número, sin IP completa.
        "ArquitecturaBaseMultitenant.Infrastructure.Persistence.MessageQuotaBucket", // Contador por hora de un tope de correo o de códigos (ADR 0063): HMAC y número, sin nadie en claro.
        typeof(Currency).FullName!,
        typeof(CurrencyTranslation).FullName!,
        typeof(Country).FullName!,
        typeof(CountryTranslation).FullName!,
        typeof(ReferenceTimeZone).FullName!,
        typeof(TimeZoneCountry).FullName!,
        typeof(TimeZoneTranslation).FullName!,
        typeof(Culture).FullName!,
        typeof(CultureTranslation).FullName!,
        typeof(TaxIdType).FullName!,
        typeof(TaxIdTypeTranslation).FullName!,
    ];

    [Fact]
    public void Every_mapped_entity_has_one_class_schema_and_filter()
    {
        var entities = ArchitectureModel.EntityTypes()
            .Where(entity => entity.BaseType is null && !entity.IsOwned())
            .ToArray();

        Assert.NotEmpty(entities);
        Assert.Empty(entities.Select(entity => DescribeViolation(entity.ClrType, entity.GetSchema(),
                entity.GetDeclaredQueryFilters().Select(filter => filter.Key!)))
            .OfType<string>());
    }

    /// <summary>Una excepción global nombra una entidad del modelo: la lista no guarda tipos que ya no existen o que todavía no se mapean.</summary>
    [Fact]
    public void Every_global_exception_names_a_mapped_entity()
    {
        var mapped = ArchitectureModel.EntityTypes().Select(entity => entity.ClrType.FullName!).ToHashSet(StringComparer.Ordinal);

        Assert.Empty(GlobalTypes.Where(type => !mapped.Contains(type)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Detector_rejects_unclassified_misplaced_and_unfiltered_entities()
    {
        Assert.NotNull(DescribeViolation(typeof(UnclassifiedProbe), "platform", []));
        Assert.NotNull(DescribeViolation(typeof(PrivateProbe), "platform", ["Tenant"]));
        Assert.NotNull(DescribeViolation(typeof(PrivateProbe), "tenant", []));
        Assert.NotNull(DescribeViolation(typeof(PublicProbe), "public_site", ["Tenant"]));
        Assert.NotNull(DescribeViolation(typeof(SharedProbe), "engagement", ["Parties", "Public"]));
        Assert.NotNull(DescribeViolation(typeof(MixedProbe), "tenant", ["Tenant"]));

        Assert.Null(DescribeViolation(typeof(PrivateProbe), "tenant", ["Tenant"]));
        Assert.Null(DescribeViolation(typeof(PublicProbe), "public_site", ["Public"]));
        Assert.Null(DescribeViolation(typeof(SharedProbe), "engagement", ["Parties"]));
    }

    private static string? DescribeViolation(Type type, string? schema, IEnumerable<string> filterNames)
    {
        var hasTenant = typeof(ITenantOwned).IsAssignableFrom(type);
        var hasPublic = typeof(IPublishedByBusiness).IsAssignableFrom(type);
        var hasParties = typeof(IConsumerBusinessShared).IsAssignableFrom(type);
        var categories = (hasTenant ? 1 : 0) + (hasPublic ? 1 : 0) + (hasParties ? 1 : 0);
        var filters = filterNames.ToHashSet(StringComparer.Ordinal);
        var expectedSchema = hasTenant ? "tenant" : hasPublic ? "public_site"
            : hasParties ? "engagement"
            : ContributedGlobals.TryGetValue(type, out var contributedSchema) ? contributedSchema
            : IsIdentityGlobal(type) ? "identity" : "platform";
        var expectedFilter = hasTenant ? "Tenant" : hasPublic ? "Public"
            : hasParties ? "Parties" : null;
        var isolationFilters = new[] { "Tenant", "Public", "Parties" };

        if (categories > 1 || categories == 0 && !GlobalTypes.Contains(type.FullName!)
            && !ContributedGlobals.ContainsKey(type) || categories != 0 && ContributedGlobals.ContainsKey(type))
        {
            return $"{type.FullName}: missing or conflicting data classification.";
        }

        if (schema != expectedSchema || isolationFilters
            .Where(filter => filters.Contains(filter))
            .Where(filter => filter != expectedFilter)
            .Any() || expectedFilter is not null && !filters.Contains(expectedFilter))
        {
            return $"{type.FullName}: expected schema {expectedSchema} and filter {expectedFilter ?? "<none>"}.";
        }

        if (typeof(ISoftDeletable).IsAssignableFrom(type) && !filters.Contains("SoftDelete"))
        {
            return $"{type.FullName}: missing SoftDelete filter.";
        }

        return null;
    }

    private static bool IsIdentityGlobal(Type type) => type == typeof(ApplicationUser)
        || type.FullName == "ArquitecturaBaseMultitenant.Infrastructure.Persistence.AccessIndex.UserTenantAccess"
        || type.FullName == "ArquitecturaBaseMultitenant.Infrastructure.Persistence.AccessIndex.LoginInvitation"
        || type.FullName == "ArquitecturaBaseMultitenant.Infrastructure.Persistence.AccessIndex.MemberAccessRole"
        || type == typeof(LoginMethod) || type == typeof(LoginCode) || type == typeof(LoginAudit) || type == typeof(AccountDeletionCancelTicket)
        || type == typeof(PlatformAuthenticator) || type == typeof(PlatformRecoveryCode) || type == typeof(PlatformFactorChallenge)
        || type == typeof(PlatformSession) || type == typeof(PlatformFactorOperation) || type.FullName == ClosedBrowserSessionType
        || type == typeof(ConsumerDataRetention) || type == typeof(NotificationRead)
        || type == typeof(IdentityUserClaim<Guid>) || type == typeof(IdentityUserLogin<Guid>)
        || type == typeof(IdentityUserToken<Guid>) || type == typeof(LegalAcceptance)
        || type.FullName == "ArquitecturaBaseMultitenant.Infrastructure.Persistence.MessageQuotaBucket";

#pragma warning disable CA1812 // Casos de control que solo se inspeccionan por tipo.
    private sealed class UnclassifiedProbe;

    private sealed class PrivateProbe : ITenantOwned
    {
        public Guid TenantId => Guid.Empty;
    }

    private sealed class PublicProbe : IPublishedByBusiness
    {
        public Guid BusinessTenantId => Guid.Empty;

        public bool IsPublished => false;
    }

    private sealed class SharedProbe : IConsumerBusinessShared
    {
        public Guid ConsumerTenantId => Guid.Empty;

        public Guid BusinessTenantId => Guid.Empty;

        public void ReplaceConsumerCopy() { }
    }

    private sealed class MixedProbe : ITenantOwned, IPublishedByBusiness
    {
        public Guid TenantId => Guid.Empty;

        public Guid BusinessTenantId => Guid.Empty;

        public bool IsPublished => false;
    }
#pragma warning restore CA1812
}
