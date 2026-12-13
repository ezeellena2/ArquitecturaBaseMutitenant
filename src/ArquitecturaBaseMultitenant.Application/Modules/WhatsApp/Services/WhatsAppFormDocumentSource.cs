using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppFormDocumentSource(ITenantContext tenant, IPlatformTenantFeatureAvailability features,
    IWhatsAppFormDocumentReader reader, IActiveMemberPhoneReader members, ITenantReader organizations) : IStructuredDocumentOriginGuard
{
    public async Task<bool> IsCurrentAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
        await FindAsync(origin.ConversationId, origin.MessageId, ct) is { } incoming && incoming.ChannelId == origin.ChannelId
        && incoming.FileId == origin.FileId && incoming.CompanyId == origin.CompanyId && incoming.Sender == origin.Sender;

    public async Task<Guid?> FindCaptureChannelAsync(Guid conversationId, Guid? companyId, StructuredRecipient sender, CancellationToken ct)
    {
        if (!await CanReadCurrentAsync(ct) || await reader.FindConversationAsync(conversationId, ct) is not { } row ||
            row.CompanyId != companyId || await ResolveSenderAsync(row.Inbox, row.CustomerId, row.MemberUserId, row.SenderPhone, ct) != sender)
            return null;
        return row.ChannelId;
    }

    internal async Task<StructuredIncomingDocument?> FindAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        if (!await CanReadCurrentAsync(ct) || await reader.FindAsync(chatId, messageId, ct) is not { } row ||
            await ResolveSenderAsync(row.Inbox, row.CustomerId, row.MemberUserId, row.SenderPhone, ct) is not { } sender) return null;
        var inbox = row.Inbox == WhatsAppInbox.Customers ? StructuredConversationInbox.Customers : StructuredConversationInbox.Internal;
        return new(row.FileId, chatId, messageId, inbox, sender, row.ReceivedAtUtc) { CompanyId = row.CompanyId, ChannelId = row.ChannelId };
    }

    private async Task<bool> CanReadCurrentAsync(CancellationToken ct) =>
        tenant.TenantKind == TenantKind.Business &&
        await organizations.FindByIdAsync(tenant.RequiredTenantId, ct) is { Kind: TenantKind.Business, Status: TenantStatus.Active } &&
        await features.IsBusinessModuleEnabledAsync(tenant.RequiredTenantId, WhatsAppFeature.Key, ct);

    internal async Task<ConversationTurnMessage?> FindLatestCaseInputAsync(StructuredIncomingDocument expected, CancellationToken ct)
    {
        if (!await CanReadCurrentAsync(ct) ||
            !await features.IsBusinessModuleEnabledAsync(tenant.RequiredTenantId, "assistant", ct) ||
            await reader.FindAsync(expected.ConversationId, expected.MessageId, ct) is not { LatestInbound: true } row ||
            row.FileId != expected.FileId || row.ChannelId != expected.ChannelId || row.CompanyId != expected.CompanyId ||
            await ResolveSenderAsync(row.Inbox, row.CustomerId, row.MemberUserId, row.SenderPhone, ct) != expected.Sender) return null;
        return new(expected.MessageId, row.ReceivedAtUtc, true, ConversationInputKind.Document, row.Caption ?? string.Empty);
    }

    private async Task<StructuredRecipient?> ResolveSenderAsync(WhatsAppInbox inbox, Guid? customerId, Guid? memberId, string senderPhone, CancellationToken ct)
    {
        if (inbox == WhatsAppInbox.Customers)
            return customerId is { } contactId ? StructuredRecipient.Contact(contactId) : null;
        var phone = PhoneNumber.Create(senderPhone);
        return phone.IsSuccess && await members.FindMemberUserIdAsync(phone.Value, ct) is { } current && current == memberId
            ? StructuredRecipient.Member(current) : null;
    }
}
