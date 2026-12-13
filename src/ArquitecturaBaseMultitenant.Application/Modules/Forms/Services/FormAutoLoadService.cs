using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormAutoLoadService(IFormAutoLoadRowService rows, IFormDocumentOfferService offers,
    TimeProvider clock, ILogger<FormAutoLoadService> logger) : IFormAutoLoadService
{
    public Task<Result> ConsumeAsync(AutoLoadFormDocument message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AutoLoadFormDocument", async () =>
        {
            if (message.SpreadsheetDocumentIds is not { Count: > 0 } documents)
                return await ResolveAsync(message, row: null, ct);

            if (message.SpreadsheetTotalRows is not { } total || documents.Count > total || documents[0] != message.DocumentId)
                return Result.Success();

            for (var index = 0; index < documents.Count; index++)
            {
                var resolved = await ResolveAsync(message with { DocumentId = documents[index] },
                    new StructuredDocumentBatchRow(index + 1, documents.Count), ct);
                if (resolved.IsFailure) return resolved;
            }
            return Result.Success();
        });

    private async Task<Result> ResolveAsync(AutoLoadFormDocument message, StructuredDocumentBatchRow? row, CancellationToken ct)
    {
        var loaded = await rows.TryLoadAsync(message, ct);
        if (loaded.IsFailure) return loaded.Error;
        return loaded.Value ? Result.Success() : await offers.TryOfferAsync(message, row, ct);
    }
}
