using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Retention;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Catálogo cerrado del módulo Formularios, desde la publicación hasta las acciones y sus avisos.</summary>
public sealed partial class BackgroundCatalogTests
{
    static partial void ContributeFormsCatalog(
        List<ExpectedScheduledJob> jobs,
        List<ExpectedQueuedMessage> messages)
    {
        jobs.Add(new(FormDocumentRetentionJob.Id, FormDocumentRetentionJob.Cron, typeof(FormDocumentRetentionJob)));
        messages.Add(ExpectedQueuedMessage.For<ExecuteFormPublication>(
            "forms.execute-publication",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "formpublications",
            executionTimeout: TimeSpan.FromMinutes(30)));
        messages.Add(ExpectedQueuedMessage.For<ResumeFormActivation>(
            "forms.resume-activation",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "forms", runsAsPlatform: false));
        messages.Add(ExpectedQueuedMessage.For<ExecuteFormAction>(
            "forms.execute-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "forms",
            runsAsPlatform: false,
            executionTimeout: TimeSpan.FromMinutes(5)));
        // Sobre de la versión anterior (ADR 0060): solo despierta la fila; las consultas esperan en la fila (KAN-700).
        messages.Add(ExpectedQueuedMessage.For<ReconcileFormAction>(
            "forms.reconcile-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "forms",
            runsAsPlatform: false));
        messages.Add(ExpectedQueuedMessage.For<NotifyStalledFormAction>(
            "forms.notify-stalled-action",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "forms",
            runsAsPlatform: false));
        messages.Add(ExpectedQueuedMessage.For<ReadFormDocument>(
            "forms.read-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: "forms", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(2), resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<AutoLoadFormDocument>(
            "forms.auto-load-document",
            [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)],
            queue: "forms", runsAsPlatform: false, resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<ExtractFormDocument>(
            "forms.extract-document",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: "forms", runsAsPlatform: false, executionTimeout: TimeSpan.FromMinutes(2), resolvesTenantKind: true));
        messages.Add(ExpectedQueuedMessage.For<PreparePublishedFormDocumentRereads>(
            "forms.prepare-published-document-rereads",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            queue: "forms", runsAsPlatform: false, resolvesTenantKind: true));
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
