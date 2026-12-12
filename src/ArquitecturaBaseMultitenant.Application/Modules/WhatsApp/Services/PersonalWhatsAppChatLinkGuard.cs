using ArquitecturaBaseMultitenant.Application.Common.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class PersonalWhatsAppChatLinkGuard(ICurrentUser user, ITenantContext tenant, IPersonalWhatsAppChatReader reader,
    PersonalWhatsAppMembershipResolver memberships, LoginMethodLinker linker, LoginMethodGuard accounts, IUserLookup lookup,
    IWhatsAppConversationLinkRepository links)
{
    // El único dato privado de la organización que se lee es el teléfono de un chat ya visible para esa misma cuenta.
    public async Task<Result<PersonalChatProof>> FindProofAsync(Guid linkId, CancellationToken ct)
    {
        if (user.UserId is not { } accountId || await reader.FindProofTargetAsync(accountId, linkId, ct) is not { } target
            || await memberships.FindActiveAsync(accountId, target.OrganizationId, ct) is null)
            return WhatsAppErrors.ChatLinkNotFound;

        var phone = PhoneNumber.Create(await reader.FindChatPhoneAsync(target, ct));
        if (phone.IsFailure) return WhatsAppErrors.ChatLinkNotFound;
        return new PersonalChatProof(accountId, target, LoginCodeDestination.ForPhone(phone.Value, "whatsapp"));
    }

    public async Task<Result<AuthorizedPersonalChat>> LockProofAsync(Guid linkId, PersonalChatProof proof, CancellationToken ct)
    {
        // Igual que la baja del teléfono: identidad, cuenta y vínculo. El destino del código queda para su emisor/verificador.
        await linker.LockDestinationAsync(proof.Destination, ct);
        var account = await accounts.LockAccountAsync(proof.AccountId, ct);
        if (account.IsFailure || account.Value is not { Status: UserStatus.Active, IsPlatformOperator: false }
            || await lookup.FindVerifiedUserIdAsync(LoginMethodType.Phone, proof.Destination.Value, ct) != proof.AccountId)
            return WhatsAppErrors.ChatLinkNotFound;

        var link = await LockOwnedAsync(linkId, ct);
        if (link is null || link.BusinessTenantId != proof.Target.OrganizationId || link.ChatId != proof.Target.ChatId
            || await memberships.FindActiveAsync(proof.AccountId, link.BusinessTenantId, ct) is not { } organization)
            return WhatsAppErrors.ChatLinkNotFound;
        return new AuthorizedPersonalChat(link, account.Value, organization);
    }

    public async Task<WhatsAppConversationLink?> LockOwnedAsync(Guid linkId, CancellationToken ct) =>
        user.UserId is { } accountId && await links.GetAsync(linkId, ct) is { } link && link.AccountId == accountId
        && ActivePartyPolicy.Require(tenant, link, Party.Consumer).IsSuccess ? link : null;
}

internal sealed record PersonalChatProof(Guid AccountId, PersonalWhatsAppChatProofTargetRow Target, LoginCodeDestination Destination)
{
    public override string ToString() => nameof(PersonalChatProof);
}

internal sealed record AuthorizedPersonalChat(WhatsAppConversationLink Link, UserAccountRow Account, UserTenantAccessRow Organization)
{
    public override string ToString() => nameof(AuthorizedPersonalChat);
}
