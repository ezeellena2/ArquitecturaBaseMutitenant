using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Solo atiende el número conectado de Plataforma y conversaciones que no estén en manos de un operador.</summary>
internal sealed class WhatsAppServiceRequestContactReader(ApplicationDbContext db, TimeProvider clock) : IServiceRequestContactReader
{
    public async Task<ServiceRequestContactRow?> ReadAsync(Guid channelId, Guid chatId, CancellationToken ct)
    {
        if (channelId == Guid.Empty || chatId == Guid.Empty) return null;
        var channel = db.Set<WhatsAppChannel>().AsNoTracking()
            .Where(WhatsAppChannelReader.Shows(WhatsAppNumberStatus.Connected, clock.GetUtcNow().UtcDateTime))
            .Where(number => number.Id == channelId && number.OrganizationId == null && number.ConsultationsEnabled);
        var chats = db.Set<PlatformWhatsAppChat>();
        var local = chats.Local.FirstOrDefault(chat => chat.Id == chatId);
        if (local is not null && (local.IsAttended || local.ChannelId != channelId)) return null;

        // El alta del chat se guarda después de decidir el destino privado. En las demás lecturas manda la base.
        var destinations = local is not null && db.Entry(local).State == EntityState.Added
            ? channel.Select(_ => local.WaId)
            : from number in channel
              join chat in chats.AsNoTracking() on number.Id equals chat.ChannelId
              where chat.Id == chatId && chat.AssigneeUserId == null && chat.TeamId == null
              select chat.WaId;
        var owner = await LoginMethodReader.FindVerifiedContactAsync(db, destinations, ct);
        return owner is null ? null : new(chatId,
            new(channelId, owner.UserId, owner.MethodId, owner.VerifiedAtUtc), owner.ManagedByTenantId);
    }
}
