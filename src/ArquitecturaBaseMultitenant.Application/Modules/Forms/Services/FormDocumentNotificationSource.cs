using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentNotificationSource(IFormDocumentReader reader, IFeatureService features,
    FormSettingsResolver settings, TimeProvider clock) : INotificationSource
{
    private const string ReviewKind = "documentsToReview";
    private const string SuggestKind = "documentsSuggestion";

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken ct)
    {
        if (context.Access != Access.Business || !context.Can(Permissions.Forms.RecordsRead)
            || !await features.IsEnabledAsync("forms", ct)) return [];
        var limits = await settings.EffectiveDocumentLimitsAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var defaults = FormDocumentLimits.Defaults;
        var expiry = now.AddDays(defaults.ProposedExpiryDays - limits.ProposedExpiryDays);
        var deletion = now.AddDays(defaults.DiscardedRetentionDays - limits.DiscardedRetentionDays);
        var items = new List<NotificationItem>(2);
        if (await reader.CountPendingAsync(expiry, ct) is { } pending) items.Add(ToItem(ReviewKind, pending));
        if (context.Can(Permissions.Forms.Manage) && await features.IsEnabledAsync("assistant", ct)
            && await reader.FindSimilarAsync(limits.SimilarDocumentsToSuggest, deletion, ct) is { } similar)
            items.Add(ToItem(SuggestKind, similar));
        return items;
    }

    private static NotificationItem ToItem(string kind, FormDocumentPendingRow pending)
    {
        var id = FormattableString.Invariant($"{kind}:{pending.Count}:{pending.LastChangedAtUtc.Ticks}");
        var parameters = new Dictionary<string, string> { ["count"] = VersionWireFormatter.Format(pending.Count) };
        var link = pending.DocumentId is { } documentId
            ? ReturnUrls.Document(documentId) : ReturnUrls.DocumentsPath;
        return new NotificationItem(id, kind, parameters, pending.LastChangedAtUtc, link, Read: false);
    }
}
