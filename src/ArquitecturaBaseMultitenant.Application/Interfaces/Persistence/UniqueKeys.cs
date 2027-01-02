namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Nombres de los índices únicos que la base hace cumplir y que un caso de uso traduce. Infrastructure los usa en
/// <c>HasDatabaseName</c> y el servicio los compara con <c>UniqueConstraintViolationException.ConstraintName</c>
/// para dar su error propio. El control previo del servicio no alcanza ante dos pedidos simultáneos: el índice es la
/// barrera y su choque nunca llega como 500.
/// </summary>
public static class UniqueKeys
{
    /// <summary>Un destino verificado pertenece a una sola cuenta por tipo de método.</summary>
    public const string VerifiedLoginMethod = "IX_LoginMethods_Type_Value";

    /// <summary>
    /// El nombre de un rol es único dentro de su empresa; los roles sin empresa (los de toda la organización y los
    /// que valen en cada empresa) comparten un solo espacio de nombres (<c>NULLS NOT DISTINCT</c>).
    /// </summary>
    public const string RoleName = "IX_Roles_TenantId_CompanyId_NormalizedName";

    // El prefijo localiza un secreto en toda la instalación, antes de que exista un alcance de organización.
    public const string IntegrationCredentialPrefix = "IX_IntegrationCredentialSecrets_Prefix";

    /// <summary>La dirección pública (slug) de una organización es única en todo el sistema.</summary>
    public const string TenantSlug = "IX_Tenants_Slug";

    /// <summary>Un dominio de correo pertenece a una sola organización mientras no esté quitado.</summary>
    public const string PendingModuleRequest = "UX_ModuleRequests_Pending";
    public const string TenantDomain = "IX_TenantDomains_Domain";

    /// <summary>Un módulo tiene una sola fila por organización y origen (ADR 0069).</summary>
    public const string ModuleOffer = "IX_ModuleOffers_FeatureKey";
    /// <summary>Una sola prueba gratis por organización y módulo, para siempre.</summary>
    public const string ModuleTrial = "IX_ModuleTrials_TenantId_FeatureKey";
    public const string TenantFeature = "IX_TenantFeatures_TenantId_FeatureKey_Source";

    /// <summary>La identificación fiscal de una empresa es única dentro de su organización.</summary>
    public const string CompanyTaxId = "IX_Companies_TenantId_TaxCountry_TaxType_TaxNumber";

    /// <summary>Una sola marca activa y un solo registro de cada revisión por organización.</summary>
    public const string OrganizationBrand = "IX_OrganizationBrands_TenantId";
    public const string OrganizationBrandRevision = "IX_OrganizationBrandRevisions_TenantId_Number";

    /// <summary>Una organización tiene una sola página pública.</summary>
    public const string PublicPage = "IX_PublicPages_BusinessTenantId";

    /// <summary>Una cuenta abre cada aviso de la campana una sola vez: dos «leído» a la vez guardan uno.</summary>
    public const string NotificationRead = "IX_NotificationReads_UserId_NotificationId";

    /// <summary>Un vínculo durable de idempotencia es único por alcance, cuenta dueña y clave HTTP (ADR 0077 §3).</summary>
    public const string DurableIdempotencyBinding = "IX_DurableIdempotencyBindings_TenantId_OwnerUserId_Key";

    /// <summary>Un vínculo durable de Plataforma es único por operador dueño y clave HTTP (ADR 0077 §3).</summary>
    public const string PlatformDurableIdempotencyBinding = "IX_PlatformDurableIdempotencyBindings_OwnerUserId_Key";
}
