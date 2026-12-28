using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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

        services.AddHangfire(static _ => { });
        services.Replace(ServiceDescriptor.Singleton<JobStorage>(provider =>
        {
            var connections = provider.GetRequiredService<DatabaseConnections>();
            var options = provider.GetRequiredService<IOptions<ScheduledJobOptions>>().Value;
            return CreateStorage(connections, options, provider.GetRequiredService<ILogger<ScheduledJobLocks>>());
        }));

        services.AddScheduledJobInfrastructure();
        services.TryAddSingleton<ScheduledJobCatalogSync>();

        if (!environment.IsEnvironment("Testing"))
        {
            services.AddHostedService(provider => provider.GetRequiredService<ScheduledJobCatalogSync>());
            services.AddHangfireServer((provider, serverOptions) =>
                ConfigureServer(
                    provider.GetRequiredService<IOptions<ScheduledJobOptions>>().Value,
                    serverOptions,
                    provider.GetRequiredService<ScheduledJobCatalogSync>().ServerName));
        }

        return services;
    }

    internal static ScheduledJobStorage CreateStorage(DatabaseConnections connections, ScheduledJobOptions options,
        ILogger<ScheduledJobLocks>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(connections);
        ArgumentNullException.ThrowIfNull(options);
        // La invisibilidad deslizante renueva la vez tomada mientras corre: sin ella, a los 30 minutos otro worker vuelve a
        // tomar la misma vez y la corre de nuevo, aunque la primera siga.
        var storageOptions = new PostgreSqlStorageOptions
        {
            SchemaName = HangfireSchemaInstaller.SchemaName,
            PrepareSchemaIfNecessary = false,
            QueuePollInterval = TimeSpan.FromSeconds(options.QueuePollSeconds),
            EnableLongPolling = false,
            UseSlidingInvisibilityTimeout = true,
        };
        return CreateStorage(
            connections.Jobs,
            connections.JobLocks,
            storageOptions,
            TimeSpan.FromDays(options.FailedRetentionDays), logger: logger);
    }

    /// <summary>El almacenamiento sobre el pool de Hangfire, con los locks de los trabajos en conexiones propias sin pool.</summary>
    internal static ScheduledJobStorage CreateStorage(
        string jobsConnectionString,
        string jobLocksConnectionString,
        PostgreSqlStorageOptions storageOptions,
        TimeSpan? failedRetention = null,
        TimeSpan? lockWatchInterval = null,
        ILogger<ScheduledJobLocks>? logger = null) =>
        new(new NpgsqlConnectionFactory(jobsConnectionString, storageOptions), storageOptions,
            new ScheduledJobLocks(jobLocksConnectionString, lockWatchInterval, logger),
            failedRetention ?? TimeSpan.FromDays(14));

    internal static void ConfigureServer(
        ScheduledJobOptions options,
        BackgroundJobServerOptions serverOptions,
        string? serverName = null)
    {
        if (!string.IsNullOrWhiteSpace(serverName))
        {
            serverOptions.ServerName = serverName;
        }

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
