using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

internal interface IFormPublishedDocumentRereadService : IQueuedMessageConsumer<PreparePublishedFormDocumentRereads>
{
    Task<bool> IsAuthorizedAsync(ExtractFormDocument message, CancellationToken ct);
    Task<Result<bool>> ReserveAsync(ExtractFormDocument message, string organizationTimeZone, CancellationToken ct);
}
