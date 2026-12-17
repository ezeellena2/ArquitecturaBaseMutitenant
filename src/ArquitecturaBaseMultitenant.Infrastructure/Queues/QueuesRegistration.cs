using System.ComponentModel.DataAnnotations;
using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using JasperFx;
using JasperFx.CodeGeneration;
using JasperFx.RuntimeCompiler;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Wolverine;
using Wolverine.Postgresql;
using Wolverine.Postgresql.Transport;
using Wolverine.Transports;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Declaración en DI de una cola PostgreSQL dedicada de Wolverine aportada por un módulo con su tope de paralelismo y
/// recepción por copia (ADR 0076 §4 y §6, KAN-422).
/// </summary>
public sealed record QueuedMessageListenerRegistration(
    string QueueName,
    int MaxParallelMessages,
    Func<IServiceProvider, bool>? IsEnabled = null);

/// <summary>
/// Interruptor por copia de un mensaje de la cola compartida (KAN-422): donde está apagado, la copia no lo consume y lo devuelve
/// a la cola para otra copia, como mucho <see cref="QueueOptions.CopySwitchHandBacks"/> veces (<see cref="QueuedMessageRunner"/>).
/// </summary>
public sealed record QueuedMessageCopySwitch(Type MessageType, bool ConsumesHere);

/// <summary>
/// Registra las colas. Solo para el drenaje local y los perfiles manuales incorpora Wolverine sobre PostgreSQL (<c>messaging</c>, cola <c>work</c> y colas dedicadas por módulo con
/// <c>LISTEN/NOTIFY</c> compartido y <c>AutoCreate.None</c>, ADR 0076 §2, §4, §6 y §9). No se levanta durante la
/// exportación OpenAPI (<c>GetDocument.Insider</c>) ni cuando no hay conexión configurada.
/// </summary>
public static class QueuesRegistration
{
    public const string SchemaName = "messaging";
    public const string WorkQueueName = QueuedMessageDefinition.DefaultQueue;
    public const string ServiceName = "ArquitecturaBaseMultitenant";

    private const string OpenApiExporterEntryAssembly = "GetDocument.Insider";
    private const string TestingEnvironment = "Testing";

    public static IServiceCollection AddQueuedMessageListener(
        this IServiceCollection services,
        string name,
        int maxParallelMessages,
        Func<IServiceProvider, bool>? isEnabled = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (!QueuedMessageDefinition.IsValidQueueName(name))
        {
            throw new ArgumentException(
                $"Queue name '{name}' must follow lowercase ASCII with hyphens and at most {QueuedMessageDefinition.MaxQueueNameLength} characters.",
                nameof(name));
        }

        if (string.Equals(name, WorkQueueName, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"Queue '{WorkQueueName}' is already registered by the core messaging infrastructure.",
                nameof(name));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxParallelMessages, 1);

        var alreadyDeclared = services.Any(descriptor =>
            descriptor.ServiceType == typeof(QueuedMessageListenerRegistration)
            && descriptor.ImplementationInstance is QueuedMessageListenerRegistration existing
            && string.Equals(existing.QueueName, name, StringComparison.Ordinal));
        if (alreadyDeclared)
        {
            throw new InvalidOperationException(
                $"Dedicated queued message listener '{name}' is already registered.");
        }

        services.AddSingleton(new QueuedMessageListenerRegistration(name, maxParallelMessages, isEnabled));
        return services;
    }

    /// <summary>
    /// Declara qué copias consumen <typeparamref name="TMessage"/> de la cola compartida (la clave de configuración que lo apaga
    /// por copia): las demás se lo devuelven a la cola en vez de confirmarlo sin hacer nada.
    /// </summary>
    public static IServiceCollection AddQueuedMessageCopySwitch<TMessage>(
        this IServiceCollection services,
        Func<IServiceProvider, bool> consumesHere)
        where TMessage : class, IQueuedMessage
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(consumesHere);

        services.AddSingleton(provider => new QueuedMessageCopySwitch(typeof(TMessage), consumesHere(provider)));
        return services;
    }

    /// <summary>
    /// Consume <typeparamref name="TTurn"/> como turno de una organización (ADR 0080): el consumidor es el turno común, que corre
    /// el <see cref="IOrganizationTurnWork{TTurn}"/> que registra el módulo.
    /// </summary>
    public static IServiceCollection AddOrganizationTurn<TTurn>(this IServiceCollection services)
        where TTurn : class, IOrganizationTurnMessage
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<OrganizationTurnMetrics>();
        services.TryAddScoped<OrganizationTurnQueue>();
        services.TryAddScoped<IOrganizationTurnQueue>(provider => provider.GetRequiredService<OrganizationTurnQueue>());
        services.AddScoped<IQueuedMessageConsumer<TTurn>, OrganizationTurnConsumer<TTurn>>();
        return services;
    }

    public static IServiceCollection AddQueues(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.TryAddSingleton<QueuedMessageCatalog>();
        services.TryAddSingleton<QueuedMessageBacklog>();
        services.TryAddSingleton<OrganizationTurnMetrics>();
        services.TryAddScoped<OrganizationTurnQueue>();
        services.TryAddScoped<IOrganizationTurnQueue>(provider => provider.GetRequiredService<OrganizationTurnQueue>());

        if (Assembly.GetEntryAssembly()?.GetName().Name is OpenApiExporterEntryAssembly
            || !DatabaseConnections.IsConfigured(configuration))
        {
            services.AddScoped<IMessageQueue, DisabledMessageQueue>();
            return services;
        }

        var local = configuration.GetValue<bool>("FileDispatch:LocalCutover");
        var drain = configuration.GetValue<bool>("FileDispatch:DrainLegacy");
        if (drain && !local)
            throw new InvalidOperationException("Legacy drain requires local cutover.");
        if (local && (!environment.IsDevelopment() || !configuration.GetValue<bool>("FileDispatch:Enabled")))
            throw new InvalidOperationException("Local cutover requires the Development environment and RabbitMQ.");

        services.TryAddSingleton<QueuedMessageRunner>();
        services.AddScoped<IMessageQueue, DispatchMessageQueue>();
        if (configuration.GetValue<bool>("FileDispatch:Enabled"))
        {
            services.AddSingleton<DispatchMetrics>();
            services.AddHostedService<FileDispatchHost>();
        }
        if (local)
        {
            services.AddSingleton(provider => new LocalQueueCutover(
                provider.GetRequiredService<QueuedMessageCatalog>(), rabbitOnly: !drain));
            if (!drain) return services;
        }

        AddLegacyTransport(services, configuration, environment);
        return services;
    }

    private static void AddLegacyTransport(
        IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        RegisterLegacyServices(services);

        // Wolverine se configura antes de que exista el contenedor, así que lee aquí las mismas secciones que Application
        // inscribe y valida al arrancar; el singleton DatabaseConnections de DI sigue resolviéndose perezosamente en
        // PersistenceRegistration para respetar cualquier override posterior de configuración.
        var queueOptions = ReadQueueOptions(configuration);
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
        });
    }

    // Después de las migraciones, antes de que el seed pueda resolver el transporte.
    public static Task PrepareLocalDispatchAsync(this IServiceProvider services, CancellationToken ct) =>
        services.GetService<LocalQueueCutover>() is { } cutover
            ? FileDispatchHost.PrepareLocalAsync(services, cutover, ct)
            : Task.CompletedTask;

    internal static void ConfigureQueueListener(
        PostgresqlListenerConfiguration listener,
        int maxParallelMessages,
        QueueOptions queueOptions)
    {
        listener
            .PollingInterval(TimeSpan.FromSeconds(queueOptions.FallbackPollSeconds))
            .ScheduledMessagePollingInterval(TimeSpan.FromSeconds(queueOptions.ScheduledPollSeconds))
            .MaximumMessagesToReceive(maxParallelMessages)
            .UseDurableInbox(new BufferingLimits(maxParallelMessages, Math.Max(0, maxParallelMessages - 1)));

        if (maxParallelMessages == 1)
        {
            listener.Sequential();
        }
        else
        {
            listener.MaximumParallelMessages(maxParallelMessages);
        }
    }

    private static void RegisterLegacyServices(IServiceCollection services)
    {
        services.AddSingleton<IMissingHandler, QueuedMessageMissingHandler>();
        services.AddScoped<WolverineMessageQueue>();
        services.AddWolverineExtension<QueuedMessageContributorsExtension>();
        services.AddSingleton<DeadLetterHealthSampler>();
        services.AddSingleton<IHealthCheckPublisher>(provider => provider.GetRequiredService<DeadLetterHealthSampler>());
        services.AddHealthChecks().AddCheck<DeadLetterHealthCheck>(DeadLetterHealthCheck.Name, HealthStatus.Degraded);
        services.Configure<HealthCheckPublisherOptions>(options =>
        {
            options.Period = TimeSpan.FromSeconds(60);
            options.Timeout = TimeSpan.FromSeconds(5);
            // Solo ejecuta el muestreador. Los checks de HTTP se siguen evaluando a pedido.
            options.Predicate = static _ => false;
        });
    }

    internal static QueueOptions ReadQueueOptions(IConfiguration configuration) =>
        ReadOptions<QueueOptions>(configuration, QueueOptions.SectionName);

    private static TOptions ReadOptions<TOptions>(IConfiguration configuration, string sectionName)
        where TOptions : class, new()
    {
        var options = configuration.GetSection(sectionName).Get<TOptions>() ?? new TOptions();
        Validator.ValidateObject(options, new ValidationContext(options), validateAllProperties: true);
        return options;
    }
}
