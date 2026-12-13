using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentCorrectionRepository
{
    void Add(FormDocumentCorrection correction);
}
