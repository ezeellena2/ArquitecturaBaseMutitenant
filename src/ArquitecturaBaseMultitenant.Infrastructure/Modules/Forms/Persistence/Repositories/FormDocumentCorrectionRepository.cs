using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormDocumentCorrectionRepository(ApplicationDbContext db) : IFormDocumentCorrectionRepository
{
    public void Add(FormDocumentCorrection correction) => db.Set<FormDocumentCorrection>().Add(correction);
}
