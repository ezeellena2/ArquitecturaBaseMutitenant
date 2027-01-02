using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Quotas;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Auditing;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Application.Services.Companies;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Application.Services.Home;
using ArquitecturaBaseMultitenant.Application.Services.Idempotency;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Application.Services.Invitations;
using ArquitecturaBaseMultitenant.Application.Services.Legal;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Application.Services.Notifications;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Profile;
using ArquitecturaBaseMultitenant.Application.Services.PublicSite;
using ArquitecturaBaseMultitenant.Application.Services.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application;

/// <summary>
/// Registra los casos de uso, sus colaboradores, las opciones y la validación de Application para que la Api los
/// consuma mediante interfaces. Cada área tiene su <c>*Registration.cs</c>, explícito y sin reflexión.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // «Para resolver» (ADR 0040) junta los pendientes en el orden en que se registran sus fuentes: Usuarios,
        // Configuración y Página pública. Un módulo suma la suya en su propio registro.
        services
            .AddReferenceData()
            .AddRoles()
            .AddHome()
            .AddNotifications()
            .AddOrganizationUsers()
            .AddOrganizationSettings()
            .AddBranding()
            .AddPublicSite()
            .AddCompanies()
            .AddAuditing()
            .AddPlatform()
            .AddStoredFiles()
            .AddMessaging()
            .AddAuth()
            .AddProfile()
            .AddLegal()
            .AddInvitations()
            .AddIdentity()
            .AddDurableIdempotency();
        services.AddScoped<DisplayFormatter>();
        services.AddScoped<IWindowQuotaCounter, WindowQuotaCounter>();
        services.AddSingleton<WindowQuotaWindowResolver>();
        // Los topes de los módulos (ADR 0069 §4): cada módulo suma su IModuleLimitContributor en su propio registro.
        services.AddScoped<Interfaces.Persistence.IOrganizationModuleLimitReader, OrganizationModuleLimitResolver>();
        services.AddScoped(provider => new ModuleLimitResolver(provider.GetServices<Interfaces.Integrations.Features.IModuleLimitContributor>(),
            provider.GetRequiredService<Interfaces.Persistence.IOrganizationModuleLimitReader>(), provider.GetRequiredService<TimeProvider>()));
        services.AddScoped<ModuleCalendarPolicy>();
        services.AddScoped<ModulePriceResolver>();
        services.AddScoped<ModuleOfferBuilder>();
        services.AddScoped<TenantFeatureWriter>();
        services.AddScoped<OrganizationModuleResolver>();
        services.AddSingleton<Resources.ModuleTexts>();
        services.AddScoped<Interfaces.Services.IStoredFileService, Services.Files.StoredFileService>();
        // ADR 0074, pilar 2: la consulta de un reporte se valida contra los datasets registrados, igual en todos los canales.
        services.AddScoped<Services.Capabilities.ReportQueryPolicy>();
        services.AddScoped<Services.Capabilities.ReportTimeZoneResolver>();
        // ADR 0074: el único invocador de las capacidades es del núcleo; cada canal reemplaza el ICapabilityCaller que no deja nada.
        services.AddScoped<Services.Capabilities.CapabilityInvoker>();
        services.TryAddScoped<Interfaces.Integrations.Capabilities.ICapabilityCaller, Services.Capabilities.NoCapabilityCaller>();
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);
        services.AddScoped<IRequestValidator, RequestValidator>();
        services.AddSecurityOptions();
        services.AddBackgroundOptions();

        return services;
    }

    /// <summary>Las opciones de seguridad de E9, validadas al arrancar con los mismos valores de antes.</summary>
    private static void AddSecurityOptions(this IServiceCollection services)
    {
        services.AddOptions<SessionLifetimeOptions>().BindConfiguration(SessionLifetimeOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<IdempotencyOptions>().BindConfiguration(IdempotencyOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
    }

    /// <summary>El presupuesto de conexiones, el tope de las consultas de un pedido y los intervalos de colas y trabajos programados (ADR 0076 §6).</summary>
    private static void AddBackgroundOptions(this IServiceCollection services)
    {
        services.AddOptions<DatabasePoolOptions>().BindConfiguration(DatabasePoolOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<DatabaseTimeoutOptions>().BindConfiguration(DatabaseTimeoutOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<QueueOptions>().BindConfiguration(QueueOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<ScheduledJobOptions>().BindConfiguration(ScheduledJobOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
    }
}
