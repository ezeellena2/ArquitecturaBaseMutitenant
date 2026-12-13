using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentAuthoringPolicy(FormAuthoringGuard actor, IFeatureService features,
    IPermissionService permissions, IStructuredInboxAccess inboxes, IFormDocumentRepository documents, FormSettingsResolver settings,
    TimeProvider clock)
{
    internal async Task<Result<Guid>> AuthorizeAsync(FormDocument document, CancellationToken ct)
    {
        if (actor.BusinessActor is not { } owner || !await actor.IsEnabledAsync(ct) || !await features.IsEnabledAsync("assistant", ct))
            return FormDocumentErrors.NotFound;
        var granted = await actor.ListPermissionsAsync(owner, ct);
        if (!granted.Contains(Permissions.Forms.RecordsRead, StringComparer.Ordinal) || !granted.Contains(Permissions.Forms.Manage, StringComparer.Ordinal))
            return FormDocumentErrors.NotFound;
        var inbox = document.Inbox == FormDocumentInbox.Internal ? StructuredConversationInbox.Internal : StructuredConversationInbox.Customers;
        return await inboxes.CanAttendAsync(inbox, ct) ? owner : FormDocumentErrors.InboxForbidden;
    }

    internal async Task<bool> IsCurrentAsync(FormDocument before, Guid owner, CancellationToken ct)
    {
        if (await documents.FindSnapshotAsync(before.Id, ct) is not { } current || current.Version != before.Version) return false;
        var authorized = await AuthorizeAsync(current, ct);
        return authorized.IsSuccess && authorized.Value == owner && await CanStartAsync(current, ct);
    }

    internal async Task<bool> CanStartAsync(FormDocument document, CancellationToken ct)
    {
        if (document is not { State: FormDocumentState.Unclassified, BuiltDefinitionId: null, ExtractionOperationId: null }) return false;
        var days = (await settings.EffectiveDocumentLimitsAsync(ct)).DiscardedRetentionDays;
        var expiresAt = document.DeleteAtUtc?.AddDays(days - FormDocumentLimits.Defaults.DiscardedRetentionDays);
        return expiresAt is null || expiresAt > clock.GetUtcNow().UtcDateTime;
    }

    internal Task<bool> CanCopyCatalogsAsync(Guid owner, CancellationToken ct) =>
        permissions.HasPermissionAsync(owner, Permissions.Forms.CatalogsManage, ct);

    internal Task<bool> CanSeeTemplatesAsync(Guid owner, CancellationToken ct) =>
        permissions.HasPermissionAsync(owner, Permissions.Forms.Read, ct);
}
