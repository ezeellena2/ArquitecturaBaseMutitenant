using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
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
/// <see cref="INotificationSource"/> con el alcance de quien mira, calculado una sola vez por pedido, y guarda solo cuáles
/// abrió cada cuenta. Una fuente que falla, o que entrega un aviso fuera del contrato, queda afuera sin tumbar a las demás.
/// </summary>
internal sealed class NotificationService(NotificationListBuilder builder, INotificationReadReader reads,
    INotificationReadRepository readWrites, IPermissionService permissions, IPlatformPermissionService platformPermissions,
    ICurrentUser currentUser, ILiveNoticeOutbox liveNotices, IUnitOfWork unitOfWork, TimeProvider timeProvider, ILogger<NotificationService> logger)
    : INotificationService
{
    internal const int CleanupBatchSize = 1000;

    public Task<Result<NotificationListResponse>> ListAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<NotificationListResponse>(logger, timeProvider, "ListNotifications", async () =>
        {
            if (await ContextAsync(cancellationToken) is not { } context) return AccessErrors.Wrong;
            var (visible, missing) = await builder.ListAsync(context, logger, cancellationToken);
            var read = visible.Length == 0 ? [] : (await reads.ListReadIdsAsync(context.UserId,
                [.. visible.Select(item => item.Id)], cancellationToken)).ToHashSet(StringComparer.Ordinal);
            NotificationItem[] items = [.. visible.Select(item => item with { Read = read.Contains(item.Id) })];
            return new NotificationListResponse(items, items.Count(item => !item.Read)) { Missing = missing };
        });

    public Task<Result> MarkReadAsync(string id, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "MarkNotificationRead", async () =>
        {
            if (await ContextAsync(cancellationToken) is not { } context) return AccessErrors.Wrong;
            // Un id que no es de un aviso visible de quien mira se ignora: no se guarda ni se distingue en la respuesta.
            if (string.IsNullOrWhiteSpace(id) || id.Length > TextLimits.NotificationId
                || !(await builder.ListAsync(context, logger, cancellationToken)).Items.Any(item => item.Id == id)) return Result.Success();
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    if (!await reads.ExistsAsync(context.UserId, id, ct))
                    {
                        var mark = NotificationRead.Mark(context.UserId, id, timeProvider.GetUtcNow().UtcDateTime);
                        readWrites.Add(mark);
                        liveNotices.Add(LiveNoticeAddress.User(context.UserId), new LiveNotice(LiveNoticeKind.Account, mark.Id));
                    }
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
            unitOfWork.ExecuteInTransactionAsync(async ct => Result.Success(await readWrites.DeleteExpiredAsync(
                timeProvider.GetUtcNow().UtcDateTime.AddDays(-NotificationRead.RetentionDays), CleanupBatchSize, ct)),
                CommitPolicy.OnSuccess, cancellationToken));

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
