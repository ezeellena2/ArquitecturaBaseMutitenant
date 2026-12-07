using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Registra el almacenamiento PostgreSQL de Hangfire sobre <see cref="DatabaseConnections.Jobs"/> (aislado en DI, sin
/// inicializar estado estático) y su servidor de 2 workers fuera de <c>Testing</c> y del exportador OpenAPI (ADR 0076 §5 y §6).
/// </summary>
internal static class SchedulingRegistration
{
    private static readonly Lock SerializerGate = new();
    private static bool _serializerConfigured;

    internal static IServiceCollection AddScheduling(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name is "GetDocument.Insider"
            || !DatabaseConnections.IsConfigured(configuration))
        {
            services.AddScheduledJobInfrastructure();
            return services;
        }

        EnsureSerializerConfigured();

        services.AddOptions<ScheduledJobOptions>()
            .Bind(configuration.GetSection(ScheduledJobOptions.SectionName))
            .ValidateDataAnnotations();

        services.AddHangfire(static _ => { });
        services.Replace(ServiceDescriptor.Singleton<JobStorage>(provider =>
        {
            var connections = provider.GetRequiredService<DatabaseConnections>();
            var options = provider.GetRequiredService<IOptions<ScheduledJobOptions>>().Value;
            return CreateStorage(connections.Jobs, options);
        }));

        services.AddScheduledJobInfrastructure();
        services.TryAddSingleton<ScheduledJobCatalogSync>();

        if (!environment.IsEnvironment("Testing"))
        {
            services.AddHostedService(provider => provider.GetRequiredService<ScheduledJobCatalogSync>());
            services.AddHangfireServer((provider, serverOptions) =>
                ConfigureServer(provider.GetRequiredService<IOptions<ScheduledJobOptions>>().Value, serverOptions));
        }

        return services;
    }

    internal static PostgreSqlStorage CreateStorage(string connectionString, ScheduledJobOptions options)
    {
        var storageOptions = new PostgreSqlStorageOptions
        {
            SchemaName = HangfireSchemaInstaller.SchemaName,
            PrepareSchemaIfNecessary = false,
            QueuePollInterval = TimeSpan.FromSeconds(options.QueuePollSeconds),
            EnableLongPolling = false,
        };
        return new PostgreSqlStorage(new NpgsqlConnectionFactory(connectionString, storageOptions), storageOptions);
    }

    internal static void ConfigureServer(ScheduledJobOptions options, BackgroundJobServerOptions serverOptions)
    {
        serverOptions.WorkerCount = options.WorkerCount;
        serverOptions.SchedulePollingInterval = TimeSpan.FromSeconds(options.SchedulePollSeconds);
        serverOptions.HeartbeatInterval = TimeSpan.FromSeconds(options.HeartbeatSeconds);
        serverOptions.CancellationCheckInterval = TimeSpan.FromSeconds(options.CancellationCheckSeconds);
        serverOptions.ServerTimeout = TimeSpan.FromSeconds(options.ServerTimeoutSeconds);
    }

    internal static void EnsureSerializerConfigured()
    {
        lock (SerializerGate)
        {
            if (_serializerConfigured)
            {
                return;
            }

            GlobalConfiguration.Configuration
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings();
            _serializerConfigured = true;
        }
    }
}
