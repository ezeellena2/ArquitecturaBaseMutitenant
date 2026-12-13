using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

internal interface IWhatsAppDocumentCaseService
{
    Task<Result<bool>> TryApplyAsync(StructuredIncomingDocument incoming, CancellationToken ct);
}
