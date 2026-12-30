using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo los participantes ven novedades. La lectura de la campana nunca confirma la conversación.</summary>
internal sealed class HelpdeskNotificationSource(HelpdeskAccessGuard access, IHelpdeskNoticeReader reader) : INotificationSource
{
    private const string Kind = "helpdeskUpdates";
    public string Area => Kind;
    public ResourceManager Texts => HelpdeskTexts.ResourceManager;

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Access != Access.Business || !context.Can(Permissions.Helpdesk.Request)) return [];
        var actor = await access.CheckRequesterAsync(cancellationToken);
        if (actor.IsFailure || actor.Value.UserId != context.UserId) return [];
        context.ConfirmAccess();
        var rows = await reader.ListUnseenAsync(actor.Value, NotificationListResponse.Limit, cancellationToken);
        if (rows.Count == 0) return [];
        var current = await access.CheckRequesterAsync(cancellationToken);
        if (current.IsFailure || !current.Value.SamePeriod(actor.Value)) return [];

        return [.. rows.OrderByDescending(row => row.Revision)
            .DistinctBy(row => (row.RequestId, row.Episode))
            .Select(row => new NotificationItem(
                FormattableString.Invariant($"{Kind}:{row.RequestId:N}:{row.Episode:N}:{row.Revision}"),
                Kind, new Dictionary<string, string>(), row.OccurredAtUtc, ReturnUrls.Request(row.RequestId), Read: false))];
    }
}
