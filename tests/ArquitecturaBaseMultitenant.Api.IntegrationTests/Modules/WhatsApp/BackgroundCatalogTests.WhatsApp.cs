using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Trabajos recurrentes y mensajes durables aportados por el módulo WhatsApp (KAN-398).</summary>
public sealed partial class BackgroundCatalogTests
{
    static partial void ContributeWhatsAppCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages)
    {
    }

    [Fact]
    public void WhatsApp_inbound_drain_signal_defaults_to_platform_null_tenant()
    {
        var message = new DrainWhatsAppInbound();

        Assert.Null(message.TenantId);
    }
}
