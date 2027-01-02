using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma la lista de formularios de quien diseña (E15, B10): con <c>formrecords.read</c>, con la cantidad y la última respuesta de
/// cada uno; sin ese permiso, como en la E14 (79). El ciclo de vida (E17, B12): los envíos abiertos de una publicada o dada de baja,
/// para el motivo de «Borrar», y el retiro de WhatsApp de una dada de baja, con una sola pregunta al canal por página.
/// </summary>
internal sealed class FormListBuilder(IFormReader reader, IFormFolderReader folderReader, IPermissionService permissions, ICurrentUser user,
    FormRetirementBuilder retirement, IStructuredFormChannel formChannel, FormApprovalAccessGuard approvals, FormIconAvailability icons)
{
    public async Task<Result<PagedResult<FormSummaryResponse>>> BuildAsync(ListFormsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var canReadRecords = await CanReadRecordsAsync(ct);
        var sort = SortDescriptor.Parse(request.Sort);
        var viewer = await ApprovalViewerAsync(canReadRecords, ct);
        if (viewer is null && RequiresApprovalPermission(request.Status == FormStatusFilter.PendingApproval, sort))
            return FormApprovalAccessGuard.Forbidden;
        var effective = request with
        {
            ApprovalViewer = viewer,
            Sort = !canReadRecords && FormListSortFields.IsRecordSort(sort) ? null : request.Sort,
        };

        // Sin formrecords.read la lista sigue como en la E14 (79): sin la cantidad ni la última respuesta, y un orden por respuestas
        // vuelve al de siempre, como «Lo usan» en los catálogos, para que el orden tampoco deje ver los conteos.
        var page = await reader.ListAsync(effective, ct);
        var withChannel = await WithChannelAsync(canReadRecords ? page : page.Map(form => form with { RecordCount = null, LastRecord = null }), ct);
        if (withChannel.Items.Count == 0) return withChannel;
        var badges = await folderReader.ListFormBadgesAsync([.. withChannel.Items.Select(form => form.Id)], FormFolderLimits.MaxRowFolderBadges, ct);
        var canEditIcons = icons.EditingEnabled && user.IntegrationCredentialId is null && user.UserId is { } me
            && await permissions.HasPermissionAsync(me, Permissions.Forms.Manage, ct);
        return withChannel.Map(form =>
        {
            var summary = badges.GetValueOrDefault(form.Id);
            return form with
            {
                IconEditingEnabled = canEditIcons && form.DeactivatedAtUtc is null,
                Folders = summary?.Badges ?? form.Folders,
                FolderCount = summary?.TotalCount ?? form.FolderCount,
            };
        });
    }

    public async Task<Result<PagedResult<FormOverviewResponse>>> BuildOverviewAsync(ListFormOverviewRequest request, CancellationToken ct)
    {
        var viewer = await ApprovalViewerAsync(canReadRecords: true, ct);
        if (viewer is null && RequiresApprovalPermission(request.Status == FormOverviewStatusFilter.PendingApproval,
                SortDescriptor.Parse(request.Sort)))
            return FormApprovalAccessGuard.Forbidden;
        var page = await reader.ListOverviewAsync(request with { ApprovalViewer = viewer }, ct);
        var connected = await HasConnectedNumberAsync(ct);
        var badges = page.Items.Count == 0 ? null
            : await folderReader.ListFormBadgesAsync([.. page.Items.Select(form => form.Id)], FormFolderLimits.MaxRowFolderBadges, ct);
        return page.Map(form =>
        {
            var summary = badges?.GetValueOrDefault(form.Id);
            return form with
            {
                WhatsAppConnected = connected,
                Folders = summary?.Badges ?? [],
                FolderCount = summary?.TotalCount ?? 0,
            };
        });
    }

    private async Task<FormApprovalViewer?> ApprovalViewerAsync(bool canReadRecords, CancellationToken ct) =>
        user.UserId is { } id && await permissions.HasPermissionAsync(id, Permissions.Forms.ApprovalsDecide, ct)
            ? await approvals.FindViewerAsync(id, canReadRecords, ct)
            : null;

    private static bool RequiresApprovalPermission(bool pending, SortDescriptor? sort) => pending
        || string.Equals(sort?.Field, FormListSortFields.Pending, StringComparison.OrdinalIgnoreCase);

    // Un borrador nunca se mandó: openSends queda null. El retiro, solo en una dada de baja; sin un Flow, null.
    private async Task<PagedResult<FormSummaryResponse>> WithChannelAsync(PagedResult<FormSummaryResponse> page, CancellationToken ct)
    {
        Guid[] published = [.. page.Items.Where(form => form.ActiveVersionNumber is not null).Select(form => form.Id)];
        var channel = await retirement.DescribeAsync(published, ct);
        var connected = await HasConnectedNumberAsync(ct);
        return page.Map(form =>
        {
            if (form.ActiveVersionNumber is null) return form with { WhatsAppConnected = connected };
            var state = channel.GetValueOrDefault(form.Id);
            return form with
            {
                OpenSends = state?.OpenSends ?? 0,
                Retirement = form.DeactivatedAtUtc is null ? null : state?.Retirement,
                WhatsAppConnected = connected,
            };
        });
    }

    private async Task<bool> HasConnectedNumberAsync(CancellationToken ct) =>
        formChannel.IsAvailable && await formChannel.HasConnectedNumberAsync(ct);

    private Task<bool> CanReadRecordsAsync(CancellationToken ct) => user.UserId is { } me
        ? permissions.HasPermissionAsync(me, Permissions.Forms.RecordsRead, ct)
        : Task.FromResult(false);
}
