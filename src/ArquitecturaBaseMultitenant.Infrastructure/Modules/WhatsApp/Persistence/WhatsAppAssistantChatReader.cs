using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Lee solo la referencia del chat de Internos en la organización abierta, sin mensajes ni datos de la cuenta.</summary>
internal sealed class WhatsAppAssistantChatReader(ApplicationDbContext db, ITenantContext tenant)
{
    internal Task<Reference?> FindAsync(Guid chatId, CancellationToken ct)
    {
        var organization = tenant.RequiredTenantId;
        return db.Set<WhatsAppChat>().AsNoTracking()
            .Where(row => row.TenantId == organization && row.Id == chatId && row.Inbox == WhatsAppInbox.Internal)
            .Select(row => new Reference(row.ChannelId, row.MemberUserId, row.WaId,
                row.AssigneeUserId != null || row.NeedsPersonReason == WhatsAppNeedsPersonReason.RequestedPerson))
            .SingleOrDefaultAsync(ct);
    }

    internal sealed record Reference(Guid ChannelId, Guid? MemberUserId, string WaId, bool Attended)
    {
        public override string ToString() => nameof(Reference);
    }
}
