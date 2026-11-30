using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Serializa y resuelve el contacto global (<see cref="WhatsAppContact"/>) y su dueño verificado dentro de la transacción del
/// webhook, solo para los mensajes y ecos conservados.
/// </summary>
internal sealed class WhatsAppWebhookContactWriter(
    IWhatsAppContactRepository contacts,
    IUserLookup lookup,
    IExternalLoginLock identities,
    ILoginMethodRepository methods)
{
    internal async Task<Dictionary<string, LoginMethodLookup?>> LockAndFindOwnersAsync(IReadOnlyCollection<string> phones,
        CancellationToken ct)
    {
        foreach (var phone in phones) await identities.LockPhoneAsync(PhoneNumber.Create(phone).Value, ct);
        var owners = new Dictionary<string, LoginMethodLookup?>(StringComparer.Ordinal);
        foreach (var phone in phones)
        {
            var owner = await lookup.FindMethodAsync(LoginMethodType.Phone, phone, ct);
            owners[phone] = owner is { VerifiedAtUtc: not null } ? owner : null;
        }
        foreach (var userId in owners.Values.OfType<LoginMethodLookup>().Select(value => value.UserId).Distinct().Order())
            await methods.LockUserAsync(userId, ct);
        foreach (var phone in phones) await contacts.LockAsync(phone, ct);
        return owners;
    }

    internal async Task<WhatsAppContact> ResolveAsync(string phone, Dictionary<string, WhatsAppContact> resolved,
        Dictionary<string, LoginMethodLookup?> owners, DateTime nowUtc, CancellationToken ct)
    {
        if (resolved.TryGetValue(phone, out var contact)) return contact;
        contact = await contacts.GetAsync(phone, ct);
        if (contact is null)
        {
            contact = WhatsAppContact.Create(PhoneNumber.Create(phone).Value, nowUtc);
            contacts.Add(contact);
        }
        var owner = await lookup.FindMethodAsync(LoginMethodType.Phone, phone, ct);
        owners[phone] = owner is { VerifiedAtUtc: not null } ? owner : null;
        if (owners[phone] is { } verified) contact.Link(verified.MethodId, verified.UserId);
        else contact.Unlink();
        resolved.Add(phone, contact);
        return contact;
    }
}
