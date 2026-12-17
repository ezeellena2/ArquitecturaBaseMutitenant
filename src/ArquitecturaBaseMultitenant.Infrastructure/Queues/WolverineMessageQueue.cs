using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.Options;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.Runtime;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Adaptador de reversión y drenaje. Solo se registra en las copias que inician Wolverine.</summary>
internal sealed class WolverineMessageQueue(
    ApplicationDbContext dbContext,
    IAfterCommit afterCommit,
    IWolverineRuntime runtime,
    IOptions<QueueOptions> options)
{
    private Guid? _enrolledTransactionId;
    private DbContextOutbox? _activeOutbox;

    internal bool SuppressPostCommitFlushForTesting { get; set; }

    internal async Task SendAsync<TMessage>(TMessage message, TimeSpan delay)
        where TMessage : class, IQueuedMessage
    {
        var outbox = EnsureEnrolled();
        if (delay == TimeSpan.Zero)
        {
            await outbox.SendAsync(message);
            return;
        }

        await outbox.SendAsync(message, new DeliveryOptions { ScheduleDelay = delay });
    }

    private DbContextOutbox EnsureEnrolled()
    {
        var currentTransaction = dbContext.Database.CurrentTransaction
            ?? throw new InvalidOperationException(
                "IMessageQueue.SendAsync requires an active UnitOfWork transaction.");

        if (_activeOutbox is not null && _enrolledTransactionId == currentTransaction.TransactionId)
        {
            return _activeOutbox;
        }

        var outbox = new DbContextOutbox(runtime, []);
        outbox.Enroll(dbContext);
        _activeOutbox = outbox;
        _enrolledTransactionId = currentTransaction.TransactionId;

        var transactionId = currentTransaction.TransactionId;
        var flushTimeout = TimeSpan.FromSeconds(options.Value.PostCommitFlushTimeoutSeconds);

        afterCommit.Add(async _ =>
        {
            if (_enrolledTransactionId == transactionId)
            {
                _activeOutbox = null;
                _enrolledTransactionId = null;
            }

            if (SuppressPostCommitFlushForTesting)
            {
                return;
            }

            using var flushCts = new CancellationTokenSource(flushTimeout);
            await outbox.FlushOutgoingMessagesAsync().WaitAsync(flushCts.Token);
        });

        return outbox;
    }
}
