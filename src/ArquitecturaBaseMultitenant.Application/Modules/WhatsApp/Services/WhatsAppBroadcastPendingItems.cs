using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Home;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>«Para resolver» de WhatsApp (ADR 0040): las difusiones en pausa, para quien administra difusiones con el módulo prendido.</summary>
internal sealed class WhatsAppBroadcastPendingItems(IWhatsAppBroadcastReader broadcasts, IFeatureService features,
    IPermissionService permissions, TimeProvider clock) : IPendingGroupSource
{
    public const string Area = "whatsapp";
    public const string BroadcastPaused = "broadcastPaused";

    public async Task<IReadOnlyList<PendingGroup>> ListGroupsAsync(PendingItemContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!await CanAccessAsync(context, cancellationToken)) return [];
        var total = await broadcasts.CountPausedAsync(cancellationToken);
        if (total == 0) return [];
        var page = await broadcasts.ListAsync(new WhatsAppBroadcastListRequest
        {
            Status = WhatsAppBroadcastStatus.Paused,
            Page = 1,
            PageSize = PendingGroup.PreviewLimit,
        }, cancellationToken);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return [new PendingGroup(Area, BroadcastPaused, total, [.. page.Items.Select(item => Item(item, nowUtc))])];
    }

    public async Task<IReadOnlyList<PendingGroup>> RevalidateGroupsAsync(IReadOnlyList<PendingGroup> groups, PendingItemContext context,
        CancellationToken cancellationToken) =>
        await CanAccessAsync(context, cancellationToken)
            ? groups.Where(group => group.Area == Area && group.Kind == BroadcastPaused && group.CompanyId is null).ToArray()
            : [];

    public async Task<bool> CanResolveAsync(PendingItem item, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Area == Area && item.Kind == BroadcastPaused && item.CompanyId is null
            && await features.IsEnabledAsync(WhatsAppFeature.Key, cancellationToken)
            && await permissions.HasPermissionAsync(userId, Permissions.WhatsApp.Broadcasts, cancellationToken);
    }

    public async Task<IReadOnlyList<PendingItem>> ListAsync(PendingItemContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!await CanAccessAsync(context, cancellationToken)) return [];
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var items = new List<PendingItem>();
        var pageNumber = 1;
        while (true)
        {
            var page = await broadcasts.ListAsync(new WhatsAppBroadcastListRequest
            {
                Status = WhatsAppBroadcastStatus.Paused,
                Page = pageNumber,
                PageSize = PagedRequest.MaxPageSize,
            }, cancellationToken);
            items.AddRange(page.Items.Select(item => Item(item, nowUtc)));
            if (page.Items.Count == 0 || items.Count >= page.TotalCount) break;
            pageNumber++;
        }
        return items;
    }

    private async Task<bool> CanAccessAsync(PendingItemContext context, CancellationToken cancellationToken) =>
        context.Can(Permissions.WhatsApp.Broadcasts) && await features.IsEnabledAsync(WhatsAppFeature.Key, cancellationToken);

    private static PendingItem Item(WhatsAppBroadcastResponse broadcast, DateTime nowUtc) =>
        new(Area, BroadcastPaused, broadcast.Name, Urgent: false,
            broadcast.Pause?.PausedAtUtc ?? broadcast.ScheduledAtUtc ?? nowUtc,
            DueAtUtc: null, broadcast.Id);
}
