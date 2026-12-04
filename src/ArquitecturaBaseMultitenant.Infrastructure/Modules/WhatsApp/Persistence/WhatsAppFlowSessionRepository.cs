using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppFlowSessionRepository(ApplicationDbContext context) : IWhatsAppFlowSessionRepository
{
    public void Add(WhatsAppFlowSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        context.Set<WhatsAppFlowSession>().Add(session);
    }
}
