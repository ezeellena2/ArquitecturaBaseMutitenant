using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormRecordActionReader
{
    Task<FormRecordActionRow?> FindByIdAsync(Guid formId, Guid recordId, CancellationToken ct);
    Task<FormRecordActionRow?> FindCurrentByNumberAsync(Guid formId, int number, CancellationToken ct);
}
