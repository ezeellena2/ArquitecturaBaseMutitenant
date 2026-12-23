namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentActionReader
{
    Task<FormDocumentActionTargetRow?> FindAsync(Guid id, bool record, CancellationToken ct, bool reopen = false);
    Task<FormDocumentActionTargetRow?> FindNamedAsync(string name, bool record, CancellationToken ct, bool reopen = false);
}

public sealed record FormDocumentActionTargetRow(Guid Id, string Label, uint Version);
