using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>La sincronización de la bandeja se reserva y consume en la organización de cada pedido.</summary>
public sealed partial class BackgroundCatalogTests
{
    static partial void ContributeHelpdeskCatalog(List<ExpectedScheduledJob> jobs, List<ExpectedQueuedMessage> messages)
    {
        jobs.Add(new(HelpdeskDailyJob.Id, HelpdeskDailyJob.Cron, typeof(HelpdeskDailyJob)));
        messages.Add(ExpectedQueuedMessage.For<SyncHelpdeskRequests>("helpdesk.sync-requests",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: "helpdesk", requiresKeyRing: false, runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(5)));
    }
}
