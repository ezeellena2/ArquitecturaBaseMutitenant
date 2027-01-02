using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;

/// <summary>La instalación de Soporte habilita sus rutas. La conexión de Plataforma puede completarse después.</summary>
public static partial class HelpdeskModule
{
    public static bool IsConfigured(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration["Helpdesk:Jira:BaseUrl"])
        || !string.IsNullOrWhiteSpace(configuration["Helpdesk:CustomerLabel"]);

    public static IServiceCollection AddHelpdeskModule(this IServiceCollection services, IConfiguration configuration, bool exportContract = false)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddSingleton<IErrorTextSource, HelpdeskErrorTextSource>();
        services.AddSingleton<IAuditTextSource, HelpdeskAuditTextSource>();
        services.AddScoped<HelpdeskClassificationSettingsWriter>();
        services.AddScoped<IHelpdeskSettingsService, HelpdeskSettingsService>();
        services.AddRequestServices();
        services.AddScoped<HelpdeskFailureReadGuard>();
        services.AddScoped<IHelpdeskIncidentQueryService, HelpdeskIncidentQueryService>();
        services.AddScoped<HelpdeskFailureWriter>();
        services.AddScoped<IHelpdeskFailureService, HelpdeskFailureService>();
        services.AddScoped<IHelpdeskIncidentProjectionService, HelpdeskIncidentProjectionService>();
        services.AddScoped<IHelpdeskIncidentDispatchService, HelpdeskIncidentDispatchService>();
        services.AddHelpdeskNotices();
        var configured = IsConfigured(configuration);
        // El contrato publicado incluye la capacidad instalable. El servidor sin Soporte no la registra.
        if (configured || exportContract)
        {
            services.AddScoped<HelpdeskReplyBuilder>();
            services.AddScoped<IReadCapabilitySource, HelpdeskReadSource>();
            services.AddScoped<IReadCapabilitySource, PlatformHelpdeskReadSource>();
            services.AddScoped<IReadCapabilitySource, PlatformHelpdeskSettingsReadSource>();
            services.AddScoped<HelpdeskMemberResolver>();
            services.AddScoped<HelpdeskThreadResolver>();
            services.AddScoped<IAssistantActionSource, HelpdeskActionSource>();
            services.AddScoped<IAssistantActionSource, HelpdeskThreadActionSource>();
            services.AddScoped<IAssistantActionSource, PlatformHelpdeskSettingsActionSource>();
            services.AddSingleton<IAssistantScreenSource, HelpdeskScreenSource>();
        }
        if (!configured)
            return services.AddSingleton(new HelpdeskAvailability(false, false));

        services.AddSingleton<IValidateOptions<HelpdeskOptions>, HelpdeskOptionsValidator>();
        services.AddOptions<HelpdeskOptions>().Bind(configuration.GetSection(HelpdeskOptions.SectionName)).ValidateOnStart();
        services.AddHelpdeskClassification();
        services.AddSingleton<IJiraStartupKeyGuard, HelpdeskJiraStartupKeyGuard>();
        services.AddSingleton<IJiraProjectSource, HelpdeskJiraProjectSource>();
        services.AddSingleton(provider =>
        {
            var jira = provider.GetRequiredService<IOptions<HelpdeskOptions>>().Value.Jira;
            return new HelpdeskAvailability(true, !string.IsNullOrWhiteSpace(jira.WebhookSecret));
        });
        services.AddScoped<IModuleCapabilityContributor, HelpdeskCapabilityContributor>();
        services.AddScoped<IDurableIdempotencyContributor, HelpdeskIntegrationIdempotencyContributor>();
        return services.AddSingleton<IFeatureDefinitionContributor, HelpdeskFeatureDefinitionContributor>();
    }
}

/// <summary>Informa a la API qué rutas están disponibles sin entregarle credenciales.</summary>
public sealed record HelpdeskAvailability(bool IsEnabled, bool IsWebhookEnabled);
