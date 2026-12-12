using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IPersonalWhatsAppChatReader
{
    Task<IReadOnlyList<PersonalWhatsAppChatLinkRow>> ListLinksAsync(Guid accountId, Guid[] organizationIds, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, string>> ListConnectedNumbersAsync(Guid[] organizationIds, DateTime nowUtc, CancellationToken ct);
    Task<PersonalWhatsAppChatProofTargetRow?> FindProofTargetAsync(Guid accountId, Guid linkId, CancellationToken ct);
    Task<string?> FindChatPhoneAsync(PersonalWhatsAppChatProofTargetRow target, CancellationToken ct);
}

public sealed record PersonalWhatsAppChatLinkRow(Guid Id, Guid OrganizationId, WhatsAppConversationLinkState State,
    DateTime? LastInboundAtUtc, string DisplayNumber);

public sealed record PersonalWhatsAppChatProofTargetRow(Guid OrganizationId, Guid ChatId);
