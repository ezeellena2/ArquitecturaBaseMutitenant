using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.ReferenceData;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.AccessIndex;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using OpenIddict.EntityFrameworkCore.Models;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;

/// <summary>Revisa al construir el modelo que cada entidad sea global permitida o tenga exactamente una clase, esquema y filtro de aislamiento. Falla al arrancar si aparece una tabla sin esa protección.</summary>
internal static class TenantIsolationModelValidator
{
    public static void Validate(IReadOnlyModel model, IReadOnlyDictionary<Type, string>? contributedGlobals = null)
    {
        foreach (var entity in model.GetEntityTypes().Where(type => type.BaseType is null && !type.IsOwned()))
        {
            var type = entity.ClrType;
            var isTenant = typeof(ITenantOwned).IsAssignableFrom(type);
            var isPublic = typeof(IPublishedByBusiness).IsAssignableFrom(type);
            var isShared = typeof(IConsumerBusinessShared).IsAssignableFrom(type);
            var categoryCount = (isTenant ? 1 : 0) + (isPublic ? 1 : 0) + (isShared ? 1 : 0);
            var schema = entity.GetSchema();
            var contributedGlobal = contributedGlobals?.ContainsKey(type) == true;
            var filters = entity.GetDeclaredQueryFilters().Select(filter => filter.Key).ToHashSet(StringComparer.Ordinal);
            var requiredFilter = isTenant ? ModelBuilderExtensions.TenantFilter
                : isPublic ? ModelBuilderExtensions.PublicFilter
                : isShared ? ModelBuilderExtensions.PartiesFilter : null;
            var expectedSchema = isTenant ? Schemas.Tenant
                : isPublic ? Schemas.PublicSite
                : isShared ? Schemas.Engagement : null;

            if (categoryCount > 1 || typeof(IGlobalSecurityAudited).IsAssignableFrom(type) && categoryCount != 0
                || (categoryCount == 0 && !IsKnownGlobal(type) && !contributedGlobal) ||
                (contributedGlobal && (categoryCount != 0 || schema != contributedGlobals![type])) ||
                (categoryCount == 1 && (schema != expectedSchema || !filters.Contains(requiredFilter!))) ||
                (categoryCount == 0 && (schema is not (Schemas.Platform or Schemas.Identity) ||
                    filters.Overlaps([ModelBuilderExtensions.TenantFilter,
                        ModelBuilderExtensions.PublicFilter, ModelBuilderExtensions.PartiesFilter]))))
            {
                throw new InvalidOperationException(
                    $"Entity {type.FullName} in schema {schema ?? "<none>"} has an invalid data classification or isolation filter.");
            }

            if (typeof(ISoftDeletable).IsAssignableFrom(type) && !filters.Contains(ModelBuilderExtensions.SoftDeleteFilter))
            {
                throw new InvalidOperationException($"Entity {type.Name} is soft deletable but has no SoftDelete filter.");
            }
        }
    }

    // Las sesiones del navegador: la de Plataforma (E9) y los cierres de «Salir» (KAN-739), globales como la cuenta.
    private static readonly HashSet<Type> BrowserSessionTypes = [typeof(PlatformSession), typeof(ClosedBrowserSession)];

    private static bool IsKnownGlobal(Type type) =>
        type == typeof(DataProtectionKey) ||
        type == typeof(ApplicationUser) ||
        type == typeof(LoginMethod) ||
        type == typeof(LoginCode) ||
        type == typeof(AccountDeletionCancelTicket) ||
        type == typeof(ConsumerDataRetention) ||
        type == typeof(LoginAudit) ||
        type == typeof(PlatformAuthenticator) ||
        type == typeof(PlatformRecoveryCode) ||
        type == typeof(PlatformFactorChallenge) ||
        BrowserSessionTypes.Contains(type) ||
        type == typeof(PlatformFactorOperation) ||
        type == typeof(PlatformDurableIdempotencyBinding) ||
        type == typeof(PlatformStoredFile) ||
        type == typeof(Domain.Users.NotificationRead) ||
        type == typeof(UserTenantAccess) ||
        type == typeof(LoginInvitation) ||
        type == typeof(MemberAccessRole) ||
        IsPlatformGlobal(type) ||
        type == typeof(OutboxMessage) ||
        type == typeof(LegalDocument) ||
        type == typeof(LegalDocumentContent) ||
        type == typeof(LegalAcceptance) ||
        type == typeof(IdentityUserClaim<Guid>) ||
        type == typeof(IdentityUserLogin<Guid>) ||
        type == typeof(IdentityUserToken<Guid>) ||
        type == typeof(OpenIddictEntityFrameworkCoreApplication<Guid>) ||
        type == typeof(OpenIddictEntityFrameworkCoreAuthorization<Guid>) ||
        type == typeof(OpenIddictEntityFrameworkCoreScope<Guid>) ||
        type == typeof(OpenIddictEntityFrameworkCoreToken<Guid>) ||
        type.Namespace == typeof(Currency).Namespace ||
        type.FullName == "ArquitecturaBaseMultitenant.Infrastructure.Idempotency.IdempotencyKey" ||
        type.FullName == "ArquitecturaBaseMultitenant.Infrastructure.Caching.CacheTagVersion" ||
        type.FullName == "ArquitecturaBaseMultitenant.Infrastructure.Persistence.RateLimitCounter" ||
        type == typeof(MessageQuotaBucket);

    private static bool IsPlatformGlobal(Type type) =>
        type == typeof(Tenant) ||
        type == typeof(TenantCounters) ||
        type == typeof(PendingTenantOwner) ||
        type == typeof(ReservedTenantSlug) ||
        type == typeof(TenantDomain) ||
        type == typeof(PlatformSettings) ||
        type == typeof(PlatformOpenRouterCredential) ||
        type == typeof(PlatformClassificationOffer) ||
        type == typeof(PlatformClassificationOperation) ||
        type == typeof(PlatformClassificationPeriod) ||
        type == typeof(PlatformJiraConnection) ||
        type == typeof(ModuleRequest) ||
        type == typeof(ModuleOffer) ||
        type == typeof(ModuleTrial) ||
        type == typeof(ModulePrice) ||
        type == typeof(TenantLimitOverride) ||
        type == typeof(TenantFeature) ||
        type == typeof(PlatformPermissionAssignment) ||
        type == typeof(AccountRecoveryRequest) ||
        type == typeof(AccountRecoveryNotice) ||
        type == typeof(DataExport) ||
        type == typeof(ScheduledJobRun) ||
        type == typeof(SecurityEvent);
}
