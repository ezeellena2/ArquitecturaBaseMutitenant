using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Decide la ruta y guarda el encargo en la transacción del negocio. En el corte completo,
/// una ruta antigua o un contrato desconocido deben abortar la escritura antes de confirmar.
/// </summary>
internal sealed class DispatchMessageQueue(
    ApplicationDbContext dbContext,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    QueuedMessageCatalog catalog,
    WolverineMessageQueue? legacyQueue = null) : IMessageQueue
{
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
                await Legacy.SendAsync(files with { FileIds = legacy }, delay);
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
        await Legacy.SendAsync(message, delay);
    }

    private WolverineMessageQueue Legacy => legacyQueue
        ?? throw new InvalidOperationException("Queue route requires legacy delivery. Check the catalog and restart with FileDispatch:DrainLegacy=true.");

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
}

/// <summary>
/// Marcador pasivo registrado cuando no hay conexión (<c>GetDocument.Insider</c> o sin cadena de conexión)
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
