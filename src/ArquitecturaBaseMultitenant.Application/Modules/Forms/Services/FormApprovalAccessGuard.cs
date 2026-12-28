using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormApprovalAccessGuard(FormActionRoleGuard roles, IPermissionService permissions)
{
    internal static readonly Error Forbidden = Error.Forbidden("Http.Forbidden", "You do not have permission to view approvals.");

    internal async Task<bool> CanDecideAsync(FormApprovalTask task, FormRecord record, Guid userId, CancellationToken ct) =>
        await roles.ApprovalRolesAsync(userId, ct) is { } held && held.Contains(task.RoleId)
        && !await roles.ExcludesAsync(task, record, userId, ct);

    internal async Task<FormApprovalViewer?> FindViewerAsync(Guid? userId, CancellationToken ct)
    {
        if (userId is not { } id || !await permissions.HasPermissionAsync(id, Permissions.Forms.ApprovalsDecide, ct))
            return null;
        return await FindViewerAsync(id, await permissions.HasPermissionAsync(id, Permissions.Forms.RecordsRead, ct), ct);
    }

    internal async Task<FormApprovalViewer?> FindViewerAsync(Guid userId, bool canReadRecords, CancellationToken ct) =>
        await roles.ApprovalRolesAsync(userId, ct) is { } held ? new FormApprovalViewer(userId, held, canReadRecords) : null;
}
