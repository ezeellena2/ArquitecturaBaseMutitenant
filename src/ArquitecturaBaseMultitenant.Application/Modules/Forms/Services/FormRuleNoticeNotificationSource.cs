using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;

using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Informa en la campana las fallas de envío de las reglas de formularios.</summary>
internal sealed class FormRuleNoticeNotificationSource(IFormRuleNoticeReader reader, IFeatureService features) : INotificationSource
{
    public string Area => "ruleNoticeFailed";
    public System.Resources.ResourceManager Texts => FormsTexts.ResourceManager;

    private const string Kind = "ruleNoticeFailed";

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken ct)
    {
        if (context.Access != Access.Business || !context.Can(Permissions.Forms.RulesManage)
            || !await features.IsEnabledAsync("forms", ct))
            return [];
        context.ConfirmAccess();
        var failures = await reader.ListFailedAsync(NotificationListResponse.Limit, ct);
        return
        [
            .. failures.Select(row => new NotificationItem(
                $"{Kind}:{row.RecipientId:D}:{VersionWireFormatter.Format(row.Version)}", Kind,
                new Dictionary<string, string> { ["displayNumber"] = FormRecord.FormatDisplayNumber(row.Prefix, row.Number) },
                row.OccurredAtUtc,
                $"{ReturnUrls.OrganizationFormsPath}/{row.DefinitionId:D}/respuestas/{row.RecordId:D}/completa",
                Read: false)),
        ];
    }
}
