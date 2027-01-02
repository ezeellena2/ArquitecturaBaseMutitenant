using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>
/// La campana (base de la 12), en los tres accesos. Arma los avisos al leer: junta lo que aporta cada
/// <see cref="INotificationSource"/> con el alcance de quien mira, calculado una sola vez por pedido, y guarda cuáles
/// abrió cada cuenta. Una fuente que falla, o que entrega un aviso fuera del contrato, queda afuera sin tumbar a las demás.
/// </summary>
internal sealed class NotificationService(NotificationListBuilder builder, NoticeHistoryBuilder history, INotificationReadReader reads,
    NotificationReadWriter writer, IPermissionService permissions, IPlatformPermissionService platformPermissions,
    ICurrentUser currentUser, IUnitOfWork unitOfWork, TimeProvider timeProvider, ILogger<NotificationService> logger)
    : INotificationService
{
    internal const int CleanupBatchSize = 1000;

    public Task<Result<NotificationListResponse>> ListAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<NotificationListResponse>(logger, timeProvider, "ListNotifications", async () =>
        {
            if (await ContextAsync(cancellationToken) is not { } context) return AccessErrors.Wrong;
            var (visible, missing) = await builder.ListAsync(context, logger, cancellationToken);
            string[] attention = [.. visible.Where(item => item.Group != NotificationItem.News).Select(item => item.Id)];
            var read = await reads.ListReadsAsync(context.UserId, attention, cancellationToken);
            // Un aviso agrupado conserva su id: está leído si no pasó nada después de abrirlo.
            NotificationItem[] items = [.. visible.Select(item => item.Group == NotificationItem.News ? item
                : item with { Read = read.TryGetValue(item.Id, out var readAtUtc) && readAtUtc >= item.OccurredAtUtc })];
            return new NotificationListResponse(items, items.Count(item => !item.Read)) { Missing = missing };
        });

    public Task<Result> MarkReadAsync(string id, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "MarkNotificationRead", async () =>
        {
            if (await ContextAsync(cancellationToken) is not { } context) return AccessErrors.Wrong;
            // Un id que no es de un aviso visible de quien mira se ignora: no se guarda ni se distingue en la respuesta.
            if (string.IsNullOrWhiteSpace(id) || id.Length > TextLimits.NotificationId) return Result.Success();
            // Una novedad se busca por su fila y su período: así también se marca una que ya no entra en los 50.
            if (context.Access == Access.Business && history.IsEntry(id)) return await MarkEntryAsync(context.UserId, id, cancellationToken);
            if ((await builder.ListAsync(context, logger, cancellationToken)).Items.FirstOrDefault(item => item.Id == id) is not { } visible)
                return Result.Success();
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    await writer.MarkAsync(context.UserId, visible, ct);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, cancellationToken);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == UniqueKeys.NotificationRead)
            {
                // Otro pedido de la misma cuenta lo marcó a la vez: queda leído una sola vez.
                return Result.Success();
            }
        });

    public Task<Result<int>> CleanupExpiredReadsAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "CleanupNotificationReads", () =>
            unitOfWork.ExecuteInTransactionAsync(async ct => Result.Success(await writer.DeleteExpiredAsync(
                timeProvider.GetUtcNow().UtcDateTime.AddDays(-NotificationRead.RetentionDays), CleanupBatchSize, ct)),
                CommitPolicy.OnSuccess, cancellationToken));

    private async Task<Result> MarkEntryAsync(Guid userId, string id, CancellationToken cancellationToken)
    {
        if (await history.FindAsync(userId, id, cancellationToken) is not { Entry.Read: false } found) return Result.Success();
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await writer.ChangeEntryAsync(userId, found.PeriodId, found.EntryId, (entry, nowUtc) => entry.MarkRead(nowUtc), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken);
    }

    /// <summary>Quién mira y los permisos de su acceso, leídos una sola vez: cada fuente decide con ellos.</summary>
    private async Task<NotificationContext?> ContextAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId || userId == Guid.Empty) return null;
        return currentUser.Access switch
        {
            Access.Consumer => new NotificationContext(userId, Access.Consumer, []),
            Access.Business => await BusinessContextAsync(userId, cancellationToken),
            Access.Platform => new NotificationContext(userId, Access.Platform,
                await platformPermissions.GetPermissionsAsync(userId, cancellationToken)),
            _ => null,
        };
    }

    // Cada proyección cacheada se lee una vez (base de la 12): de ahí salen la vista de la organización y la de cada empresa.
    private async Task<NotificationContext> BusinessContextAsync(Guid userId, CancellationToken cancellationToken)
    {
        var granted = await permissions.GetBusinessPermissionsAsync(userId, cancellationToken);
        return new NotificationContext(userId, Access.Business, granted.Organization, granted.ByCompany);
    }
}
