using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppContactNameProjection(ApplicationDbContext context) : IStructuredContactNameProjection
{
    public IQueryable<StructuredContactNameRow> Names(Guid tenantId) =>
        context.Set<WhatsAppCustomer>().AsNoTracking()
            .Where(contact => contact.TenantId == tenantId && contact.Name != null && contact.Name != string.Empty)
            .Select(contact => new StructuredContactNameRow { Id = contact.Id, Name = contact.Name! });
}
