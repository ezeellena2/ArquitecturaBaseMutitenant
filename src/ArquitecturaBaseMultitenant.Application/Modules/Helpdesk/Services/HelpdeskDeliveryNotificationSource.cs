using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>La campana de Plataforma avisa al superar la hora sin entrega, sin abrir el pedido ni revelar su contenido.</summary>
internal sealed class HelpdeskDeliveryNotificationSource(PlatformHelpdeskAccessGuard access, IPlatformHelpdeskReader inbox,
    TimeProvider clock) : INotificationSource
{
    public const string Kind = "helpdeskDeliveryDelayed";
    private static readonly TimeSpan Delay = TimeSpan.FromHours(1);
    public string Area => Kind;
    public ResourceManager Texts => HelpdeskTexts.ResourceManager;

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Access != Access.Platform || !context.Can(PlatformPermissions.Helpdesk.Read)) return [];
        var actor = await access.CheckAsync(cancellationToken);
        if (actor.IsFailure || actor.Value != context.UserId) return [];
        context.ConfirmAccess();
        var rows = await inbox.ListDelayedAsync(clock.GetUtcNow().UtcDateTime - Delay, NotificationListResponse.Limit, cancellationToken);
        if (rows.Count == 0) return [];
        var current = await access.CheckAsync(cancellationToken);
        if (current.IsFailure || current.Value != context.UserId) return [];
        return [.. rows.Select(row => new NotificationItem($"{Kind}:{row.Id:N}", Kind, new Dictionary<string, string>(),
            row.CreatedAtUtc + Delay, ReturnUrls.PlatformRequest(row.Id), Read: false))];
    }
}
