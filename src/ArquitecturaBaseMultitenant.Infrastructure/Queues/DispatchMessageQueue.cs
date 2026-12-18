using System.Diagnostics;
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
    QueuedMessageCatalog catalog) : IMessageQueue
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
            dbContext.RequireTransaction();
            var ids = files.FileIds.Distinct().ToArray();
            if (ids.Length == 0) return;
            var legacy = await dbContext.Database.SqlQuery<Guid>($"""
                SELECT unnest(messaging.route_files({ids}, {files.TenantId}::uuid, {delay})) AS "Value"
                """).ToArrayAsync(cancellationToken);
            if (legacy.Length != 0)
                throw RouteUnavailable();
            return;
        }

        // La ruta se decide en la misma transacción incluso en una API sin consumidores.
        // Un error al escribir el outbox aborta el cambio de negocio. Nunca probar el otro transporte.
        var definition = catalog.GetRequired(message.GetType());
        dbContext.RequireTransaction();
        var body = Serialize(message, definition.MessageType);
        var routed = await dbContext.Database.SqlQuery<bool>($"""
            SELECT messaging.route_message({definition.Queue}, {definition.Identity}, {message.TenantId}::uuid,
                {body}, {delay}) AS "Value"
            """).SingleAsync(cancellationToken);
        if (!routed) throw RouteUnavailable();
    }

    // El contrato admite campos adicionales. Guardar solo el identificador W3C, nunca baggage ni datos HTTP.
    private static byte[] Serialize(IQueuedMessage message, Type type)
    {
        if (Activity.Current is not { IdFormat: ActivityIdFormat.W3C, Id: { Length: 55 } parent })
            return JsonSerializer.SerializeToUtf8Bytes(message, type);

        var document = JsonSerializer.SerializeToNode(message, type)!.AsObject();
        document["$traceparent"] = parent;
        return JsonSerializer.SerializeToUtf8Bytes(document);
    }

    internal static InvalidOperationException RouteUnavailable() =>
        new("RabbitMQ route is inactive. Check routes and drain historical work with version 73e27ddeb.");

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
