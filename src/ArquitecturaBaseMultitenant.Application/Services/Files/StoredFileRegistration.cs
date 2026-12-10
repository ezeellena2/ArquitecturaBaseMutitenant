using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Files;

internal static class StoredFileRegistration
{
    internal static IServiceCollection AddStoredFiles(this IServiceCollection services)
    {
        services.AddScoped<StoredFileWriter>();
        services.AddScoped<IStoredFileCleanupService, StoredFileCleanupService>();
        services.AddScoped<IQueuedMessageConsumer<DeleteStoredFiles>>(provider => provider.GetRequiredService<IStoredFileCleanupService>());
        services.AddSingleton<IQueuedMessageContributor, StoredFileQueuedMessageContributor>();
        return services;
    }
}
