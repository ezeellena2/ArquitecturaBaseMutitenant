using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.RequestContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>Compone el DbContext, el límite de guardado y los adaptadores de lectura y escritura. Separa el proveedor técnico del seed con mt_owner de la conexión operativa con mt_app.</summary>
internal static class PersistenceRegistration
{
    /// <summary>
    /// Scope técnico del bootstrap: siembra con mt_owner, nunca con mt_app. Sus cambios a las referencias avanzan las
    /// generaciones de la caché en el mismo commit (ADR 0052), salvo sobre un esquema anterior a la caché compartida, que
    /// sólo arman las pruebas de upgrade.
    /// </summary>
    internal static ServiceProvider CreateReferenceSeedProvider(string adminConnectionString, bool cacheGenerations = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adminConnectionString);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCacheGenerations();
        services.AddScoped<TenantContext>(_ => new TenantContext());
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<TenantContext>());
        foreach (var contributor in PersistenceModelContributors.Discover())
            services.AddSingleton<IPersistenceModelContributor>(contributor);
        services.AddDbContext<ApplicationDbContext>((provider, options) =>
        {
            options.UseNpgsql(adminConnectionString).UseOpenIddict<Guid>();
            if (cacheGenerations)
                options.AddInterceptors(provider.GetRequiredService<CacheTagCollector>(),
                    provider.GetRequiredService<CacheGenerationInterceptor>());
        });
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IRecentPlatformProofContext, RecentPlatformProofContext>();
        services.AddScoped(_ => new Lazy<IMessageQueue?>(() => null));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ReferenceDataSeeder>();
        services.AddSingleton<JsonReferenceDataCatalog>();
        services.AddReferenceCatalogs();
        return services.BuildServiceProvider();
    }

    /// <summary>Los interceptores del contexto, en el orden en que corren.</summary>
    private static IInterceptor[] Interceptors(IServiceProvider provider) =>
    [
        provider.GetRequiredService<TenantConnectionInterceptor>(),
        // Una conexión rota vacía los pools: las quietas no le fallan al pedido siguiente (KAN-729).
        provider.GetRequiredService<BrokenConnectionPoolInterceptor>(),
        provider.GetRequiredService<TenantStampInterceptor>(),
        provider.GetRequiredService<SoftDeleteInterceptor>(),
        provider.GetRequiredService<AuditableEntityInterceptor>(),
        provider.GetRequiredService<AuditTrailInterceptor>(),
        // Últimos: ven las filas ya selladas y avanzan sus generaciones en la transacción (ADR 0052).
        provider.GetRequiredService<CacheTagCollector>(),
        provider.GetRequiredService<CacheGenerationInterceptor>(),
        // Quién pudo empezar a recibir avisos: lo toma la unidad de trabajo antes de confirmar.
        provider.GetRequiredService<NoticeRecipientCollector>(),
        // Lo que un helper dejó para después del commit (AGENTS.md, regla 2).
        provider.GetRequiredService<AfterCommitInterceptor>(),
    ];

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ExecutionActorContext>(provider => new ExecutionActorContext(
            () => provider.GetRequiredService<IHttpContextAccessor>().HttpContext is not null,
            () => provider.GetRequiredService<TenantContext>().HasBoundTenant,
            () => provider.GetRequiredService<ApplicationDbContext>().Database.CurrentTransaction is not null,
            () => HasOpenConnection(provider)));
        services.AddScoped<IExecutionActorContext>(provider => provider.GetRequiredService<ExecutionActorContext>());
        services.AddScoped<IExecutionActorScope>(provider => provider.GetRequiredService<ExecutionActorContext>());
        services.AddScoped<IExecutionActorFactory, ExecutionActorFactory>();
        services.AddTenantContext();
        services.TryAddScoped<ICurrentUser, SystemCurrentUser>();
        services.TryAddScoped<IRequestInfo, SystemCurrentUser>();
        services.AddScoped<TenantConnectionInterceptor>();
        services.AddSingleton<BrokenConnectionPoolInterceptor>();
        services.AddScoped<TenantStampInterceptor>();
        services.AddScoped<SoftDeleteInterceptor>();
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<AuditTrailInterceptor>();
        services.AddScoped<AfterCommitInterceptor>();
        services.AddScoped<IAfterCommit>(provider => provider.GetRequiredService<AfterCommitInterceptor>());
        // Los dos interceptores de la caché compartida van en el DbContext (ADR 0052).
        services.AddCacheGenerations();
        services.AddScoped<LoginInvitationScope>();
        services.AddScoped<IAuditLog, AuditLog>();

        // DatabasePoolOptions se inscribe una sola vez, con su validación al arrancar, en el DependencyInjection de Application.
        services.TryAddSingleton(provider => DatabaseConnections.FromConfiguration(
            provider.GetService<IConfiguration>() ?? configuration,
            provider.GetRequiredService<IOptions<DatabasePoolOptions>>().Value));

        services.AddDbContext<ApplicationDbContext>((provider, options) =>
        {
            var connections = provider.GetRequiredService<DatabaseConnections>();
            options.UseNpgsql(CacheReadScope.IsActive ? connections.Cache : connections.App)
                .UseOpenIddict<Guid>()
                .AddInterceptors(Interceptors(provider));
        });
        services.AddScoped<RecentPlatformProofContext>();
        services.AddScoped<IRecentPlatformProofContext>(provider => provider.GetRequiredService<RecentPlatformProofContext>());
        services.AddUnitOfWork();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IPlatformTenantRepository, PlatformTenantRepository>();
        services.AddScoped<IPlatformReader, PlatformReader>();
        services.AddScoped<IPlatformAccountReader, PlatformAccountReader>();
        services.AddScoped<IPendingTenantOwnerRepository, PendingTenantOwnerRepository>();
        services.AddScoped<IAccountRecoveryRepository, AccountRecoveryRepository>();
        services.AddScoped<IDataExportNoticeReader, DataExportNoticeReader>();
        services.AddScoped<IAccountRecoveryReader, AccountRecoveryReader>();
        services.AddScoped<ISecurityEventReader, SecurityEventReader>();
        services.AddScoped<ITenantReader, TenantReader>();
        services.AddScoped<ITenantSlugAvailabilityReader, TenantSlugAvailabilityReader>();
        services.AddScoped<IMemberRepository, MemberRepository>();
        services.AddScoped<ICompanyRepository, CompanyRepository>();
        services.AddScoped<ICompanyReader, CompanyReader>();
        services.AddScoped<ICompanyMembershipRepository, CompanyMembershipRepository>();
        services.AddScoped<ICompanyMembershipReader, CompanyMembershipReader>();
        services.AddScoped<IOrganizationUserReader, OrganizationUserReader>();
        services.AddScoped<ICompanyAdminReader, CompanyAdminReader>();
        services.AddScoped<ICompanyAdminLock, CompanyAdminLock>();
        services.AddScoped<IMemberReader, MemberReader>();
        services.AddScoped<IMemberDirectoryReader, MemberDirectoryReader>();
        services.AddScoped<IMemberNoticeReader, MemberDirectoryReader>();
        services.AddScoped<IInvitationRepository, InvitationRepository>();
        services.AddScoped<IInvitationRetentionRepository, InvitationRetentionRepository>();
        services.AddScoped<IInvitationReader, InvitationReader>();
        services.AddScoped<ILoginInvitationReader, LoginInvitationReader>();
        services.AddScoped<ILoginInvitationRepository, LoginInvitationRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IRoleAssignmentRepository, RoleAssignmentRepository>();
        services.AddScoped<IRoleReader, RoleReader>();
        services.AddScoped<ITenantAdminLock, TenantAdminLock>();
        services.AddAccessAndSessionStores();
        services.AddScoped<IPersonalSpaceLock, PersonalSpaceLock>();
        services.AddScoped<ITenantSettingsRepository, TenantSettingsRepository>();
        services.AddScoped<ITenantSettingsReader, TenantSettingsReader>();
        services.AddScoped<ITenantProvisioningReader, TenantProvisioningReader>();
        services.AddScoped<ITenantDomainRepository, TenantDomainRepository>();
        services.AddScoped<ITenantDomainReader, TenantDomainReader>();
        services.AddScoped<IPublicPageRepository, PublicPageRepository>();
        services.AddScoped<IPublicPageReader, PublicPageReader>();
        services.AddScoped<IPublicSiteReader, PublicSiteReader>();
        services.AddScoped<IDirectoryReader, DirectoryReader>();
        services.AddScoped<IOrganizationAuditReader, OrganizationAuditReader>();
        services.AddScoped<TenantSettingsLoader>();
        services.AddPlatformPersistence();
        services.AddScoped<IRateLimitCounterRepository, RateLimitCounterRepository>();
        services.AddScoped<IWindowQuotaCounterRepository, WindowQuotaCounterRepository>();
        services.AddFeaturePersistence();
        services.AddScoped<ISecurityEventRepository, SecurityEventRepository>();
        services.AddScoped<ILegalRepository, LegalRepository>();
        services.AddScoped<ILegalReader, LegalReader>();
        services.AddScoped<IAccountDeletionTenantReader, AccountDeletionTenantReader>();
        services.AddAccountLifecycleRepositories();
        services.AddScoped<IConsumerDataRetentionReader, ConsumerDataRetentionReader>();
        services.AddScoped<IConsumerDataRetentionRepository, ConsumerDataRetentionRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IExternalLoginLock, ExternalLoginLock>();
        services.AddScoped<ILoginMethodRepository, LoginMethodRepository>();
        services.AddScoped<ILoginMethodReader, LoginMethodReader>();
        services.AddScoped<ILoginMethodMembershipReader, LoginMethodMembershipReader>();
        services.AddScoped<ILoginCodeRepository, LoginCodeRepository>();
        AddNotificationPersistence(services);
        services.AddScoped<IAccountDeletionCancelTicketRepository, AccountDeletionCancelTicketRepository>();
        services.AddScoped<ILoginAuditRepository, LoginAuditRepository>();
        services.AddScoped<IIdentityRetentionRepository, IdentityRetentionRepository>();
        services.AddScoped<IMessageQuotaRepository, MessageQuotaRepository>();
        services.AddScoped<IDurableIdempotencyReader, DurableIdempotencyReader>();
        services.AddScoped<IDurableIdempotencyRepository, DurableIdempotencyRepository>();
        services.AddScoped<IStoredFileRepository, StoredFileRepository>();
        services.AddScoped<IStoredFileCleanupReader, StoredFileCleanupReader>();
        services.AddScoped<IStoredFileReader, StoredFileReader>();
        services.AddSingleton<JsonReferenceDataCatalog>();
        services.AddScoped<ReferenceDataSeeder>();
        services.AddScoped<DatabaseSeeder>();
        services.AddScoped<OpenIddictSeeder>();
        services.AddScoped<PlatformSeeder>();
        services.AddScoped<LegalDocumentSeeder>();
        services.AddReferenceCatalogs();

        // El pool propio del chequeo de la base (PostgresHealthCheck), de una conexión: /health comparte una sola
        // actualización por copia, así que el sondeo nunca pide dos a la vez, y cada copia suma como mucho una conexión
        // a las del pool de EF. El pool va prendido y sin mínimo aunque la cadena de la app traiga Pooling=false o un
        // MinPoolSize: sin pool, Npgsql no aplica MaxPoolSize, y con un mínimo mayor que 1 rechaza el pool y /health falla.
        if (DatabaseConnections.IsConfigured(configuration))
        {
            services.TryAddSingleton(provider =>
                NpgsqlDataSource.Create(provider.GetRequiredService<DatabaseConnections>().Health));
        }

        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>(PostgresHealthCheck.Name, failureStatus: HealthStatus.Unhealthy);

        return services;
    }

    private static void AddNotificationPersistence(IServiceCollection services)
    {
        services.AddScoped<INotificationReadRepository, NotificationReadRepository>();
        services.AddScoped<IReadSavepoint, ReadSavepoint>();
        services.AddScoped<INotificationReadReader, NotificationReadReader>();
    }

    // El tenant y el actor se fijan antes de que EF abra la conexión: TenantConnectionInterceptor escribe app.tenant_id
    // solo al abrirla (multitenancy.md).
    private static bool HasOpenConnection(IServiceProvider provider) =>
        provider.GetRequiredService<ApplicationDbContext>().Database.GetDbConnection().State != System.Data.ConnectionState.Closed;

    private static void AddFeaturePersistence(this IServiceCollection services)
    {
        services.AddScoped<IOrganizationBrandRepository, OrganizationBrandRepository>();
        services.AddScoped<IOrganizationBrandReader, OrganizationBrandReader>();
        services.AddScoped<OrganizationBrandLoader>();
        services.AddScoped<ITenantFeatureRepository, TenantFeatureRepository>();
        services.AddScoped<ITenantFeatureReader, TenantFeatureReader>();
        services.AddScoped<IOrganizationModuleStateReader, OrganizationModuleStateReader>();
        services.AddScoped<IOrganizationModuleRequestRepository, OrganizationModuleRequestRepository>();
        services.AddScoped<IModuleOfferRepository, ModuleOfferRepository>();
        services.AddScoped<IModuleOfferReader, ModuleOfferReader>();
        services.AddScoped<IModulePriceReader, ModulePriceReader>();
        services.AddScoped<IModulePriceRepository, ModulePriceRepository>();
        services.AddScoped<IModuleTrialRepository, ModuleTrialRepository>();
        services.AddScoped<ITenantLimitOverrideRepository, TenantLimitOverrideRepository>();
        services.AddScoped<IModuleLimitDataReader, ModuleLimitDataReader>();
        services.AddScoped<IModuleCoverageReader, ModuleCoverageReader>();
        services.AddScoped<IPlatformModuleRequestReader, PlatformModuleRequestReader>();
        services.AddScoped<IPlatformModuleRequestRepository, PlatformModuleRequestRepository>();
    }

    private static void AddAccountLifecycleRepositories(this IServiceCollection services)
    {
        services.AddScoped<IDataExportRepository, DataExportRepository>();
        services.AddScoped<IAccountDeletionRepository, AccountDeletionRepository>();
        services.AddScoped<IAccountDeletionCleanupRepository, AccountDeletionCleanupRepository>();
    }

    private static void AddPlatformPersistence(this IServiceCollection services)
    {
        services.AddScoped<IPlatformSettingsRepository, PlatformSettingsRepository>();
        services.AddScoped<IJiraConnectionRepository, JiraConnectionRepository>();
        services.AddScoped<IOpenRouterConnectionRepository, OpenRouterConnectionRepository>();
        services.AddScoped<IPlatformPermissionAssignmentRepository, PlatformPermissionAssignmentRepository>();
        services.AddScoped<IPlatformFactorRepository, PlatformFactorRepository>();
        services.AddScoped<IPlatformFactorReader, PlatformFactorReader>();
        services.AddScoped<IPlatformPermissionAssignmentReader, PlatformPermissionAssignmentReader>();
        services.AddScoped<IPlatformSettingsReader, PlatformSettingsReader>();
        services.AddScoped<IScheduledJobRunRepository, ScheduledJobRunRepository>();
        services.AddScoped<IScheduledJobCalendarReader, ScheduledJobCalendarReader>();
        services.AddScoped<IScheduledJobRunReader, ScheduledJobRunReader>();
        services.AddScoped<IStuckWorkReader, StuckWorkReader>();
        services.AddScoped<IWorkBacklogReader, DeliveryBacklogReader>();
        services.AddScoped<IWorkBacklogReader, StoredFileBacklogReader>();
    }

    // La organización activa del alcance, quién puede fijarla y si se puede trabajar ahora con sus datos.
    private static void AddTenantContext(this IServiceCollection services)
    {
        services.AddScoped<TenantContext>(provider => new TenantContext(
            () => provider.GetRequiredService<ApplicationDbContext>().Database.CurrentTransaction is not null,
            () => provider.GetRequiredService<IExecutionActorContext>().Actor,
            () => HasOpenConnection(provider)));
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantScope>(provider => provider.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantAccessInitializer>(provider => provider.GetRequiredService<TenantContext>());
        services.AddSingleton<ITenantAvailability, SingleDatabaseTenantAvailability>();
    }

    // Con lo que deja antes de confirmar: la señal de la salida y la de los avisos que esperaban a quién mandárselos.
    private static void AddUnitOfWork(this IServiceCollection services)
    {
        services.AddScoped<NoticeRecipientCollector>();
        services.AddScoped(provider => new Lazy<IMessageQueue?>(provider.GetService<IMessageQueue>));
        services.AddScoped(provider => new Lazy<IEnumerable<INoticeRecipientObserver>>(provider.GetServices<INoticeRecipientObserver>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
    }

    private static void AddAccessAndSessionStores(this IServiceCollection services)
    {
        services.AddScoped<IClosedBrowserSessionRepository, ClosedBrowserSessionRepository>();
        services.AddScoped<UserTenantAccessReader>();
        services.AddScoped<IActiveSessionReader>(provider => provider.GetRequiredService<UserTenantAccessReader>());
        services.AddScoped<IUserTenantAccessReader>(provider => provider.GetRequiredService<UserTenantAccessReader>());
        services.AddScoped<ITenantAdminReader>(provider => provider.GetRequiredService<UserTenantAccessReader>());
    }

    private static IServiceCollection AddReferenceCatalogs(this IServiceCollection services)
    {
        services.AddScoped<ReferenceDataReader>();
        services.AddScoped<ICurrencyCatalog>(provider => provider.GetRequiredService<ReferenceDataReader>());
        services.AddScoped<ICountryCatalog>(provider => provider.GetRequiredService<ReferenceDataReader>());
        services.AddScoped<ITimeZoneCatalog>(provider => provider.GetRequiredService<ReferenceDataReader>());
        services.AddScoped<ICultureCatalog>(provider => provider.GetRequiredService<ReferenceDataReader>());
        services.AddScoped<ITaxIdTypeCatalog>(provider => provider.GetRequiredService<ReferenceDataReader>());

        return services;
    }
}
