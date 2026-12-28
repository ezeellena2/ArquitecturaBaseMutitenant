using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal;

/// <summary>La recuperación común retoma una preparación cuyo cierre falló sin volver a notificar al titular.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class DataExportRecoveryTests(ApiFactory factory)
{
    [Fact]
    public async Task Losing_the_final_commit_resumes_the_same_request_and_late_deliveries_do_not_notify_twice()
    {
        var ct = TestContext.Current.CancellationToken;
        var queue = new SignalQueue(factory.Services.GetRequiredService<TimeProvider>(), TimeSpan.Zero, [typeof(PrepareDataExport)]);
        await using var host = DataExportTests.ManualHost(factory, services => services.AddSingleton<IMessageQueue>(queue));
        using var client = DataExportTests.CreateClient(host);
        var owner = await AccountJourney.RegisterAsync(factory, client, ct);
        var id = await DataExportTests.RequestAsync(client);
        var message = new PrepareDataExport(id);
        queue.Lose();
        await using (var scope = host.Services.CreateAsyncScope())
            Assert.NotNull((await scope.ServiceProvider.GetRequiredService<IDataExportPreparationService>().ClaimAsync(id, ct)).Value);

        var probe = new CommitFailureProbe();
        await using (var failing = DataExportTests.ManualHost(factory, services => FailingCommitUnitOfWork.Replace(services, probe)))
        await using (var scope = failing.Services.CreateAsyncScope())
        {
            var worker = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<PrepareDataExport>>();
            await Assert.ThrowsAsync<ExpectedCommitFailure>(() => worker.GiveUpAsync(message, ct));
            Assert.True(probe.RolledBackBeforeLeaving);
        }

        await using var check = host.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var pending = await db.DataExports.AsNoTracking().SingleAsync(item => item.Id == id, ct);
        Assert.Equal(DataExportState.Processing, pending.State);
        var service = check.ServiceProvider.GetRequiredService<IDataExportProcessingService>();
        Assert.True((await service.ResumeAsync(pending.RequestedAtUtc.AddSeconds(1), null, ct)).IsSuccess);
        var signal = Assert.Single(queue.Pending, item => item.Message is PrepareDataExport prepare && prepare.ExportId == id);
        foreach (var delivery in new[] { (PrepareDataExport)signal.Message, message })
        {
            await using var scope = host.Services.CreateAsyncScope();
            var worker = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<PrepareDataExport>>();
            Assert.True((await worker.ConsumeAsync(delivery, ct)).IsSuccess);
        }

        await using (var late = host.Services.CreateAsyncScope())
            await late.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<PrepareDataExport>>().GiveUpAsync(message, ct);
        var ready = await db.DataExports.AsNoTracking().SingleAsync(item => item.Id == id, ct);
        Assert.Equal(DataExportState.Ready, ready.State);
        Assert.NotNull(ready.FileId);
        Assert.Single(await db.OutboxMessages.AsNoTracking().Where(item => item.UserId == owner.UserId
            && item.Channel == OutboxChannel.Email && item.DiscardAfterUtc == ready.ExpiresAtUtc).ToArrayAsync(ct));
    }
}
