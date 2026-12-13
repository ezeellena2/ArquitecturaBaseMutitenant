using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppAssistantLabelReader(ApplicationDbContext db, ITenantContext tenant) : IWhatsAppAssistantLabelReader
{
    public async Task<IReadOnlyList<WhatsAppMessageAssistantRow>> ReadAsync(IReadOnlyCollection<Guid> actionIds, CancellationToken ct)
    {
        if (actionIds.Count == 0) return [];
        var organization = tenant.RequiredTenantId;
        return await db.Set<WhatsAppAssistantAction>().AsNoTracking()
            .Where(action => action.TenantId == organization && actionIds.Contains(action.Id))
            .Select(action => new WhatsAppMessageAssistantRow(action.Id, action.AgentId, action.Kind)).ToArrayAsync(ct);
    }
}
