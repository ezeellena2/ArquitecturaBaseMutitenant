using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormRecordFileRepository(ApplicationDbContext context) : IFormRecordFileRepository
{
    public void Add(FormRecordFile file)
    {
        context.RequireTransaction();
        context.Set<FormRecordFile>().Add(file);
    }
}
