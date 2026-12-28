using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Muestra los temas de WhatsApp que quedaron sin respuesta del Asistente.</summary>
internal sealed class WhatsAppUnansweredNotificationSource(IWhatsAppUnansweredTopicRepository topics,
    IFeatureService features) : INotificationSource
{
    public string Area => "assistantUnanswered";
    public System.Resources.ResourceManager Texts => WhatsAppTexts.ResourceManager;

    public const string Kind = "assistantUnanswered";

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken ct)
    {
        if (context.Access != Access.Business || !context.Can(Permissions.WhatsApp.Manage) ||
            !await features.IsEnabledAsync(WhatsAppFeature.Key, ct) || !await features.IsEnabledAsync("assistant", ct)) return [];

        context.ConfirmAccess();
        var page = await topics.ListAsync(new ConversationTopicListRequest { PageSize = 1 }, ct);
        if (page.Items.Count == 0) return [];
        var latest = page.Items[0];
        var id = FormattableString.Invariant($"{Kind}:{page.TotalCount}:{latest.Id:D}:{latest.Version}");
        var parameters = new Dictionary<string, string> { ["count"] = VersionWireFormatter.Format(page.TotalCount) };
        return [new NotificationItem(id, Kind, parameters, latest.LastAtUtc, ReturnUrls.UnansweredTopics, Read: false)];
    }
}
