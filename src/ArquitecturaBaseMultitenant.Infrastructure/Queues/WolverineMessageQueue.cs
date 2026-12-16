using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.Runtime;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Implementación transaccional de <see cref="IMessageQueue"/> alistada en el <see cref="ApplicationDbContext"/> y la
/// transacción activa de <see cref="UnitOfWork"/> (ADR 0076 §3). Cada <c>TransactionId</c> usa su propio
/// <see cref="DbContextOutbox"/> para que un rollback descarte tanto la fila como cualquier sobre pendiente en memoria,
/// y el despacho posterior al commit corre en <see cref="IAfterCommit"/> con un token propio con plazo. Un mensaje exige
/// coincidencia exacta con el alcance activo (<c>TenantId</c> de esa organización, o <c>null</c> solo en Plataforma),
/// salvo las definiciones con <see cref="Application.Models.Messaging.QueuedMessageDefinition.AllowsSystemRouting"/>
/// encoladas desde una ingesta de sistema sin usuario ni alcance activo.
/// </summary>
internal sealed class WolverineMessageQueue(
    ApplicationDbContext dbContext,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    QueuedMessageCatalog catalog,
    IAfterCommit afterCommit,
    IWolverineRuntime runtime,
    IOptions<QueueOptions> options) : IMessageQueue
{
    private Guid? _enrolledTransactionId;
    private DbContextOutbox? _activeOutbox;

    internal bool SuppressPostCommitFlushForTesting { get; set; }

    public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage =>
        SendAsync(message, TimeSpan.Zero, cancellationToken);

    public async Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureSameOrganization(message);

        if (message is DeleteStoredFiles files)
        {
            // El mismo commit libera el lote, fija la ruta y guarda cada encargo en un solo transporte.
            // Al revertir puede quedar un lote mixto con rescates que aún pertenecen a RabbitMQ.
            dbContext.RequireTransaction();
            var ids = files.FileIds.Distinct().ToArray();
            if (ids.Length == 0) return;
            var legacy = await dbContext.Database.SqlQuery<Guid>($"""
                SELECT unnest(messaging.route_files({ids}, {files.TenantId}::uuid, {delay})) AS "Value"
                """).ToArrayAsync(cancellationToken);
            if (legacy.Length != 0)
                await SendToWolverineAsync(files with { FileIds = legacy }, delay);
            return;
        }

        // La ruta se decide en la misma transacción incluso en una API sin consumidores.
        // Un error al escribir el outbox aborta el cambio de negocio. Nunca probar el otro transporte.
        if (catalog.TryGet(message.GetType(), out var definition))
        {
            dbContext.RequireTransaction();
            var body = JsonSerializer.SerializeToUtf8Bytes(message, definition.MessageType);
            var routed = await dbContext.Database.SqlQuery<bool>($"""
                SELECT messaging.route_message({definition.Queue}, {definition.Identity}, {message.TenantId}::uuid,
                    {body}, {delay}) AS "Value"
                """).SingleAsync(cancellationToken);
            if (routed) return;
        }
        await SendToWolverineAsync(message, delay);
    }

    private async Task SendToWolverineAsync<TMessage>(TMessage message, TimeSpan delay)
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

    private void EnsureSameOrganization(IQueuedMessage message)
    {
        var isCataloged = catalog.TryGet(message.GetType(), out var definition);
        if (isCataloged && definition.RunsAsPlatform)
        {
            if (message.TenantId is not null)
            {
                throw new InvalidOperationException(
                    $"Queued message '{definition.Identity}' declared RunsAsPlatform and must have a null TenantId.");
            }

            return;
        }

        if (message.TenantId == tenantContext.TenantId)
        {
            return;
        }

        if (tenantContext.TenantId is null
            && currentUser.Access is null
            && message.TenantId is not null
            && isCataloged
            && definition.AllowsSystemRouting)
        {
            return;
        }

        throw new InvalidOperationException(
            "A queued message must match the active scope (TenantId of the current organization, or null in Platform): enter it with ITenantScope.Enter after authorizing.");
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

/// <summary>
/// Marcador pasivo registrado únicamente cuando Wolverine no corre (<c>GetDocument.Insider</c> o sin cadena de conexión)
/// para conservar la validación del contenedor de DI al exportar contratos.
/// </summary>
internal sealed class DisabledMessageQueue : IMessageQueue
{
    public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage =>
        throw new InvalidOperationException("IMessageQueue is not available without a configured database connection.");

    public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage =>
        throw new InvalidOperationException("IMessageQueue is not available without a configured database connection.");
}
