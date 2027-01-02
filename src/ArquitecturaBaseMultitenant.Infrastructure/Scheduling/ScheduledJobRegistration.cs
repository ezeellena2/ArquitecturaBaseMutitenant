using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>Identidad, horario y recursos del trabajo instalado por el núcleo o por un módulo.</summary>
public sealed record ScheduledJobDescriptor(string Id, string Cron, Type JobType, string Function, ResourceManager Texts)
{
    public IReadOnlyList<ScheduledJobMode> AllowedModes { get; init; } = [];
}

/// <summary>Indexa los trabajos instalados por identidad para ejecutar cada horario con su implementación.</summary>
internal sealed class ScheduledJobCatalog
{
    private readonly Dictionary<string, ScheduledJobDescriptor> _byId;

    public ScheduledJobCatalog(IEnumerable<ScheduledJobDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(descriptors);

        _byId = new Dictionary<string, ScheduledJobDescriptor>(StringComparer.Ordinal);
        foreach (var descriptor in descriptors)
        {
            if (!_byId.TryAdd(descriptor.Id, descriptor))
            {
                throw new InvalidOperationException(
                    $"Duplicate scheduled job id '{descriptor.Id}'. Scheduled job ids must be unique.");
            }
        }
    }

    public IReadOnlyCollection<ScheduledJobDescriptor> All => _byId.Values;

    public bool Contains(string jobId) => _byId.ContainsKey(jobId);

    public bool TryGet(string jobId, out ScheduledJobDescriptor descriptor) =>
        _byId.TryGetValue(jobId, out descriptor!);
}

/// <summary>
/// Registra trabajos recurrentes <see cref="IScheduledJob"/> en el catálogo sincronizado con Hangfire (ADR 0076 §5).
/// </summary>
public static class ScheduledJobRegistration
{
    public static IServiceCollection AddScheduledJob<TJob>(this IServiceCollection services)
        where TJob : class, IScheduledJob
    {
        ArgumentNullException.ThrowIfNull(services);

        var id = TJob.Id;
        if (!QueuedMessageDefinition.IsValidIdentity(id))
        {
            throw new ArgumentException(
                $"Scheduled job id '{id}' must follow '<area>.<name>' in lowercase ASCII with hyphens.",
                nameof(TJob));
        }

        var cron = TJob.Cron;
        if (string.IsNullOrWhiteSpace(cron))
        {
            throw new ArgumentException($"Scheduled job '{id}' must declare a non-empty UTC cron expression.", nameof(TJob));
        }

        var alreadyRegistered = services.Any(descriptor =>
            descriptor.ServiceType == typeof(ScheduledJobDescriptor)
            && descriptor.ImplementationInstance is ScheduledJobDescriptor existing
            && string.Equals(existing.Id, id, StringComparison.Ordinal));
        if (alreadyRegistered)
        {
            throw new InvalidOperationException(
                $"Duplicate scheduled job id '{id}'. Scheduled job ids must be unique.");
        }

        services.AddSingleton(new ScheduledJobDescriptor(id, cron, typeof(TJob), TJob.Function, TJob.Texts) { AllowedModes = TJob.AllowedModes });
        services.TryAddScoped<TJob>();
        return services;
    }

    internal static IServiceCollection AddScheduledJobInfrastructure(this IServiceCollection services)
    {
        services.TryAddSingleton<ScheduledJobCatalog>();
        services.TryAddScoped<IScheduledJobScheduler>(provider => new ScheduledJobScheduler(
            provider.GetRequiredService<ScheduledJobCatalogSync>(), provider.GetRequiredService<Hangfire.IRecurringJobManager>()));
        services.TryAddScoped(provider => new ScheduledJobDispatcher(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ScheduledJobCatalog>(),
            provider.GetRequiredService<ILogger<ScheduledJobDispatcher>>(),
            provider.GetService<Hangfire.JobStorage>(),
            provider.GetService<ScheduledJobCatalogSync>()));
        return services;
    }
}
