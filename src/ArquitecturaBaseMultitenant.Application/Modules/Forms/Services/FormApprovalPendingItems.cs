using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Home;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Aporta a Inicio los formularios que esperan la decisión del miembro actual.</summary>
internal sealed class FormApprovalPendingItems(IFormApprovalReader reader, FormApprovalAccessGuard access, IFeatureService features)
    : IPendingGroupSource
{
    private const string Area = "forms";
    private const string Kind = "formApproval";

    public async Task<IReadOnlyList<PendingGroup>> ListGroupsAsync(PendingItemContext context, CancellationToken ct)
    {
        if (context.UserId == Guid.Empty || !context.Can(Permissions.Forms.ApprovalsDecide) || !await features.IsEnabledAsync(Area, ct)
            || await access.FindViewerAsync(context.UserId, canReadRecords: false, ct) is not { } viewer)
            return [];
        var page = await reader.ListHomePendingAsync(viewer, new FormApprovalPageRequest { PageSize = PendingGroup.PreviewLimit }, ct);
        if (page.Items.Count == 0) return [];
        var items = page.Items.Select(row => new PendingItem(Area, Kind, row.Name, Urgent: false,
            row.FirstRequestedAtUtc, DueAtUtc: null, row.DefinitionId)).ToArray();
        return [new PendingGroup(Area, Kind, page.TotalCount, items)];
    }

    public Task<IReadOnlyList<PendingGroup>> RevalidateGroupsAsync(IReadOnlyList<PendingGroup> groups, PendingItemContext context,
        CancellationToken ct) =>
        groups.Any(group => group.Area == Area && group.Kind == Kind) ? ListGroupsAsync(context, ct)
            : Task.FromResult<IReadOnlyList<PendingGroup>>([]);

    public async Task<IReadOnlyList<PendingItem>> ListAsync(PendingItemContext context, CancellationToken ct) =>
        (await ListGroupsAsync(context, ct)).SelectMany(group => group.Items).ToArray();

    public async Task<bool> CanResolveAsync(PendingItem item, Guid userId, CancellationToken ct) =>
        item is { Area: Area, Kind: Kind, TargetId: { } definitionId, CompanyId: null }
        && await features.IsEnabledAsync(Area, ct)
        && await access.FindViewerAsync(userId, canReadRecords: false, ct) is { } viewer
        && await reader.HasPendingAsync(definitionId, viewer, ct);
}
