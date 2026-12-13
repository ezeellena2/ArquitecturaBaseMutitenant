using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

internal interface IFormDocumentOfferService
{
    Task<Result> TryOfferAsync(AutoLoadFormDocument job, StructuredDocumentBatchRow? row, CancellationToken ct);
}
