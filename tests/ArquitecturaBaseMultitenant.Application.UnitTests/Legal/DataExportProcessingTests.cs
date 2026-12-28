using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Application.Services.Legal;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Legal;

/// <summary>La cola reintenta los pedidos y conserva el vencimiento de cada copia publicada.</summary>
public sealed class DataExportProcessingTests
{
    [Fact]
    public void Common_queue_owns_the_three_attempts_and_closes_interrupted_exports()
    {
        var entry = Assert.Single(new LegalQueuedMessageContributor().Messages,
            definition => definition.Identity == "identity.prepare-data-export");
        Assert.Equal(QueuedMessageInterruption.RetryThenClose, entry.OnInterruption);
        Assert.True(entry.RetriesFailures);
        Assert.Equal([TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)], entry.RetryDelays);
    }

    [Fact]
    public async Task Recovery_resumes_pending_requests_and_preserves_expiration_dates()
    {
        var clock = new FakeTimeProvider();
        var now = clock.GetUtcNow().UtcDateTime;
        var queued = DataExport.Request(Guid.NewGuid(), "confirmed", now);
        var running = DataExport.Request(Guid.NewGuid(), "confirmed", now);
        var ready = DataExport.Request(Guid.NewGuid(), "confirmed", now);
        var revoked = DataExport.Request(Guid.NewGuid(), "confirmed", now);
        foreach (var export in new[] { running, ready, revoked }) Assert.True(export.TryStart());
        Assert.True(ready.TryComplete(Guid.NewGuid(), now));
        Assert.True(revoked.TryComplete(Guid.NewGuid(), now));
        revoked.Revoke();
        var repo = InterfaceStub.Of<IDataExportRepository>(new()
        {
            [nameof(IDataExportRepository.ListPendingAsync)] = args =>
            {
                Assert.Equal(now.AddSeconds(1), Assert.IsType<DateTime>(args[0]));
                return Task.FromResult<IReadOnlyList<DataExport>>([queued, running, ready, revoked]);
            },
        });
        var signals = new Dictionary<IQueuedMessage, TimeSpan>();
        var queue = InterfaceStub.Of<IMessageQueue>(new()
        {
            [nameof(IMessageQueue.SendAsync)] = args =>
            {
                signals.Add((IQueuedMessage)args[0]!, args[1] is TimeSpan delay ? delay : TimeSpan.Zero);
                return Task.CompletedTask;
            },
        });
        var work = InterfaceStub.Of<IUnitOfWork>(new()
        {
            [nameof(IUnitOfWork.ExecuteInTransactionAsync)] = args =>
                ((Func<CancellationToken, Task<Result<Guid?>>>)args[0]!)((CancellationToken)args[2]!),
        });
        var worker = new DataExportProcessingService(InterfaceStub.Of<IDataExportPreparationService>(new()),
            InterfaceStub.Of<IFileIntake>(new()), new DataExportWriter([], clock), repo,
            InterfaceStub.Of<ILoginMethodRepository>(new()),
            new StoredFileWriter(InterfaceStub.Of<IStoredFileRepository>(new()), InterfaceStub.Of<ITenantContext>(new()), clock, queue),
            queue, work, clock, NullLogger<DataExportProcessingService>.Instance);

        var result = await worker.ResumeAsync(now.AddSeconds(1), null, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(4, signals.Count);
        Assert.Equal(TimeSpan.Zero, signals[new PrepareDataExport(queued.Id)]);
        Assert.Equal(TimeSpan.Zero, signals[new PrepareDataExport(running.Id)]);
        Assert.True(signals[new ExpireDataExport(ready.Id)] >= TimeSpan.FromHours(48));
        Assert.Equal(TimeSpan.Zero, signals[new ExpireDataExport(revoked.Id)]);
    }
}
