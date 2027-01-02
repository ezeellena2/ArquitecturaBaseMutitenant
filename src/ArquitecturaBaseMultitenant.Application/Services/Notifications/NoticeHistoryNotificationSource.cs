using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Suma a la campana las novedades más nuevas de la organización y del período de ahora. Solo Empresa tiene historial.</summary>
internal sealed class NoticeHistoryNotificationSource(NoticeHistoryBuilder history, ILogger<NoticeHistoryNotificationSource> logger)
    : INotificationSource
{
    public string Area => "history";

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Access != Access.Business) return [];
        context.ConfirmAccess();
        var page = await history.ListAsync(context.UserId, new ListNoticeEntriesRequest { Limit = NotificationListResponse.Limit },
            logger, cancellationToken);
        context.AddMissing(page.Missing);
        return [.. page.Items.Select(entry => new NotificationItem(entry.Id, entry.Kind,
            new Dictionary<string, string> { ["subject"] = entry.Subject, ["label"] = entry.Label }, entry.OccurredAtUtc,
            entry.Link ?? ReturnUrls.NoticesPath, entry.Read)
        {
            Text = entry.Text,
            Group = NotificationItem.News,
        })];
    }
}
