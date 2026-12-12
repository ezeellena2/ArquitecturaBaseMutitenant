using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record WhatsAppFormActionChatRow(Guid Id, Guid ChannelId, string WaId, WhatsAppInbox Inbox, Guid? CustomerId,
    Guid? MemberUserId, DateTime? LastInboundAtUtc)
{
    public DateTime? WindowOpenUntilUtc => LastInboundAtUtc + WhatsAppChatBase.Window;
}

public sealed record WhatsAppFormActionNoticeRow(Guid Id, Guid ChatId, string? Text, WhatsAppMediaKind? MediaKind,
    DateTime CreatedAtUtc);

public sealed record WhatsAppFormActionStateRow(Guid Key, StructuredActionDeliveryState State, string? FailureCode,
    Guid? ReviewedBy, DateTime? ReviewedAtUtc)
{
    internal StructuredActionState ToStructuredState() => new(Key, State, FailureCode, ReviewedBy, ReviewedAtUtc);
}
