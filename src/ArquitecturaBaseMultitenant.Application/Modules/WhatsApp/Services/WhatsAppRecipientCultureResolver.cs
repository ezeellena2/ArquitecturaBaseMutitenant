using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Resuelve el idioma de los textos del sistema del envío y del Flow (E14, T6 y T10): el de la cuenta activa del miembro en Internos,
/// el de la cuenta activa con ese teléfono verificado en Clientes o, sin cuenta, la cultura por defecto de la organización.
/// </summary>
internal sealed class WhatsAppRecipientCultureResolver(
    IAccountCultureReader accounts,
    ITenantSettingsReader tenantSettings,
    ICultureCatalog cultures)
{
    internal async Task<CultureProfile> ResolveProfileAsync(WhatsAppInbox inbox, Guid? memberUserId, string waId, CancellationToken ct)
    {
        var culture = await ResolveAsync(inbox, memberUserId, waId, ct);
        return await new CultureProfiles(cultures).LoadAsync(culture, ct);
    }

    internal async Task<string> ResolveAsync(WhatsAppInbox inbox, Guid? memberUserId, string waId, CancellationToken ct)
    {
        var accountCulture = inbox == WhatsAppInbox.Internal && memberUserId is { } userId
            ? await accounts.FindByUserIdAsync(userId, ct)
            : await accounts.FindByVerifiedPhoneAsync(waId, ct);

        if (!string.IsNullOrWhiteSpace(accountCulture))
        {
            return accountCulture;
        }

        var organization = await tenantSettings.FindCurrentAsync(ct);
        return !string.IsNullOrWhiteSpace(organization?.DefaultCulture)
            ? organization.DefaultCulture
            : (await new CultureProfiles(cultures).LoadAsync(null, ct)).Entry.Code;
    }
}
