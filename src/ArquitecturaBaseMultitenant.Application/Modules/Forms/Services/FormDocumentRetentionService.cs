using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentRetentionService(IFormDocumentRetentionRepository documents, IFormDocumentRepository documentRows,
    IUnitOfWork unitOfWork, FormDocumentNoticeIssuer liveNotices,
    FormSettingsResolver settings, StoredFileWriter files, TimeProvider clock, ILogger<FormDocumentRetentionService> logger)
    : IFormDocumentRetentionService
{
    public Task<Result<int>> ProcessBatchAsync(DateTime nowUtc, CancellationToken ct) =>
        OperationLog.RunAsync<int>(logger, clock, "FormDocumentRetentionBatch", async () =>
        {
            var limits = await settings.EffectiveDocumentLimitsAsync(ct);
            // Las fechas se sellan con el plazo de entrada. Una edición del tope cambia la próxima pasada.
            var proposedBefore = nowUtc.AddDays(FormDocumentLimits.Defaults.ProposedExpiryDays - limits.ProposedExpiryDays);
            var discardedBefore = nowUtc.AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays - limits.DiscardedRetentionDays);
            var due = await documents.ListDueAsync(proposedBefore, discardedBefore, ct);
            if (due.Count == 0) return 0;

            return await unitOfWork.ExecuteInTransactionAsync<Result<int>>(async token =>
            {
                var processed = 0;
                foreach (var row in due)
                {
                    if (!row.Delete)
                    {
                        var document = await documentRows.GetForUpdateAsync(row.Id, token);
                        if (document?.Expire(proposedBefore, nowUtc, limits.ProposedExpiryDays) == true) processed++;
                        continue;
                    }
                    if (await documents.DeleteDueAsync(row.Id, discardedBefore, token) is not { } fileId) continue;
                    await files.ReleaseRetainedAsync(fileId, FormDocument.FileUse, row.Id, token);
                    processed++;
                }
                if (processed > 0) liveNotices.Add();
                return processed;
            }, CommitPolicy.OnSuccess, ct);
        });
}
