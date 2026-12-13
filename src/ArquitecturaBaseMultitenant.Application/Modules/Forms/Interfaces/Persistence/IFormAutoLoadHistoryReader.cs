namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormAutoLoadHistoryReader
{
    Task<IReadOnlyList<bool>> LatestManualCorrectionsAsync(Guid definitionId, Guid versionId, Guid[] fields, int limit, CancellationToken ct);
}
