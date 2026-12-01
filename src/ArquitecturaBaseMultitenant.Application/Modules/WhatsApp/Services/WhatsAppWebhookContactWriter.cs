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
        foreach (var phone in phones) owners[phone] = await FindVerifiedOwnerAsync(phone, ct);
        var locked = owners.Values.OfType<LoginMethodLookup>().Select(value => value.UserId).Distinct().Order().ToArray();
        foreach (var userId in locked) await methods.LockUserAsync(userId, ct);
        foreach (var phone in phones) await contacts.LockAsync(phone, ct);
        // El borrado definitivo de una cuenta quita sus métodos con el lock de la cuenta, sin el del teléfono: lo leído antes de
        // esperarlo se confirma ahora. Solo vale un dueño cuya cuenta quedó bloqueada; si no, el contacto queda sin vincular y
        // el próximo mensaje lo vincula. Sin dueño no hay relectura: verificar un teléfono pide su lock, que ya está tomado.
        foreach (var phone in phones)
        {
            if (owners[phone] is null) continue;
            var confirmed = await FindVerifiedOwnerAsync(phone, ct);
            owners[phone] = confirmed is not null && locked.Contains(confirmed.UserId) ? confirmed : null;
        }
        return owners;
    }

    private async Task<LoginMethodLookup?> FindVerifiedOwnerAsync(string phone, CancellationToken ct) =>
        await lookup.FindMethodAsync(LoginMethodType.Phone, phone, ct) is { VerifiedAtUtc: not null } owner ? owner : null;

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
        if (owners.GetValueOrDefault(phone) is { } verified) contact.Link(verified.MethodId, verified.UserId);
        else contact.Unlink();
        resolved.Add(phone, contact);
        return contact;
    }
}
