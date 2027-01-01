using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Files;

/// <summary>Registra el acceso privado y la limpieza de archivos de todos los módulos.</summary>
internal static class StoredFileRegistration
{
    internal static IServiceCollection AddStoredFiles(this IServiceCollection services)
    {
        services.AddScoped<StoredFileWriter>();
        services.AddScoped<IFileRangeReader, StoredFileRangeGuard>();
        services.AddScoped<IStoredFileCleanupService, StoredFileCleanupService>();
        services.AddScoped<IQueuedMessageConsumer<DeleteStoredFiles>>(provider => provider.GetRequiredService<IStoredFileCleanupService>());
        services.AddSingleton<IQueuedMessageContributor, StoredFileQueuedMessageContributor>();
        return services;
    }
}
