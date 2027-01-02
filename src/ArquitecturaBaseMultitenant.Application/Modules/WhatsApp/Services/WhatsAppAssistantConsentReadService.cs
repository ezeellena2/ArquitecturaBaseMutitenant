using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Muestra el permiso sin decidir sobre él. A quien no se le ofrece ve la caja apagada, con solo los teléfonos que ya había permitido, para poder
/// cortarlos: si no, el permiso volvería a valer al prender la función.
/// </summary>
internal sealed class WhatsAppAssistantConsentReadService(IWhatsAppAssistantConsentReader reader, IWhatsAppAssistantConsentPolicy policy,
    WhatsAppAssistantAccessGuard access, ICurrentUser user, ITenantContext tenant, TimeProvider clock,
    ILogger<WhatsAppAssistantConsentReadService> logger) : IWhatsAppAssistantConsentReadService
{
    public Task<Result<WhatsAppAssistantConsentResponse>> GetOwnAsync(CancellationToken ct) =>
        OperationLog.RunAsync<WhatsAppAssistantConsentResponse>(logger, clock, "WhatsAppAssistantOwnConsent", async () =>
        {
            if (user.UserId is not { } owner || await reader.FindMemberAsync(owner, ct) is not { } state) return AccessErrors.NotMember;
            if (!await policy.IsOfferedAsync(tenant.RequiredTenantId, owner, ct))
                return new WhatsAppAssistantConsentResponse(false, [.. state.Phones.Where(phone => phone.AllowedAtUtc is not null)
                    .Select(phone => new WhatsAppAssistantPhoneResponse(phone.Id, phone.Ending, phone.AllowedAtUtc, null))], null);
            return new WhatsAppAssistantConsentResponse(true, [.. state.Phones.Select(phone => new WhatsAppAssistantPhoneResponse(
                phone.Id, phone.Ending, phone.AllowedAtUtc, phone.AllowedAtUtc is null ? access.PendingQuestion(phone.LastInboundAtUtc) : null)
            {
                RequiresPersonal = phone.RequiresPersonal && phone.AllowedAtUtc is null,
            })], state.FormerPhoneEnding)
            { NoticeVersion = policy.NoticeVersion };
        });

    public Task<Result<PersonalWhatsAppAssistantConsentResponse>> GetLinkAsync(Guid linkId, CancellationToken ct) =>
        OperationLog.RunAsync<PersonalWhatsAppAssistantConsentResponse>(logger, clock, "WhatsAppAssistantLinkConsentState", async () =>
        {
            if (user.UserId is not { } owner || await reader.FindLinkAsync(owner, linkId, ct) is not { } chat) return WhatsAppErrors.LinkNotFound;
            var enabled = chat.Ending is not null && await policy.IsOfferedAsync(chat.OrganizationId, owner, ct);
            return new PersonalWhatsAppAssistantConsentResponse(enabled, chat.OrganizationName, chat.Linked, chat.Ending, chat.AllowedAtUtc,
                enabled && chat.AllowedAtUtc is null ? access.PendingQuestion(chat.LastInboundAtUtc) : null)
            { NoticeVersion = enabled ? policy.NoticeVersion : null };
        });

    public Task<Result<WhatsAppMemberAssistantResponse>> GetMemberAsync(Guid memberId, CancellationToken ct) =>
        OperationLog.RunAsync<WhatsAppMemberAssistantResponse>(logger, clock, "WhatsAppAssistantMemberConsent", async () =>
        {
            // También con la función apagada: cortar lo que alguien permitió antes tiene que seguir siendo posible.
            if (await reader.FindAccountAsync(memberId, ct) is not { } account || await reader.FindMemberAsync(account, ct) is not { } state)
                return MemberErrors.NotFound;
            return new WhatsAppMemberAssistantResponse([.. state.Phones.Where(phone => phone.AllowedAtUtc is not null)
                .Select(phone => new WhatsAppMemberAssistantPhoneResponse(phone.Ending, phone.AllowedAtUtc!.Value))]);
        });
}
