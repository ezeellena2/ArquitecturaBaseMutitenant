using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Resume los campos efectivamente enviados en el Flow, dentro de la ventana de retención del chat.</summary>
internal sealed class WhatsAppDocumentPrefillBuilder(IWhatsAppFlowSessionReader sessions, IPayloadProtector protector,
    ITenantContext tenant, ICurrentUser user, IPermissionService permissions, IFeatureService features,
    WhatsAppSettingsResolver settings, TimeProvider clock)
{
    internal async Task<IReadOnlyList<WhatsAppChatMessageResponse>> EnrichAsync(WhatsAppInbox? inbox, Guid chatId,
        IReadOnlyList<WhatsAppChatMessageResponse> items, CancellationToken ct)
    {
        if (inbox is not { } ownInbox || user.UserId is not { } userId) return items;
        var ids = items.Where(message => message.Direction == WhatsAppMessageDirection.Outbound && message.Form is not null
                && message.Status is WhatsAppChatMessageStatus.Sent or WhatsAppChatMessageStatus.Delivered or WhatsAppChatMessageStatus.Read)
            .Select(message => message.Id).ToArray();
        if (ids.Length == 0 || !await features.IsEnabledAsync("forms", ct)) return items;

        var grants = await permissions.GetOrganizationPermissionsAsync(userId, ct);
        if (!grants.Contains(Permissions.Forms.RecordsRead, StringComparer.Ordinal)
            || !grants.Contains(WhatsAppMemberAccessObserver.AttendPermission(ownInbox), StringComparer.Ordinal)) return items;

        var retention = await settings.OrganizationChatRetentionDaysAsync(ct);
        var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-retention);
        var prefilled = await sessions.ListDocumentPrefillsAsync(chatId, ownInbox, ids, cutoff, ct);
        if (prefilled.Count == 0) return items;

        var summaries = prefilled.ToDictionary(row => row.MessageId, ToSummary);
        return [.. items.Select(item => item.Form is { } form && summaries.GetValueOrDefault(item.Id) is { } summary
            ? item with { Form = form with { DocumentPrefill = summary } }
            : item)];
    }

    private WhatsAppFormDocumentPrefillResponse? ToSummary(WhatsAppSentDocumentPrefillRow row)
    {
        var accepted = WhatsAppFlowPrefillPolicy.Read(row.ProtectedPrefill, protector, tenant.RequiredTenantId);
        return row.OriginalAttached || accepted.Count != 0
            ? new(row.OriginalAttached, accepted.Count, [.. accepted.Select(field => field.Label).OfType<string>()])
            : null;
    }
}
