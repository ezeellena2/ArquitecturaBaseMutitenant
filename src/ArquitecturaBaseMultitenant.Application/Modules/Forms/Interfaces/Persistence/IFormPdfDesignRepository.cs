using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormPdfDesignRepository
{
    Task<FormPdfDesignRevision?> FindCurrentAsync(Guid formId, CancellationToken ct);
    Task<FormPdfDesignRevision?> FindDefaultAsync(Guid formId, CancellationToken ct);
    Task LockDefaultAsync(Guid formId, CancellationToken ct);
    void Add(FormPdfDesignRevision revision);
}
