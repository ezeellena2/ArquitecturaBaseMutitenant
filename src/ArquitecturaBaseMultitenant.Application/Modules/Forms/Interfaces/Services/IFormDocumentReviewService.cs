using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormDocumentReviewService
{
    Task<Result<VersionResponse>> SaveAsync(Guid id, uint version, IReadOnlyDictionary<Guid, JsonElement>? values, CancellationToken ct);
}
