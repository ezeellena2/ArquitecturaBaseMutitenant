using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>Qué hace un aviso con los archivos que se soltaron: borra una tanda, y después pide otro o deja que insista la cola.</summary>
public sealed class AssistantRetentionServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Los borra y anota todos juntos. Con la tanda llena pide otro aviso en esa misma transacción.</summary>
    [Theory]
    [InlineData(3, 0)]
    [InlineData(AssistantRetentionService.FilesPerNotice, 1)]
    public async Task A_notice_deletes_one_batch_and_asks_for_another_only_if_it_was_full(int files, int requests)
    {
        var world = new World(files);

        Assert.True((await world.Service.ConsumeAsync(world.Notice, Ct)).IsSuccess);

        Assert.Empty(world.Pending);
        Assert.Equal(files, world.Attempts.Count);
        Assert.Equal(requests, world.Requests);
        Assert.Equal((1, 1), (world.Work.Transactions, world.Work.Commits));
    }

    /// <summary>
    /// El que falla no frena a los demás. Si queda más por hacer sigue otro aviso, y la falla va al registro. Si no queda más que lo que falló,
    /// la falla llega a la cola, que insiste: nunca insisten dos.
    /// </summary>
    [Theory]
    [InlineData(5, false)]
    [InlineData(AssistantRetentionService.FilesPerNotice, true)]
    public async Task A_file_that_fails_does_not_hold_the_others_and_only_one_notice_insists(int files, bool followed)
    {
        var world = new World(files);
        var stuck = world.Pending[0];
        world.OnDelete = (key, _) => key == stuck.StorageKey ? throw new IOException("Simulated storage failure.") : Task.CompletedTask;

        var attempt = world.Service.ConsumeAsync(world.Notice, Ct);
        if (followed) Assert.True((await attempt).IsSuccess);
        else await Assert.ThrowsAsync<IOException>(() => attempt);

        Assert.Equal([stuck], world.Pending);
        Assert.Equal(files, world.Attempts.Count);
        Assert.Equal(followed ? 1 : 0, world.Requests);
        Assert.Equal(1, world.Work.Commits);
        Assert.Contains(world.Log.Collector.GetSnapshot(), record => record.Message.Contains(nameof(IOException), StringComparison.Ordinal));
    }

    /// <summary>Con el almacén caído se rinde a los pocos intentos, así no ocupa el lugar de otro, y no da nada por borrado.</summary>
    [Fact]
    public async Task A_storage_that_is_down_ends_the_attempt_early_and_leaves_everything_for_the_retry()
    {
        var world = new World(AssistantRetentionService.FilesPerNotice)
        {
            OnDelete = (_, _) => throw new IOException("Simulated storage failure."),
        };

        await Assert.ThrowsAsync<IOException>(() => world.Service.ConsumeAsync(world.Notice, Ct));

        Assert.Equal(AssistantRetentionService.FailuresToStop, world.Attempts.Count);
        Assert.Equal(AssistantRetentionService.FilesPerNotice, world.Pending.Count);
        Assert.Equal((0, 0), (world.Requests, world.Work.Transactions));
    }

    /// <summary>Uno que el almacén deja colgado gasta su propio plazo, y los demás se borran.</summary>
    [Fact]
    public async Task A_file_left_hanging_uses_up_only_its_own_time()
    {
        var world = new World(4);
        var stuck = world.Pending[0];
        world.OnDelete = async (key, ct) =>
        {
            if (key != stuck.StorageKey) return;
            var answer = Task.Delay(Timeout.InfiniteTimeSpan, ct);
            world.Clock.Advance(StoredFileCleanupPolicy.FileTimeout);
            await answer;
        };

        await Assert.ThrowsAsync<TimeoutException>(() => world.Service.ConsumeAsync(world.Notice, Ct));

        Assert.Equal([stuck], world.Pending);
        Assert.Equal(4, world.Attempts.Count);
    }

    /// <summary>Con el almacén lento guarda lo que ya borró antes de que se le venza el plazo, y sigue otro aviso.</summary>
    [Fact]
    public async Task A_slow_storage_keeps_what_was_deleted_and_another_notice_goes_on()
    {
        var world = new World(20);
        world.OnDelete = (_, _) =>
        {
            world.Clock.Advance(TimeSpan.FromSeconds(9));
            return Task.CompletedTask;
        };

        Assert.True((await world.Service.ConsumeAsync(world.Notice, Ct)).IsSuccess);

        Assert.Equal((10, 10, 1), (world.Attempts.Count, world.Pending.Count, world.Requests));
    }

    /// <summary>La limpieza del día pide solo donde quedó algo.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public async Task The_daily_run_asks_only_where_something_was_left(int files, int requests)
    {
        var world = new World(files);

        Assert.True((await world.Service.RequestReleasedFilesAsync(Ct)).IsSuccess);

        Assert.Equal((requests, requests), (world.Requests, world.Work.Transactions));
        Assert.Empty(world.Attempts);
    }

    private sealed class World : IFileStore, IMessageQueue
    {
        internal World(int files)
        {
            Pending = [.. Enumerable.Range(0, files).Select(index => new AssistantFileCleanupRow(Guid.CreateVersion7(), $"assistant/{index}"))];
            var repository = InterfaceStub.Of<IAssistantRetentionRepository>(new()
            {
                [nameof(IAssistantRetentionRepository.SampleCleanupAsync)] =
                    arguments => Task.FromResult<IReadOnlyList<AssistantFileCleanupRow>>([.. Pending.Take((int)arguments[0]!)]),
                [nameof(IAssistantRetentionRepository.HasCleanupAsync)] = _ => Task.FromResult(Pending.Count > 0),
                [nameof(IAssistantRetentionRepository.RemoveCleanupAsync)] = arguments =>
                {
                    Assert.True(Work.InTransaction);
                    var ids = (IReadOnlyCollection<Guid>)arguments[0]!;
                    Pending.RemoveAll(row => ids.Contains(row.Id));
                    return Task.CompletedTask;
                },
            });
            var releases = new AssistantFileReleaseIssuer(InterfaceStub.Of<IAssistantDurableRepository>(new()),
                InterfaceStub.Of<IAssistantAttachmentRepository>(new()), this, new FakeTenantContext { TenantId = Notice.TenantId }, Clock);
            Service = new AssistantRetentionService(null!, repository, null!, this, releases, Work, Clock, Log);
        }

        internal AssistantRetentionService Service { get; }
        internal DeleteReleasedAssistantFiles Notice { get; } = new(Guid.CreateVersion7());
        internal List<AssistantFileCleanupRow> Pending { get; }
        internal List<string> Attempts { get; } = [];
        internal int Requests { get; private set; }
        internal Func<string, CancellationToken, Task>? OnDelete { get; set; }
        internal FakeUnitOfWork Work { get; } = new();
        internal FakeTimeProvider Clock { get; } = new();
        internal FakeLogger<AssistantRetentionService> Log { get; } = new();

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            Attempts.Add(storageKey);
            return OnDelete?.Invoke(storageKey, cancellationToken) ?? Task.CompletedTask;
        }

        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage
        {
            Assert.True(Work.InTransaction);
            Assert.Equal((object)Notice, message);
            Requests++;
            return Task.CompletedTask;
        }

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage =>
            throw new NotSupportedException();
    }
}
