using System.ComponentModel.DataAnnotations;
using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using JasperFx;
using JasperFx.CodeGeneration;
using JasperFx.RuntimeCompiler;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Wolverine;
using Wolverine.Postgresql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Registra Wolverine sobre PostgreSQL (<c>messaging</c>, cola <c>work</c> con <c>LISTEN/NOTIFY</c> y <c>AutoCreate.None</c>,
/// ADR 0076 §2, §4, §6 y §9). No se levanta durante la exportación OpenAPI (<c>GetDocument.Insider</c>) ni cuando no hay
/// conexión configurada.
/// </summary>
public static class QueuesRegistration
{
    public const string SchemaName = "messaging";
    public const string WorkQueueName = "work";
    public const string ServiceName = "ArquitecturaBaseMultitenant";

    private const string OpenApiExporterEntryAssembly = "GetDocument.Insider";
    private const string TestingEnvironment = "Testing";

    public static IServiceCollection AddQueues(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.TryAddSingleton<QueuedMessageCatalog>();

        if (Assembly.GetEntryAssembly()?.GetName().Name is OpenApiExporterEntryAssembly
            || !DatabaseConnections.IsConfigured(configuration))
        {
            services.AddScoped<IMessageQueue, DisabledMessageQueue>();
            return services;
        }

        services.TryAddSingleton<QueuedMessageRunner>();
        services.AddSingleton<IMissingHandler, QueuedMessageMissingHandler>();
        services.AddScoped<IMessageQueue, WolverineMessageQueue>();
        services.AddWolverineExtension<QueuedMessageContributorsExtension>();

        // Wolverine se configura antes de que exista el contenedor, así que lee aquí las mismas secciones que Application
        // inscribe y valida al arrancar; el singleton DatabaseConnections de DI sigue resolviéndose perezosamente en
        // PersistenceRegistration para respetar cualquier override posterior de configuración.
        var queueOptions = ReadOptions<QueueOptions>(configuration, QueueOptions.SectionName);
        var poolOptions = ReadOptions<DatabasePoolOptions>(configuration, DatabasePoolOptions.SectionName);
        var connections = DatabaseConnections.FromConfiguration(configuration, poolOptions);

        // ADR 0076 §9: en Development y Testing siempre es Dynamic; Static rige en la imagen de despliegue con codegen write.
        var useDynamicCodegen = queueOptions.TypeLoadMode == QueueCodeGenerationMode.Dynamic
            || environment.IsDevelopment()
            || environment.IsEnvironment(TestingEnvironment);

        if (useDynamicCodegen)
        {
            services.AddRuntimeCompilation();
        }

        services.AddWolverine(opts =>
        {
            opts.ServiceName = ServiceName;
            opts.Discovery.DisableConventionalDiscovery();
            opts.AutoBuildMessageStorageOnStartup = AutoCreate.None;
            opts.CodeGeneration.TypeLoadMode = useDynamicCodegen
                ? TypeLoadMode.Dynamic
                : TypeLoadMode.Static;

            opts.Durability.Mode = environment.IsEnvironment(TestingEnvironment)
                ? DurabilityMode.Solo
                : DurabilityMode.Balanced;
            opts.Durability.OutboxStaleTime = TimeSpan.FromSeconds(queueOptions.OutboxStaleSeconds);
            opts.Durability.ScheduledJobFirstExecution = TimeSpan.FromSeconds(queueOptions.ScheduledPollSeconds);
            opts.Durability.ScheduledJobPollingTime = TimeSpan.FromSeconds(queueOptions.ScheduledPollSeconds);
            opts.Durability.UpdateMetricsPeriod = TimeSpan.FromSeconds(queueOptions.MetricsUpdateSeconds);
            opts.Durability.HealthCheckPollingTime = TimeSpan.FromSeconds(queueOptions.HealthCheckPollSeconds);
            opts.Durability.OrphanedMessageSweepPollingTime = TimeSpan.FromSeconds(queueOptions.OrphanedSweepSeconds);
            opts.Durability.NodeReassignmentPollingTime = TimeSpan.FromSeconds(queueOptions.OrphanedSweepSeconds);
            // La cola de muertos vence sola, como los trabajos terminados de Hangfire: cada sobre guarda su vencimiento
            // (columna expires de la migración MessagingSchema) y el agente de durabilidad borra los vencidos.
            opts.Durability.DeadLetterQueueExpirationEnabled = true;
            opts.Durability.DeadLetterQueueExpiration = TimeSpan.FromDays(queueOptions.DeadLetterRetentionDays);

            opts.UsePostgresqlPersistenceAndTransport(
                    connections.Messaging,
                    SchemaName,
                    transportSchema: SchemaName)
                .EnableQueueNotifications();

            opts.ListenToPostgresqlQueue(WorkQueueName)
                .PollingInterval(TimeSpan.FromSeconds(queueOptions.FallbackPollSeconds))
                .ScheduledMessagePollingInterval(TimeSpan.FromSeconds(queueOptions.ScheduledPollSeconds));
        });

        return services;
    }

    private static TOptions ReadOptions<TOptions>(IConfiguration configuration, string sectionName)
        where TOptions : class, new()
    {
        var options = configuration.GetSection(sectionName).Get<TOptions>() ?? new TOptions();
        Validator.ValidateObject(options, new ValidationContext(options), validateAllProperties: true);
        return options;
    }
}
