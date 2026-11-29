using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Proyecta solo el PIN cifrado de un número vigente, sin seguirlo: el alta lo relee después bajo el lock del número.</summary>
internal sealed class WhatsAppChannelPinReader(ApplicationDbContext context) : IWhatsAppChannelPinReader
{
    public Task<WhatsAppChannelPinRow?> FindAsync(Guid channelId, CancellationToken ct) =>
        context.Set<WhatsAppChannel>().AsNoTracking()
            .Where(value => value.Id == channelId && value.Status != WhatsAppNumberStatus.Disconnected && value.EncryptedPin != null)
            .Select(value => new WhatsAppChannelPinRow(value.Id, value.EncryptedPin!))
            .SingleOrDefaultAsync(ct);
}
