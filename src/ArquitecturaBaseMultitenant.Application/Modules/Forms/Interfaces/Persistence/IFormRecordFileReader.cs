using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormRecordFileReader
{
    Task<IReadOnlyList<FormRecordFileFingerprintRow>> ListFingerprintsAsync(Guid recordId, CancellationToken ct);

    Task<bool> ExistsAsync(Guid definitionId, Guid recordId, Guid fileId, CancellationToken ct, Guid? ownRespondentUserId = null);
}
