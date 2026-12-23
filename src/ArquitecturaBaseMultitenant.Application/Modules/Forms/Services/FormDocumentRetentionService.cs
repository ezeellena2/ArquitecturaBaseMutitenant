using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentRetentionService(IFormDocumentRetentionRepository documents,
    IUnitOfWork unitOfWork, FormDocumentNoticeIssuer liveNotices,
    FormSettingsResolver settings, StoredFileWriter files, TimeProvider clock, ILogger<FormDocumentRetentionService> logger)
    : IFormDocumentRetentionService
{
    public Task<Result<int>> ProcessBatchAsync(DateTime nowUtc, CancellationToken ct) =>
        OperationLog.RunAsync<int>(logger, clock, "FormDocumentRetentionBatch", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<int>>(async token =>
            {
                var selection = Cutoffs(nowUtc, await settings.EffectiveDocumentLimitsAsync(token));
                var ids = await documents.LockDueAsync(selection.Proposed, selection.Discarded, token);
                if (ids.Length == 0) return 0;

                // Una espera por cualquier fila puede haber atravesado un cambio de topes.
                var limits = await settings.EffectiveDocumentLimitsAsync(token);
                var current = Cutoffs(nowUtc, limits);
                var proposals = await documents.ListProposalsAsync(ids, current.Proposed, token);
                var deleted = await documents.DeleteDueAsync(ids, current.Discarded, token);
                var processed = deleted.Count;
                foreach (var document in proposals)
                    if (document.Expire(current.Proposed, nowUtc, limits.ProposedExpiryDays)) processed++;
                await files.ReleaseRetainedAsync([.. deleted.Select(row => (row.FileId, row.Id))], FormDocument.FileUse, token);
                if (processed > 0) liveNotices.Add();
                return processed;
            }, CommitPolicy.OnSuccess, ct));

    private static (DateTime Proposed, DateTime Discarded) Cutoffs(DateTime nowUtc, FormDocumentLimits limits) =>
        (nowUtc.AddDays(FormDocumentLimits.Defaults.ProposedExpiryDays - limits.ProposedExpiryDays),
            nowUtc.AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays - limits.DiscardedRetentionDays));
}
