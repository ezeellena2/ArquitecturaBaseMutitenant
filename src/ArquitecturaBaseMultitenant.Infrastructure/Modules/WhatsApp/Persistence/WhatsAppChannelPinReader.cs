using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Proyecta solo el PIN cifrado más reciente del mismo dueño para ese número, sin seguir la entidad.</summary>
internal sealed class WhatsAppChannelPinReader(ApplicationDbContext context) : IWhatsAppChannelPinReader
{
    public Task<WhatsAppChannelPinRow?> FindLatestAsync(Guid? organizationId, string phoneNumberId, CancellationToken ct) =>
        context.Set<WhatsAppChannel>().AsNoTracking()
            .Where(value => value.OrganizationId == organizationId && value.PhoneNumberId == phoneNumberId && value.EncryptedPin != null)
            .OrderByDescending(value => value.Status != WhatsAppNumberStatus.Disconnected)
            .ThenByDescending(value => value.ConnectedAtUtc)
            .ThenByDescending(value => value.Id)
            .Select(value => new WhatsAppChannelPinRow(value.Id, value.EncryptedPin!))
            .FirstOrDefaultAsync(ct);
}
