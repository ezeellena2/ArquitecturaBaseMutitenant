using System.Reflection;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0076 §1 y §5 (KAN-428): prohíbe cualquier <see cref="BackgroundService"/> propio en <c>Infrastructure</c> y <c>Api</c>
/// tras el retiro de <c>PeriodicWorker</c>, y fija la lista cerrada de <see cref="IHostedService"/> propios (con un parcial por
/// módulo quitable) para impedir que vuelva a entrar un bucle de sondeo por afuera de RabbitMQ y Hangfire.
/// </summary>
public sealed partial class BackgroundExecutionArchitectureTests
{
    private static readonly string[] CoreHostedServices =
    [
        "BackgroundWakeupBootstrap",
        "DispatchHost",
        "ScheduledJobCatalogSync",
    ];

    static partial void ContributeAssistantHostedServices(HashSet<string> declared);
    static partial void ContributeFormsHostedServices(HashSet<string> declared);
    static partial void ContributeHelpdeskHostedServices(HashSet<string> declared);
    static partial void ContributeWhatsAppHostedServices(HashSet<string> declared);

    [Fact]
    public void Infrastructure_and_Api_contain_zero_background_services()
    {
        var backgroundServices = ProductionTypes()
            .Where(IsForbiddenBackgroundService)
            .Select(type => type.FullName)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(backgroundServices);
    }

    [Fact]
    public void Hosted_services_in_Infrastructure_and_Api_match_the_exact_closed_list()
    {
        var declared = DeclaredHostedServiceNames();
        var actual = ProductionTypes()
            .Where(type => !type.IsAbstract && typeof(IHostedService).IsAssignableFrom(type))
            .Select(type => type.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(declared.Order(StringComparer.Ordinal), actual);
    }

    [Fact]
    public void Detector_rejects_any_background_service_or_unlisted_hosted_service()
    {
        var declared = DeclaredHostedServiceNames();

        Assert.True(IsForbiddenBackgroundService(typeof(SyntheticBackgroundWorker)));
        Assert.DoesNotContain(nameof(SyntheticHostedPoller), declared);
        Assert.DoesNotContain("NewPollingWorker", declared);
        Assert.DoesNotContain("PeriodicWorker", declared);
    }

    private static IEnumerable<Type> ProductionTypes() =>
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure").GetTypes()
            .Concat(Assembly.Load("ArquitecturaBaseMultitenant.Api").GetTypes());

    private static bool IsForbiddenBackgroundService(Type type) =>
        typeof(BackgroundService).IsAssignableFrom(type);

    private static HashSet<string> DeclaredHostedServiceNames()
    {
        var declared = new HashSet<string>(CoreHostedServices, StringComparer.Ordinal);
        ContributeAssistantHostedServices(declared);
        ContributeFormsHostedServices(declared);
        ContributeHelpdeskHostedServices(declared);
        ContributeWhatsAppHostedServices(declared);
        return declared;
    }

    private sealed class SyntheticBackgroundWorker : BackgroundService
    {
        protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.CompletedTask;
    }

    private sealed class SyntheticHostedPoller : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
