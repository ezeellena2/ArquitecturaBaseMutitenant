using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Vuelve a mirar un correo «Chats esperando» justo antes de cada envío, porque puede pasar un día en la cola: no sale si la organización
/// se suspendió, si WhatsApp se apagó o si esa persona ya no puede atender. Hay una por bandeja (nula: las consultas de Plataforma), y la
/// clave que lleva el correo dice cuál.
/// </summary>
/// <remarks>
/// Excepción a la ADR 0060: las claves se escriben en el mismo despliegue que las lee, porque todavía no hubo ninguno. Una versión que no
/// las conoce rechaza el correo sin reintentarlo.
/// </remarks>
internal sealed class WhatsAppWaitingDeliveryPolicy(WhatsAppInbox? inbox, WhatsAppWaitingNoticePolicy notices, WhatsAppAttendancePolicy attendance,
    IUserLookup lookup, IUserRepository users, ITenantScope organizations) : IEmailDispatchPolicy
{
    public string Key => KeyOf(inbox);

    internal static string KeyOf(WhatsAppInbox? inbox) => inbox switch
    {
        null => "whatsapp.waiting.platform",
        WhatsAppInbox.Internal => "whatsapp.waiting.internal",
        _ => "whatsapp.waiting.customers",
    };

    public async Task<bool> AllowsAsync(Guid messageId, Guid? organizationId, string destination, CancellationToken ct)
    {
        if (organizationId.HasValue != inbox.HasValue) return false;
        var address = Email.Create(destination);
        if (address.IsFailure) return false;
        var email = address.Value;
        using var organization = organizationId is { } id ? organizations.Enter(id) : null;
        if (organization is not null && !await notices.CanNotifyOrganizationAsync(ct)) return false;
        foreach (var userId in await lookup.FindVerifiedUsersByEmailAsync(email, ct))
            if ((await users.GetByIdAsync(userId, ct))?.PrimaryEmail == email && await attendance.CanAttendAsync(userId, inbox, ct)) return true;
        return false;
    }
}
