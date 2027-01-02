using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Descarta o vuelve a abrir un documento bajo su bloqueo, con la bandeja autorizada y su registro de auditoría.</summary>
internal sealed class FormDocumentLifecycleService(IFormDocumentRepository documents, FormDocumentRecordPolicy policy,
    FormSettingsResolver settings, FormDocumentNoticeIssuer liveNotices, IAuditLog audit, IDurableIdempotencyWriter idempotency, IUnitOfWork transactions, TimeProvider clock,
    ILogger<FormDocumentLifecycleService> logger) : IFormDocumentLifecycleService
{
    public Task<Result<VersionResponse>> DiscardAsync(Guid id, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "FormDocumentDiscard",
            () => ChangeAsync(id, version, nameof(FormDocumentState.Discarded), static (document, nowUtc, limits) => document.Discard(nowUtc, limits), null, ct));

    public Task<Result<VersionResponse>> ReopenAsync(Guid id, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "FormDocumentReopen",
            () => ChangeAsync(id, version, "Reopened", static (document, nowUtc, limits) => document.Reopen(nowUtc, limits),
                FormDocumentReopenReceipts.ReferenceKind, ct));

    private async Task<Result<VersionResponse>> ChangeAsync(Guid id, uint version, string auditEvent,
        Func<FormDocument, DateTime, FormDocumentLimits, Result> change, string? receipt, CancellationToken ct)
    {
        var saved = await transactions.ExecuteInTransactionAsync<Result<FormDocument>>(async token =>
        {
            if (await documents.GetForUpdateAsync(id, token) is not { } document) return FormDocumentErrors.NotFound;
            var authorized = await policy.AuthorizeAsync(document.Inbox, token);
            if (authorized.IsFailure) return authorized.Error;
            if (version != document.Version) return RequestErrors.ConcurrencyConflict;
            var limits = await settings.EffectiveDocumentLimitsAsync(token);
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var expired = document.State == FormDocumentState.Proposed && document.ProposalExpiryUtc(limits.ProposedExpiryDays) <= nowUtc;
            var before = expired ? FormDocumentState.Discarded : document.State;
            var previousReason = expired ? FormDocumentDiscardReason.Expired : document.DiscardReason;
            var changed = change(document, nowUtc, limits);
            if (changed.IsFailure) return changed.Error;
            audit.Record(AuditAction.Updated, nameof(FormDocument), document.Id,
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [auditEvent] = true,
                    ["PreviousState"] = before.ToString(),
                    ["PreviousDiscardReason"] = previousReason?.ToString(),
                    ["State"] = document.State.ToString(),
                    ["ChangedAtUtc"] = nowUtc,
                    ["ExpiresAtUtc"] = document.State == FormDocumentState.Proposed
                        ? document.ProposalExpiryUtc(limits.ProposedExpiryDays) : null,
                    ["DeleteAtUtc"] = document.UnclassifiedDeletionUtc(limits.DiscardedRetentionDays),
                });
            liveNotices.Add();
            if (receipt is not null) idempotency.BindReceipt(receipt, document.Id);
            return document;
        }, CommitPolicy.OnSuccess, ct);
        return VersionResponse.Of(saved);
    }
}
