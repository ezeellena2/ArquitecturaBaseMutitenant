using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Declaración en DI de una cola dedicada de RabbitMQ aportada por un módulo con su tope de paralelismo y
/// recepción por copia (ADR 0076 §4 y §6, KAN-422).
/// </summary>
public sealed record QueuedMessageListenerRegistration(
    string QueueName,
    int MaxParallelMessages,
    Func<IServiceProvider, bool>? IsEnabled = null);

/// <summary>
/// Interruptor por copia. En work se deriva a una cola del contrato sin reservar ni gastar intentos de negocio.
/// </summary>
public sealed record QueuedMessageCopySwitch(Type MessageType, bool ConsumesHere);

/// <summary>
/// Registra el productor transaccional y, en las copias habilitadas, RabbitMQ. No se levanta durante la
/// exportación OpenAPI (<c>GetDocument.Insider</c>) ni cuando no hay conexión configurada.
/// </summary>
public static class QueuesRegistration
{
    public const string SchemaName = "messaging";
    public const string WorkQueueName = QueuedMessageDefinition.DefaultQueue;

    private const string OpenApiExporterEntryAssembly = "GetDocument.Insider";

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
    /// por copia). Las demás confirman el traspaso a RabbitMQ antes de reconocer la entrega original.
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
        services.TryAddSingleton<WorkFunctionCatalog>();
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
        if (local && (!environment.IsDevelopment() || !configuration.GetValue<bool>("FileDispatch:Enabled")))
            throw new InvalidOperationException("Local cutover requires the Development environment and RabbitMQ.");

        services.TryAddSingleton<QueuedMessageRunner>();
        services.AddScoped<IMessageQueue, DispatchMessageQueue>();
        if (configuration.GetValue<bool>("FileDispatch:Enabled"))
        {
            services.AddSingleton<DispatchMetrics>();
            services.AddSingleton<RabbitMqHealthCheck>();
            services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq",
                failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded);
            services.AddHostedService<DispatchHost>();
        }
        if (local)
            services.AddSingleton<LocalQueueCutover>();

        return services;
    }

    // Después de las migraciones, antes de que el seed pueda resolver el transporte.
    public static Task PrepareLocalDispatchAsync(this IServiceProvider services, CancellationToken ct) =>
        services.GetService<LocalQueueCutover>() is { } cutover
            ? DispatchHost.PrepareLocalAsync(services, cutover, ct)
            : Task.CompletedTask;
}
