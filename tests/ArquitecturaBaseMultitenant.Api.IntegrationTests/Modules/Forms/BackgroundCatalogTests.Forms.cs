using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Catálogo cerrado del módulo Formularios, desde la publicación hasta las acciones y sus avisos.</summary>
public sealed partial class BackgroundCatalogTests
{
    static partial void ContributeFormsCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages)
    {
        _ = jobs;
        messages.Add(ExpectedQueuedMessage.For<ExecuteFormPublication>(
            "forms.execute-publication",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "forms",
            executionTimeout: TimeSpan.FromMinutes(30)));
        messages.Add(ExpectedQueuedMessage.For<ExecuteFormAction>(
            "forms.execute-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "forms",
            runsAsPlatform: false));
        messages.Add(ExpectedQueuedMessage.For<ReconcileFormAction>(
            "forms.reconcile-action",
            [
                TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(4),
                TimeSpan.FromMinutes(8), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15),
            ],
            queue: "forms",
            runsAsPlatform: false));
        messages.Add(ExpectedQueuedMessage.For<NotifyStalledFormAction>(
            "forms.notify-stalled-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "forms",
            runsAsPlatform: false));
    }

    /// <summary>
    /// Una publicación con varias cuentas o Meta lento sigue mientras renueva su lease: Wolverine no le corta el token a los 60 s, que
    /// la dejaría para revisar sin que Meta haya rechazado nada.
    /// </summary>
    [Fact]
    public void Form_publication_runs_past_the_queue_default_while_its_lease_holds()
    {
        var chain = ChainFor(typeof(ExecuteFormPublication));

        Assert.NotNull(chain?.ExecutionTimeoutInSeconds);
        Assert.True(TimeSpan.FromSeconds(chain.ExecutionTimeoutInSeconds!.Value) > TimeSpan.FromMinutes(10));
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
