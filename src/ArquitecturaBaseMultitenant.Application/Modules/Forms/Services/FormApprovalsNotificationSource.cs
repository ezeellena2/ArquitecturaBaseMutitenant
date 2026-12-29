using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Reúne para la campana las solicitudes que la persona puede decidir.</summary>
internal sealed class FormApprovalsNotificationSource(IFormApprovalReader reader, FormApprovalAccessGuard access, IFeatureService features)
    : INotificationSource
{
    public string Area => "formApprovals";
    public System.Resources.ResourceManager Texts => FormsTexts.ResourceManager;

    private const string Kind = "formApprovals";

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken ct)
    {
        if (context.Access != Access.Business || !context.Can(Permissions.Forms.ApprovalsDecide)
            || !await features.IsEnabledAsync("forms", ct)
            || await access.FindViewerAsync(context.UserId, canReadRecords: false, ct) is not { } viewer)
            return [];
        context.ConfirmAccess();
        var forms = await reader.ListNotificationsAsync(viewer, NotificationListResponse.Limit, ct);
        return
        [
            .. forms.Select(row =>
            {
                var count = VersionWireFormatter.Format(row.Count);
                return new NotificationItem(
                    $"{Kind}:{row.DefinitionId:D}:{count}:{row.LastTaskId:D}", Kind,
                    new Dictionary<string, string> { ["formName"] = row.Name, ["count"] = count },
                    row.LastRequestedAtUtc,
                    $"{ReturnUrls.OrganizationFormsPath}/{row.DefinitionId:D}/respuestas?vista=por-aprobar&respuesta={row.FirstTaskId:D}",
                    Read: false);
            }),
        ];
    }
}
