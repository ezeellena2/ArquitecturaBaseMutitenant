using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Services.Legal;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Legal;

/// <summary>El aviso de una baja: qué hace si llega antes de hora y cómo se vuelven a dejar los que faltan, de a páginas.</summary>
public sealed class AccountDeletionTriggerServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Con un reloj corrido llega antes de hora: no cumple nada ni se da por hecho, y lo repite la cola. No deja otro, que saldría con el mismo
    /// reloj y se repetiría sin pausa. En hora, cumple la parte que le toca.
    /// </summary>
    [Theory]
    [InlineData(AccountDeletionStage.Account, 5, null)]
    [InlineData(AccountDeletionStage.RetainedCopies, 5, null)]
    [InlineData(AccountDeletionStage.Account, 0, "DeleteAccountAsync")]
    [InlineData(AccountDeletionStage.RetainedCopies, -3600, "ReplaceRetainedCopiesAsync")]
    public async Task A_notice_that_arrives_before_its_time_is_left_to_the_retries_of_the_queue(AccountDeletionStage stage, int secondsAhead, string? runs)
    {
        var world = new World([], []);
        var notice = new ProcessAccountDeletion(stage, Guid.CreateVersion7(), Now.AddSeconds(secondsAhead));

        var consumed = world.Service.ConsumeAsync(notice, TestContext.Current.CancellationToken);
        if (runs is null) await Assert.ThrowsAsync<InvalidOperationException>(() => consumed);
        else Assert.True((await consumed).IsSuccess);

        (string, Guid)[] expected = runs is null ? [] : [(runs, notice.SubjectId)];
        Assert.Equal(expected, world.Runs);
        Assert.Empty(world.Sent);
    }

    /// <summary>
    /// Un día de intentos no alcanzó, por ejemplo con la cola en pausa: la baja sigue en pie, así que queda otro aviso. Nunca para antes de su
    /// fecha, aunque el reloj esté corrido por más de un día.
    /// </summary>
    [Theory]
    [InlineData(-24, 1)]
    [InlineData(48, 48)]
    public async Task Running_out_of_attempts_leaves_another_notice(int dueInHours, int nextInHours)
    {
        var world = new World([], []);
        var exhausted = new ProcessAccountDeletion(AccountDeletionStage.Account, Guid.CreateVersion7(), Now.AddHours(dueInHours));

        await world.Service.GiveUpAsync(exhausted, TestContext.Current.CancellationToken);

        Assert.Equal(exhausted with { DueUtc = Now.AddHours(nextInHours) }, Assert.Single(world.Sent).Message);
        Assert.Empty(world.Runs);
    }

    /// <summary>
    /// Cada página deja sus avisos y dice desde dónde sigue la próxima. Una baja que alguien tomó vuelve cuando vence su reserva, y una copia
    /// que falló, en su próximo intento. Varias copias de la misma persona para la misma hora dejan un solo aviso.
    /// </summary>
    [Fact]
    public async Task Pending_notices_are_left_again_page_by_page_for_the_time_each_one_is_due()
    {
        var accounts = Enumerable.Range(0, AccountDeletionTriggerService.PageSize)
            .Select(index => new ScheduledAccountDeletionRow(Guid.CreateVersion7(), Now.AddDays(-1), index == 0 ? Now.AddMinutes(15) : null)).ToArray();
        var person = Guid.CreateVersion7();
        PendingConsumerRetentionRow[] copies =
        [
            new(Guid.CreateVersion7(), person, Now.AddDays(1), null),
            new(Guid.CreateVersion7(), person, Now.AddDays(1), null),
            new(Guid.CreateVersion7(), person, Now.AddDays(-1), Now.AddHours(1)),
        ];
        var world = new World(accounts, copies);

        var page = await world.Service.RequestPendingAsync(AccountDeletionStage.Account, after: null, TestContext.Current.CancellationToken);
        var retained = await world.Service.RequestPendingAsync(AccountDeletionStage.RetainedCopies, after: null, TestContext.Current.CancellationToken);

        Assert.Equal(new RetentionCursor(accounts[^1].ScheduledForUtc, accounts[^1].UserId), page.Value);
        Assert.Null(retained.Value);
        Assert.Equal(accounts.Length + 2, world.Sent.Count);
        Assert.Equal(Now.AddMinutes(15), world.Sent[0].Message.DueUtc);
        Assert.All(world.Sent[1..accounts.Length], sent => Assert.Equal((Now.AddDays(-1), TimeSpan.Zero), (sent.Message.DueUtc, sent.Delay)));
        Assert.Equal([Now.AddDays(1), Now.AddHours(1)], world.Sent[accounts.Length..].Select(sent => sent.Message.DueUtc));
    }

    private sealed class World : IMessageQueue
    {
        internal World(IReadOnlyList<ScheduledAccountDeletionRow> accounts, IReadOnlyList<PendingConsumerRetentionRow> copies)
        {
            var runner = InterfaceStub.Of<IAccountDeletionRunner>(new()
            {
                [nameof(IAccountDeletionRunner.DeleteAccountAsync)] = arguments => Ran(nameof(IAccountDeletionRunner.DeleteAccountAsync), arguments),
                [nameof(IAccountDeletionRunner.ReplaceRetainedCopiesAsync)] =
                    arguments => Ran(nameof(IAccountDeletionRunner.ReplaceRetainedCopiesAsync), arguments),
            });
            var deletions = InterfaceStub.Of<IAccountDeletionRepository>(new()
            {
                [nameof(IAccountDeletionRepository.ListScheduledAsync)] = _ => Task.FromResult(accounts),
            });
            var retentions = InterfaceStub.Of<IConsumerDataRetentionReader>(new()
            {
                [nameof(IConsumerDataRetentionReader.ListPendingAsync)] = _ => Task.FromResult(copies),
            });
            Service = new AccountDeletionTriggerService(runner, deletions, retentions, this, new FakeUnitOfWork(),
                new FakeTimeProvider(new DateTimeOffset(Now)), NullLogger<AccountDeletionTriggerService>.Instance);
        }

        internal AccountDeletionTriggerService Service { get; }
        internal List<(string Step, Guid SubjectId)> Runs { get; } = [];
        internal List<(ProcessAccountDeletion Message, TimeSpan Delay)> Sent { get; } = [];

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage =>
            SendAsync(message, TimeSpan.Zero, cancellationToken);

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage
        {
            Sent.Add((Assert.IsType<ProcessAccountDeletion>(message), delay));
            return Task.CompletedTask;
        }

        private Task Ran(string step, object?[] arguments)
        {
            Runs.Add((step, (Guid)arguments[0]!));
            return Task.CompletedTask;
        }
    }
}
