using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Ofrece a las preferencias la misma ruta y ventana que usará el emisor.</summary>
internal sealed class WhatsAppServiceNoticeAvailability(IWhatsAppServiceNoticeReader routes, TimeProvider clock)
    : IServiceNoticeAvailability
{
    public async Task<ServiceNoticeAvailability> ReadAsync(Guid userId, CancellationToken ct)
    {
        var route = await routes.ReadAsync(userId, ct);
        if (route is null || route.UserId != userId) return new(false, false, false, false);
        var phone = route.VerifiedPhoneMethodId is { } method && method != Guid.Empty &&
            route.VerifiedPhone is { } value && PhoneNumber.Create(value).IsSuccess;
        var active = !string.IsNullOrWhiteSpace(route.PhoneNumberId);
        return new(phone, active, active && phone && route.WindowEnd(clock.GetUtcNow().UtcDateTime) is not null,
            active && route.TemplateAvailable);
    }
}
