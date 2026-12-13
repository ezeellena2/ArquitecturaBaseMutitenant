namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentActionReader
{
    Task<FormDocumentActionTargetRow?> FindAsync(Guid id, bool record, CancellationToken ct);
    Task<FormDocumentActionTargetRow?> FindNamedAsync(string name, bool record, CancellationToken ct);
}

public sealed record FormDocumentActionTargetRow(Guid Id, string Label, uint Version);
