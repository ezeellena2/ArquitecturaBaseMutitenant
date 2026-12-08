using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Trabajos recurrentes y mensajes durables aportados por el módulo WhatsApp (KAN-398).</summary>
public sealed partial class BackgroundCatalogTests
{
    static partial void ContributeWhatsAppCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages)
    {
        _ = messages;
        jobs.Add(new(WhatsAppMessageRetentionJob.Id, WhatsAppMessageRetentionJob.Cron, typeof(WhatsAppMessageRetentionJob)));
        jobs.Add(new(WhatsAppFlowSessionCleanupJob.Id, WhatsAppFlowSessionCleanupJob.Cron, typeof(WhatsAppFlowSessionCleanupJob)));
        jobs.Add(new(WhatsAppTemplateSyncJob.Id, WhatsAppTemplateSyncJob.Cron, typeof(WhatsAppTemplateSyncJob)));
    }

    [Fact]
    public void WhatsApp_inbound_drain_signal_defaults_to_platform_null_tenant()
    {
        var message = new DrainWhatsAppInbound();

        Assert.Null(message.TenantId);
    }
}
