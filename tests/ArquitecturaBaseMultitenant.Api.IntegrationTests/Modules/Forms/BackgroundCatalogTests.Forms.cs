using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Trabajos recurrentes y mensajes durables aportados por el módulo Formularios (KAN-398).</summary>
public sealed partial class BackgroundCatalogTests
{
    static partial void ContributeFormsCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages)
    {
        jobs.Add(new(FormPublicationRescueJob.Id, FormPublicationRescueJob.Cron, typeof(FormPublicationRescueJob)));
        messages.Add(ExpectedQueuedMessage.For<ExecuteFormPublication>(
            "forms.execute-publication",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "forms"));
    }

    [Fact]
    public void Form_publication_message_carries_publication_id_and_platform_null_tenant_by_default()
    {
        var publicationId = Guid.NewGuid();
        var message = new ExecuteFormPublication(publicationId);

        Assert.Equal(publicationId, message.PublicationId);
        Assert.Null(message.TenantId);
    }
}
