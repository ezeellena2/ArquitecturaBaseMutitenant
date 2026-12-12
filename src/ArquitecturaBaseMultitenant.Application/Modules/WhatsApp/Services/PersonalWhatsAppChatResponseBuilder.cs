using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static class PersonalWhatsAppChatResponseBuilder
{
    internal static PersonalWhatsAppChatResponse Describe(UserTenantAccessRow organization, PersonalWhatsAppChatLinkRow? link,
        string? connectedNumber)
    {
        var status = organization.TenantStatus == TenantStatus.Suspended
            ? PersonalWhatsAppOrganizationStatus.Suspended : PersonalWhatsAppOrganizationStatus.Active;
        var state = link?.State switch
        {
            WhatsAppConversationLinkState.Linked => PersonalWhatsAppChatLink.Linked,
            WhatsAppConversationLinkState.Unlinked => PersonalWhatsAppChatLink.Unlinked,
            _ => PersonalWhatsAppChatLink.NoChat,
        };
        var noticesUntilUtc = state == PersonalWhatsAppChatLink.Linked && status == PersonalWhatsAppOrganizationStatus.Active
            ? link?.LastInboundAtUtc + WhatsAppChatBase.Window : null;
        return new(organization.TenantId, organization.Name, status, state, noticesUntilUtc, link?.Id,
            status == PersonalWhatsAppOrganizationStatus.Active ? link?.DisplayNumber ?? connectedNumber : null);
    }
}
