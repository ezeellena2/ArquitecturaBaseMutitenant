using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// K1 (KAN-404, ADR 0076 §4 y §5): verifica en ambos sentidos que el catálogo de trabajos recurrentes
/// (<see cref="ScheduledJobCatalog"/>, sincronizado en Hangfire) y el catálogo de mensajes durables
/// (<see cref="QueuedMessageCatalog"/>) coincidan exactamente con la lista cerrada declarada por el núcleo y los módulos
/// instalados (id, cron y clase en Hangfire; identidad, tipo, cola, esperas, anillo de claves y alcance de organización en RabbitMQ).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class BackgroundCatalogTests(ApiFactory factory)
{
    private static readonly ExpectedScheduledJob[] CoreScheduledJobs =
    [
        // El rescate global solo corre al iniciar. No tiene una entrada recurrente.
        new(IdempotencyCleanupJob.Id, IdempotencyCleanupJob.Cron, typeof(IdempotencyCleanupJob)),
        new(IdentityRetentionJob.Id, IdentityRetentionJob.Cron, typeof(IdentityRetentionJob)),
        new(IntegrationFeedbackRetentionJob.Id, IntegrationFeedbackRetentionJob.Cron, typeof(IntegrationFeedbackRetentionJob)),
        new(InvitationRetentionJob.Id, InvitationRetentionJob.Cron, typeof(InvitationRetentionJob)),
        new(NotificationReadCleanupJob.Id, NotificationReadCleanupJob.Cron, typeof(NotificationReadCleanupJob)),
        new(OutboxRetentionJob.Id, OutboxRetentionJob.Cron, typeof(OutboxRetentionJob)),
        new(RateLimitCounterCleanupJob.Id, RateLimitCounterCleanupJob.Cron, typeof(RateLimitCounterCleanupJob)),
        new(StoredFileSafetyNetJob.Id, StoredFileSafetyNetJob.Cron, typeof(StoredFileSafetyNetJob)),
    ];

    private static readonly ExpectedQueuedMessage[] CoreQueuedMessages =
    [
        ExpectedQueuedMessage.For<NotifyAccountRecovery>(
            "identity.notify-account-recovery",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)]),
        ExpectedQueuedMessage.For<ProcessAccountDeletion>(
            "identity.process-account-deletion",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false, executionTimeout: TimeSpan.FromMinutes(5)),
        ExpectedQueuedMessage.For<PrepareDataExport>(
            "identity.prepare-data-export",
            [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)],
            queue: "files", executionTimeout: TimeSpan.FromMinutes(5)),
        ExpectedQueuedMessage.For<ExpireDataExport>(
            "identity.expire-data-export",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false),
        ExpectedQueuedMessage.For<CheckInvitationExpiries>(
            "invitations.check-expiries",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false, runsAsPlatform: false),
        ExpectedQueuedMessage.For<CheckIntegrationCredentialExpiries>(
            "integrations.check-credential-expiries",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false, runsAsPlatform: false),
        ExpectedQueuedMessage.For<DrainOutbox>(
            "messaging.drain-outbox",
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)],
            queue: "outbox"),
        ExpectedQueuedMessage.For<ApplyScheduledJobs>(
            "platform.apply-scheduled-jobs",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(5), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false),
        ExpectedQueuedMessage.For<DeleteStoredFiles>(
            "files.delete-stored-files",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(10), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false, runsAsPlatform: false, queue: "files"),
    ];

    static partial void ContributeAssistantCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages,
        IServiceProvider services);

    static partial void ContributeFormsCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages);

    static partial void ContributeWhatsAppCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages);

    static partial void ContributeHelpdeskCatalog(List<ExpectedScheduledJob> jobs, List<ExpectedQueuedMessage> messages);

    [Fact]
    public async Task Scheduled_jobs_and_queued_messages_match_closed_catalog_in_both_directions()
    {
        var ct = TestContext.Current.CancellationToken;
        // El administrador se inicializa en un host vivo. Hangfire guarda su proveedor de logs por proceso.
        await using var host = factory.WithWebHostBuilder(static _ => { });
        var expectedJobs = new List<ExpectedScheduledJob>(CoreScheduledJobs);
        var expectedMessages = new List<ExpectedQueuedMessage>(CoreQueuedMessages);

        ContributeAssistantCatalog(expectedJobs, expectedMessages, host.Services);
        ContributeFormsCatalog(expectedJobs, expectedMessages);
        ContributeHelpdeskCatalog(expectedJobs, expectedMessages);
        ContributeWhatsAppCatalog(expectedJobs, expectedMessages);

        var actualJobs = host.Services.GetRequiredService<ScheduledJobCatalog>()
            .All
            .OrderBy(descriptor => descriptor.Id, StringComparer.Ordinal)
            .Select(descriptor => new ExpectedScheduledJob(descriptor.Id, descriptor.Cron, descriptor.JobType))
            .ToArray();

        Assert.Equal(
            expectedJobs.OrderBy(job => job.Id, StringComparer.Ordinal).ToArray(),
            actualJobs);

        // Valida contra Hangfire real que cada id y expresión cron del catálogo se registren sin error en UTC.
        await host.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(ct);

        var actualMessages = host.Services.GetRequiredService<QueuedMessageCatalog>()
            .All
            .OrderBy(definition => definition.Identity, StringComparer.Ordinal)
            .ToArray();

        var orderedExpectedMessages = expectedMessages
            .OrderBy(message => message.Identity, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            orderedExpectedMessages.Select(message => message.Identity),
            actualMessages.Select(definition => definition.Identity));

        for (var index = 0; index < orderedExpectedMessages.Length; index++)
        {
            var expected = orderedExpectedMessages[index];
            var actual = actualMessages[index];

            Assert.Equal(expected.Identity, actual.Identity);
            Assert.Equal(expected.MessageType, actual.MessageType);
            Assert.Equal(expected.Queue, actual.Queue);
            Assert.Equal(expected.RetryDelays, actual.RetryDelays);
            Assert.Equal(expected.RequiresKeyRing, actual.RequiresKeyRing);
            Assert.Equal(expected.RunsAsPlatform, actual.RunsAsPlatform);
            Assert.Equal(expected.AllowsSystemRouting, actual.AllowsSystemRouting);
            Assert.Equal(expected.ResolvesTenantKind, actual.ResolvesTenantKind);
            Assert.Equal(expected.ExecutionTimeout, actual.ExecutionTimeout);

            Assert.Equal(expected.ExecutionTimeout ?? QueuedMessageDefinition.DefaultExecutionTimeout,
                actual.EffectiveExecutionTimeout);
        }
    }

    private TimeSpan DeadlineFor(Type type) =>
        factory.Services.GetRequiredService<QueuedMessageCatalog>().GetRequired(type).EffectiveExecutionTimeout;

    internal sealed record ExpectedScheduledJob(string Id, string Cron, Type JobType);

    internal sealed record ExpectedQueuedMessage(
        string Identity,
        Type MessageType,
        string Queue,
        IReadOnlyList<TimeSpan> RetryDelays,
        bool RequiresKeyRing = true,
        bool RunsAsPlatform = true,
        bool AllowsSystemRouting = false,
        TimeSpan? ExecutionTimeout = null,
        bool ResolvesTenantKind = false)
    {
        public static ExpectedQueuedMessage For<TMessage>(
            string identity,
            IReadOnlyList<TimeSpan> retryDelays,
            string queue = QueuedMessageDefinition.DefaultQueue,
            bool requiresKeyRing = true,
            bool runsAsPlatform = true,
            bool allowsSystemRouting = false,
            TimeSpan? executionTimeout = null,
            bool resolvesTenantKind = false) =>
            new(identity, typeof(TMessage), queue, retryDelays, requiresKeyRing, runsAsPlatform, allowsSystemRouting, executionTimeout, resolvesTenantKind);
    }
}
