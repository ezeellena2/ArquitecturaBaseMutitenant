using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentLifecycleService(IFormDocumentRepository documents, IStructuredInboxAccess inboxes,
    FormDocumentNoticeIssuer liveNotices, IAuditLog audit, IUnitOfWork transactions, TimeProvider clock,
    ILogger<FormDocumentLifecycleService> logger) : IFormDocumentLifecycleService
{
    public Task<Result<VersionResponse>> DiscardAsync(Guid id, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "FormDocumentDiscard",
            () => ChangeAsync(id, version, nameof(FormDocumentState.Discarded), static (document, nowUtc) => document.Discard(nowUtc), ct));

    public Task<Result<VersionResponse>> ReopenAsync(Guid id, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "FormDocumentReopen",
            () => ChangeAsync(id, version, "Reopened", static (document, nowUtc) => document.Reopen(nowUtc), ct));

    private async Task<Result<VersionResponse>> ChangeAsync(Guid id, uint version, string auditEvent,
        Func<FormDocument, DateTime, Result> change, CancellationToken ct)
    {
        var saved = await transactions.ExecuteInTransactionAsync<Result<FormDocument>>(async token =>
        {
            if (await documents.GetForUpdateAsync(id, token) is not { } document) return FormDocumentErrors.NotFound;
            var inbox = document.Inbox == FormDocumentInbox.Internal ? StructuredConversationInbox.Internal
                : StructuredConversationInbox.Customers;
            if (!await inboxes.CanAttendAsync(inbox, token)) return FormDocumentErrors.InboxForbidden;
            if (version != document.Version) return RequestErrors.ConcurrencyConflict;
            var changed = change(document, clock.GetUtcNow().UtcDateTime);
            if (changed.IsFailure) return changed.Error;
            audit.Record(AuditAction.Updated, nameof(FormDocument), document.Id,
                new Dictionary<string, object?>(StringComparer.Ordinal) { [auditEvent] = true });
            liveNotices.Add();
            return document;
        }, CommitPolicy.OnSuccess, ct);
        return VersionResponse.Of(saved);
    }
}
