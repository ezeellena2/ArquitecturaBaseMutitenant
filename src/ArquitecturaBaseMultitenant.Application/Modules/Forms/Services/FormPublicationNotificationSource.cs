using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Aporta <c>formPublicationFailed</c> a la campana para quienes tienen <c>forms.publish</c> y <c>forms</c> habilitada (E14, B5).
/// </summary>
internal sealed class FormPublicationNotificationSource(IFormReader reader, IFeatureService features) : INotificationSource
{
    public string Area => "formPublicationFailed";
    public System.Resources.ResourceManager Texts => FormsTexts.ResourceManager;

    public const string Kind = "formPublicationFailed";

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Access != Access.Business || !context.Can(Permissions.Forms.Publish)) return [];
        if (!await features.IsEnabledAsync("forms", cancellationToken)) return [];

        context.ConfirmAccess();
        var failed = await reader.ListFailedPublicationsAsync(NotificationListResponse.Limit, cancellationToken);
        return
        [
            .. failed.Select(row => new NotificationItem(
                $"{Kind}:{row.PublicationId:D}",
                Kind,
                new Dictionary<string, string>
                {
                    ["formName"] = row.FormName,
                    ["versionNumber"] = VersionWireFormatter.Format(row.VersionNumber),
                },
                row.FailedAtUtc,
                $"{ReturnUrls.OrganizationFormsPath}/{row.FormId:D}",
                Read: false)),
        ];
    }
}
