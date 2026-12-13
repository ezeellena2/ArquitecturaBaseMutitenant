using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentOfferService(IFormDocumentRepository documents, FormDocumentReadingPolicy reading,
    IStructuredRecordActionChannel channel, IStructuredDocumentOfferSource source, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<FormDocumentOfferService> logger) : IFormDocumentOfferService
{
    public Task<Result> TryOfferAsync(AutoLoadFormDocument job, StructuredDocumentBatchRow? row, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "OfferFormDocument", () => TryOfferCoreAsync(job, row, ct));

    private async Task<Result> TryOfferCoreAsync(AutoLoadFormDocument job, StructuredDocumentBatchRow? row, CancellationToken ct)
    {
        if (!reading.Owns(job.TenantId) || await documents.FindSnapshotAsync(job.DocumentId, ct) is not { } document
            || await reading.FindReclassificationOriginAsync(document, ct) is not { } origin || origin.ChannelId != job.ChannelId)
            return Result.Success();

        var reference = new StructuredDocumentOfferReference(job.DocumentId, job.ProposedAtUtc);
        return await unitOfWork.ExecuteInTransactionAsync<Result>(async token =>
        {
            if (!await channel.LockDocumentOfferAsync(origin, token)
                || await channel.HasDocumentOfferAsync(origin.ConversationId, job.DocumentId, token)
                || await source.LockDocumentOfferAsync(reference, origin.ChannelId, origin.ConversationId, token) is not { } current)
                return Result.Success();
            return await channel.OfferDocumentAsync(current with { Spreadsheet = row }, token);
        }, CommitPolicy.OnSuccess, ct);
    }
}
