using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Home;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>«Para resolver» de WhatsApp (ADR 0040): los números sin medio de pago, para quien administra WhatsApp con el módulo prendido.</summary>
internal sealed class WhatsAppNumberPendingItems(IWhatsAppChannelReader numbers, IFeatureService features, IPermissionService permissions,
    TimeProvider clock) : IPendingGroupSource
{
    public const string Area = "whatsapp";
    public const string ReconnectRequired = "numberReconnectRequired";
    public const string Restricted = "numberRestricted";
    public const string PaymentMissing = "numberPaymentMissing";

    private static readonly string[] OrderedKinds = [ReconnectRequired, Restricted, PaymentMissing];

    public async Task<IReadOnlyList<PendingGroup>> ListGroupsAsync(PendingItemContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!await CanAccessAsync(context, cancellationToken)) return [];
        var rows = await numbers.ListOrganizationPendingAsync(clock.GetUtcNow().UtcDateTime, cancellationToken);
        if (rows.Count == 0) return [];
        var grouped = rows.ToLookup(row => KindOf(row.Status), StringComparer.Ordinal);
        return
        [
            .. OrderedKinds
                .Where(grouped.Contains)
                .Select(kind =>
                {
                    var all = grouped[kind].ToArray();
                    return new PendingGroup(Area, kind, all.Length, [.. all.Take(PendingGroup.PreviewLimit).Select(Item)]);
                })
        ];
    }

    public async Task<IReadOnlyList<PendingGroup>> RevalidateGroupsAsync(IReadOnlyList<PendingGroup> groups, PendingItemContext context,
        CancellationToken cancellationToken) =>
        await CanAccessAsync(context, cancellationToken)
            ? groups.Where(group => group.Area == Area && group.CompanyId is null && OrderedKinds.Contains(group.Kind, StringComparer.Ordinal)).ToArray()
            : [];

    public async Task<bool> CanResolveAsync(PendingItem item, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Area == Area && item.CompanyId is null && OrderedKinds.Contains(item.Kind, StringComparer.Ordinal)
            && await features.IsEnabledAsync(WhatsAppFeature.Key, cancellationToken)
            && await permissions.HasPermissionAsync(userId, Permissions.WhatsApp.Manage, cancellationToken);
    }

    public async Task<IReadOnlyList<PendingItem>> ListAsync(PendingItemContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!await CanAccessAsync(context, cancellationToken)) return [];
        var rows = await numbers.ListOrganizationPendingAsync(clock.GetUtcNow().UtcDateTime, cancellationToken);
        return [.. rows.Select(Item)];
    }

    private async Task<bool> CanAccessAsync(PendingItemContext context, CancellationToken cancellationToken) =>
        context.Can(Permissions.WhatsApp.Manage) && await features.IsEnabledAsync(WhatsAppFeature.Key, cancellationToken);

    private static PendingItem Item(WhatsAppNumberPendingRow row) =>
        new(Area, KindOf(row.Status), row.DisplayNumber, Urgent: true, row.SinceUtc,
            DueAtUtc: row.Status == WhatsAppNumberStatus.Restricted && !row.IsPermanentlyRestricted ? row.RestrictedUntilUtc : null,
            row.Id);

    private static string KindOf(WhatsAppNumberStatus status) => status switch
    {
        WhatsAppNumberStatus.ReconnectRequired => ReconnectRequired,
        WhatsAppNumberStatus.Restricted => Restricted,
        _ => PaymentMissing,
    };
}
