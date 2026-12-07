using System.Reflection;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0076 §1 y §5 (B3): congela la lista cerrada de los 23 <see cref="PeriodicWorker"/> existentes hasta que los
/// migre KAN-398 e impide agregar nuevos <see cref="BackgroundService"/> o <see cref="PeriodicWorker"/>.
/// </summary>
public sealed partial class PeriodicWorkerArchitectureTests
{
    private static readonly string[] CoreWorkers =
    [
        "AccountDeletionWorker",
        "AccountRecoveryNoticeWorker",
        "IdempotencyCleanupWorker",
        "IdentityRetentionWorker",
        "InvitationExpiryWorker",
        "InvitationRetentionWorker",
        "NotificationReadCleanupWorker",
        "OutboxDispatcher",
        "OutboxRetentionWorker",
        "RateLimitCounterCleanupWorker",
    ];

    static partial void ContributeAssistantWorkers(HashSet<string> declared);
    static partial void ContributeFormsWorkers(HashSet<string> declared);
    static partial void ContributeWhatsAppWorkers(HashSet<string> declared);

    [Fact]
    public void Every_background_service_uses_the_common_worker_loop_and_belongs_to_the_closed_list()
    {
        var workers = Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure").GetTypes()
            .Concat(Assembly.Load("ArquitecturaBaseMultitenant.Api").GetTypes())
            .Where(type => !type.IsAbstract && typeof(BackgroundService).IsAssignableFrom(type))
            .ToArray();

        Assert.NotEmpty(workers);
        Assert.Empty(workers.Where(type => !typeof(PeriodicWorker).IsAssignableFrom(type)).Select(type => type.FullName));
        Assert.All(workers, type => Assert.Equal(typeof(PeriodicWorker), type.GetMethod("ExecuteAsync",
            BindingFlags.Instance | BindingFlags.NonPublic)!.DeclaringType));

        var declared = DeclaredWorkerNames();
        var actual = workers.Select(type => type.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(declared.Order(StringComparer.Ordinal), actual);
    }

    [Fact]
    public void Detector_rejects_any_new_periodic_worker_outside_the_closed_list()
    {
        var declared = DeclaredWorkerNames();
        Assert.DoesNotContain("NewPollingWorker", declared);
    }

    private static HashSet<string> DeclaredWorkerNames()
    {
        var declared = new HashSet<string>(CoreWorkers, StringComparer.Ordinal);
        ContributeAssistantWorkers(declared);
        ContributeFormsWorkers(declared);
        ContributeWhatsAppWorkers(declared);
        return declared;
    }
}
