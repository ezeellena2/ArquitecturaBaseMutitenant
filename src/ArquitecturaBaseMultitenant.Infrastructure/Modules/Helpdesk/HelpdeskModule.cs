using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Incorpora al contexto las tablas de Soporte mientras el módulo está instalado.</summary>
public static class HelpdeskModule
{
    public static IServiceCollection AddHelpdeskModule(this IServiceCollection services, bool includeReports,
        bool incidentWrites = false, Assembly? failureHost = null, bool classification = false)
    {
        if (includeReports)
            services.AddReportDataset<HelpdeskRequestDatasetSource>();
        services.AddSingleton<IPersistenceModelContributor, HelpdeskModelContributor>();
        services.AddScoped<IHelpdeskSettingsReader, HelpdeskSettingsReader>();
        services.AddScoped<IHelpdeskChatRepository, HelpdeskChatRepository>();
        services.AddScoped<IHelpdeskChatScope, HelpdeskChatScope>();
        services.AddScoped<HelpdeskVideoRepository>();
        services.AddScoped<IHelpdeskVideoRepository>(provider => provider.GetRequiredService<HelpdeskVideoRepository>());
        services.AddScoped<IHelpdeskVideoManifestRepository>(provider => provider.GetRequiredService<HelpdeskVideoRepository>());
        services.AddScoped<IHelpdeskVideoAttachmentRepository>(provider => provider.GetRequiredService<HelpdeskVideoRepository>());
        services.AddScoped<IHelpdeskVideoCleanupRepository>(provider => provider.GetRequiredService<HelpdeskVideoRepository>());
        services.AddScoped<IHelpdeskSettingsRepository, HelpdeskSettingsRepository>();
        services.AddScoped<IHelpdeskClassificationSettingsRepository, HelpdeskClassificationSettingsRepository>();
        services.AddScoped<IHelpdeskFailureReader, HelpdeskFailureReader>();
        services.AddScoped<IHelpdeskFailureRepository, HelpdeskFailureRepository>();
        services.AddScoped<IHelpdeskIncidentProjectionRepository, HelpdeskIncidentProjectionRepository>();
        services.AddScoped<IHelpdeskIncidentDispatchRepository, HelpdeskIncidentDispatchRepository>();
        if (failureHost is not null)
        {
            services.AddHttpContextAccessor();
            services.AddSingleton<HelpdeskFailureOriginReader>();
            services.AddSingleton(provider => HelpdeskFailureOriginReader.Sources(failureHost, provider.GetRequiredService<HelpdeskFailureOriginReader>()));
        }
        services.AddSingleton<HelpdeskFailureQueue>();
        services.AddSingleton<HelpdeskFailurePump>();
        services.AddHostedService<HelpdeskFailureWorker>();
        services.AddHostedService<HelpdeskVideoToolsBootstrap>();
        services.AddScoped<IHelpdeskMessageReader, HelpdeskMessageReader>();
        services.AddScoped<IHelpdeskReplyReader, HelpdeskReplyReader>();
        services.AddScoped<IHelpdeskMessageRepository, HelpdeskMessageRepository>();
        services.AddScoped<IHelpdeskRequestReader, HelpdeskRequestReader>();
        services.AddScoped<IHelpdeskSimilarReader, HelpdeskSimilarReader>();
        services.AddScoped<IHelpdeskRequestRepository, HelpdeskRequestRepository>();
        services.AddScoped<IPlatformHelpdeskReader, PlatformHelpdeskReader>();
        services.AddScoped<IWorkBacklogReader, HelpdeskDeliveryBacklogReader>();
        services.AddScoped<IHelpdeskInboxRepository, HelpdeskInboxRepository>();
        services.AddScoped<IHelpdeskAccountDeletionCleanupRepository, HelpdeskAccountDeletionCleanupRepository>();
        services.AddScoped<IHelpdeskRetentionRepository, HelpdeskRetentionRepository>();
        services.AddScoped<IHelpdeskRetention, HelpdeskRetentionRunner>();
        services.AddHelpdeskJira();
        if (incidentWrites) services.AddHelpdeskIncidents();
        if (classification) services.AddHelpdeskClassificationInfrastructure();
        services.AddHelpdeskNoticePersistence();
        services.AddHelpdeskSyncInfrastructure();
        return services;
    }
}
