using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormRecordWorkflowReader
{
    Task<FormRecordWorkflowRow?> FindAsync(Guid formId, Guid recordId, CancellationToken ct);
}
