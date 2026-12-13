namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormPublishedDocumentRereadReader
{
    Task<bool> HasDocumentsAsync(Guid definitionId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListPendingAsync(Guid definitionId, Guid? after, int take, CancellationToken ct);
}
